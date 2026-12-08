using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="ISubscriptionService"/>
public class SubscriptionService(EstateHubContext db) : ISubscriptionService
{
    /* -------------------------------- trial -------------------------------- */

    public async Task StartTrialAsync(Guid accountId, CancellationToken ct)
    {
        // Already has one: a second would be a second answer to "what may this
        // account do", and the unique index would refuse it anyway.
        if (await db.Subscriptions.AnyAsync(s => s.AccountId == accountId, ct))
        {
            return;
        }

        // The length depends on which side they are on, so the role decides it
        // rather than the caller — a trial handed out by the wrong rule is not
        // something the person on it would ever notice was wrong.
        var role = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => a.Role)
            .FirstOrDefaultAsync(ct);

        var trial = await TrialForAsync(role, ct);
        var now = DateTimeOffset.UtcNow;

        // A stopped trial still gets a row, expired from the first moment. The
        // account is readable and can choose a plan; what it does not get is
        // free time. Leaving no row at all would look like an account that
        // predates subscriptions, which is given a trial on sight.
        db.Subscriptions.Add(new Subscription
        {
            AccountId = accountId,
            Status = trial.Enabled ? SubscriptionStatus.Trialing : SubscriptionStatus.Expired,
            StartedAt = now,
            TrialEndsAt = trial.Enabled ? now.AddDays(trial.Days) : now
        });

        await db.SaveChangesAsync(ct);
    }

    /* ----------------------------- entitlement ----------------------------- */

    public async Task<EntitlementDto> ForAccountAsync(Guid accountId, CancellationToken ct)
    {
        var row = await Load(accountId, ct);

        // A subscription the account never got — an account made before this
        // existed — is given its trial now rather than being treated as lapsed.
        if (row is null)
        {
            await StartTrialAsync(accountId, ct);
            row = await Load(accountId, ct);
        }

        if (row is null)
        {
            return Lapsed();
        }

        // Noticing expiry on read means nothing depends on a nightly sweep
        // having run. The row is written back so the state is not recomputed
        // differently by two callers a second apart.
        if (await ExpireIfLapsedAsync(row, ct))
        {
            row = await Load(accountId, ct) ?? row;
        }

        var business = await db.Businesses.AsNoTracking()
            .Include(b => b.ServiceTypes)
            .FirstOrDefaultAsync(b => b.OwnerId == accountId, ct);

        // The services the business has chosen to offer: what the 4 / 6
        // allowance counts, and what makes it a Home, Education or Services one.
        var declared = business is null
            ? new List<OfferRules.Declared>()
            : await OfferRules.DeclaredAsync(db, business.Id, ct);

        var used = business is null
            ? (0, 0, 0)
            : (
                declared.Count,
                await db.Properties.CountAsync(p => p.BusinessId == business.Id, ct),
                await db.RoomListings.CountAsync(r => r.BusinessId == business.Id, ct)
            );

        var role = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => a.Role)
            .FirstOrDefaultAsync(ct);

        // An Education business's category, and — when an older one has none
        // yet — the one its services point to, for the question on the dashboard.
        var businessType = OfferRules.Known(business?.GroupId) ?? OfferRules.TypeOf(declared);
        var eduTrack = businessType == FiveGroups.Education ? EducationTracks.Known(business?.EduTrack) : null;
        var eduSubType = eduTrack == EducationTracks.Schools ? EducationTracks.KnownSubType(business?.EduSubType) : null;
        var eduGuess = businessType == FiveGroups.Education && eduTrack is null && business is not null
            ? await EducationTracks.GuessAsync(db, business.Id, ct)
            : null;

        // What this side's trial is set to today, so a screen can say "13 days
        // free" without keeping its own copy of a number the Super Admin moves.
        // Zero when the trial has been stopped, which is how the screens tell
        // "your trial ended" from "there was never one".
        var trial = await TrialForAsync(role, ct);

        return new EntitlementDto(
            row.Status.ToString().ToLowerInvariant(),
            Writable(row),
            DaysLeft(row),
            trial.Enabled ? trial.Days : 0,
            row.TrialEndsAt,
            row.EndsAt,
            row.PlanId,
            row.Plan?.Name,
            row.Plan is null ? null : PriceLabel(row.Plan),
            row.Plan?.MaxServiceTypes ?? 0,
            (business?.ServiceTypes ?? [])
                .Select(t => t.Type.ToString().ToLowerInvariant())
                .OrderBy(t => t)
                .ToList(),
            // Owners: 4 services in total on the trial, 6 on a paid plan.
            role == AccountRole.Owner
                ? ServiceAllowance.For(row.Plan)
                : row.Plan?.MaxServiceListings,
            row.Plan?.MaxProperties,
            row.Plan?.MaxRooms,
            used.Item1,
            used.Item2,
            used.Item3)
        {
            BusinessType = businessType,
            EduTrack = eduTrack,
            EduSubType = eduSubType,
            EduTrackGuess = eduGuess
        };
    }

    /* ------------------------------ subscribing ---------------------------- */

    public async Task<Result<EntitlementDto>> ChooseFreePlanAsync(
        Guid accountId, Guid planId, CancellationToken ct)
    {
        var price = await db.SubscriptionPlans.AsNoTracking()
            .Where(p => p.Id == planId)
            .Select(p => (decimal?)p.Price)
            .FirstOrDefaultAsync(ct);

        if (price is null)
        {
            return Result<EntitlementDto>.NotFound("That plan no longer exists.");
        }
        if (price > 0)
        {
            return Result<EntitlementDto>.Invalid(
                "That plan has to be paid for. Pay for it on the Plans page and it switches on once the payment is checked.");
        }

        return await SubscribeAsync(accountId, planId, ct);
    }

    public async Task<Result<EntitlementDto>> SubscribeAsync(
        Guid accountId, Guid planId, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account is null)
        {
            return Result<EntitlementDto>.NotFound("That account no longer exists.");
        }

        var plan = await db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == planId, ct);

        if (plan is null)
        {
            return Result<EntitlementDto>.NotFound("That plan no longer exists.");
        }
        if (!plan.Active)
        {
            return Result<EntitlementDto>.Invalid("That plan is not on sale.");
        }

        // An owner plan sold to a customer would grant limits that mean nothing
        // and hide the plan they actually need.
        var wanted = account.Role == AccountRole.Owner ? PlanAudience.Owner : PlanAudience.User;
        if (account.Role != AccountRole.SuperAdmin && plan.Audience != wanted)
        {
            return Result<EntitlementDto>.Invalid(
                $"That plan is for {plan.Audience.ToString().ToLowerInvariant()}s.");
        }
        if (account.Role == AccountRole.Owner
            && OfferRules.PlanProblem(plan, await OfferRules.TypeOfAccountAsync(db, accountId, ct)) is { } wrongType)
        {
            return Result<EntitlementDto>.Invalid(wrongType);
        }

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == accountId, ct);
        if (row is null)
        {
            await StartTrialAsync(accountId, ct);
            row = await db.Subscriptions.FirstAsync(s => s.AccountId == accountId, ct);
        }

        row.PlanId = plan.Id;
        row.Status = SubscriptionStatus.Active;
        row.StartedAt = DateTimeOffset.UtcNow;
        row.EndsAt = NextRenewal(plan.Period);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        // Dropping to a smaller plan can leave an owner holding more types than
        // it allows. Trimming silently would pick for them, so the extras are
        // left in place and the screen shows them as over the limit.
        return Result<EntitlementDto>.Success(await ForAccountAsync(accountId, ct));
    }

    public async Task<Result<EntitlementDto>> CancelAsync(Guid accountId, CancellationToken ct)
    {
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == accountId, ct);

        if (row is null)
        {
            return Result<EntitlementDto>.NotFound("There is nothing to cancel.");
        }
        if (row.Status is not SubscriptionStatus.Active)
        {
            return Result<EntitlementDto>.Invalid("There is no running plan to cancel.");
        }

        // Cancelled, not ended: a month that has been paid for is still theirs.
        row.Status = SubscriptionStatus.Cancelled;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Result<EntitlementDto>.Success(await ForAccountAsync(accountId, ct));
    }

    /* ----------------------------- service types --------------------------- */

    public async Task<Result<EntitlementDto>> SetServiceTypesAsync(
        Guid accountId, List<string> types, CancellationToken ct)
    {
        var business = await db.Businesses
            .Include(b => b.ServiceTypes)
            .FirstOrDefaultAsync(b => b.OwnerId == accountId, ct);

        if (business is null)
        {
            return Result<EntitlementDto>.Invalid("Fill in your business profile first.");
        }

        var wanted = new List<OwnerServiceType>();
        foreach (var raw in types ?? [])
        {
            if (!Enum.TryParse<OwnerServiceType>(raw, ignoreCase: true, out var t))
            {
                return Result<EntitlementDto>.Invalid($"\"{raw}\" is not a service type.");
            }
            if (!wanted.Contains(t))
            {
                wanted.Add(t);
            }
        }

        var row = await Load(accountId, ct);
        var allowed = row?.Plan?.MaxServiceTypes ?? 0;

        // While trialing there is no plan, so all four are open — that is the
        // point of a trial, and picking a plan later is what narrows it.
        var trialing = row is not null && row.Status == SubscriptionStatus.Trialing;

        if (!trialing && row?.Plan is null)
        {
            return Result<EntitlementDto>.Invalid(
                "Choose a plan first — it decides how many services you can offer.");
        }

        if (!trialing && wanted.Count > allowed)
        {
            return Result<EntitlementDto>.Invalid(
                $"Your plan allows {allowed} service {(allowed == 1 ? "type" : "types")}. "
                + $"You picked {wanted.Count}. Upgrade, or choose fewer.");
        }

        db.BusinessServiceTypes.RemoveRange(business.ServiceTypes);
        business.ServiceTypes.Clear();

        foreach (var t in wanted)
        {
            business.ServiceTypes.Add(new BusinessServiceType { Type = t });
        }

        business.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<EntitlementDto>.Success(await ForAccountAsync(accountId, ct));
    }

    /* ------------------------------ the gates ------------------------------ */

    public async Task<bool> CanWriteAsync(Guid accountId, CancellationToken ct)
    {
        var row = await Load(accountId, ct);
        if (row is null)
        {
            // No record yet — give them the trial rather than locking them out.
            await StartTrialAsync(accountId, ct);
            return true;
        }

        await ExpireIfLapsedAsync(row, ct);
        return Writable(row);
    }

    public async Task<string?> UserBlockedFromActingAsync(Guid? accountId, CancellationToken ct)
    {
        if (accountId is null)
        {
            return null;
        }

        var role = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == accountId.Value)
            .Select(a => (AccountRole?)a.Role)
            .FirstOrDefaultAsync(ct);

        if (role is not AccountRole.User)
        {
            return null;
        }

        var e = await ForAccountAsync(accountId.Value, ct);
        var onPlan = e.PlanId is not null
                     && e.CanWrite
                     && (e.Status == "active" || e.Status == "cancelled");

        if (onPlan)
        {
            return null;
        }

        return e.Status == "trialing"
            ? "Your free trial lets you browse listings. Choose a plan to contact owners, send enquiries and book rooms."
            : "Your plan has ended. Choose a plan to contact owners, send enquiries and book rooms.";
    }

    public async Task<string?> BlockedFromAddingAsync(
        Guid accountId, OwnerServiceType type, CancellationToken ct)
    {
        var e = await ForAccountAsync(accountId, ct);

        if (!e.CanWrite)
        {
            return Ended(e);
        }
        if (type != OwnerServiceType.Rooms)
        {
            return null;
        }
        if (e.MaxRooms is not null && e.RoomsUsed >= e.MaxRooms)
        {
            return $"Your plan allows {e.MaxRooms} {(e.MaxRooms == 1 ? "room" : "rooms")}, "
                   + $"and you have {e.RoomsUsed}. Remove one, or move to a larger plan.";
        }

        // Rooms, PGs and hostels are one service however many are let.
        return await NotOfferedAsync(accountId, e, OfferRules.RoomsCategory, ct);
    }

    public async Task<string?> BlockedFromAddingListingAsync(
        Guid accountId, long serviceId, CancellationToken ct)
    {
        var e = await ForAccountAsync(accountId, ct);

        if (!e.CanWrite)
        {
            return Ended(e);
        }

        // A service nobody knows is the listing service's complaint to make,
        // with a better message than anything about plans.
        var categoryId = await CategoryOfServiceAsync(serviceId, ct);
        return categoryId is null ? null : await NotOfferedAsync(accountId, e, categoryId, ct);
    }

    public async Task<string?> BlockedFromAddingPropertyAsync(
        Guid accountId, string listing, CancellationToken ct)
    {
        var e = await ForAccountAsync(accountId, ct);

        if (!e.CanWrite)
        {
            return Ended(e);
        }

        if (e.MaxProperties is not null && e.PropertiesUsed >= e.MaxProperties)
        {
            return $"Your plan allows {e.MaxProperties} propert"
                   + $"{(e.MaxProperties == 1 ? "y" : "ies")}, and you have {e.PropertiesUsed}. "
                   + "Remove one, or move to a larger plan.";
        }

        // Anything that is not "sale" or "rent" is the property service's
        // complaint to make.
        if (!Enum.TryParse<ListingType>(listing, ignoreCase: true, out var kind))
        {
            return null;
        }

        return await NotOfferedAsync(accountId, e, OfferRules.CategoryFor(kind), ct);
    }

    public async Task<string?> BlockedFromSwitchingListingAsync(
        Guid accountId, Guid listingId, long serviceId, CancellationToken ct)
    {
        var current = await db.ServiceListings.AsNoTracking()
            .Where(l => l.Id == listingId)
            .Select(l => l.CategoryId)
            .FirstOrDefaultAsync(ct);

        var wanted = await CategoryOfServiceAsync(serviceId, ct);

        // Editing the wording, price or photos — or moving to another service
        // under the same heading — changes nothing about what is offered.
        if (current is null || wanted is null || current == wanted)
        {
            return null;
        }

        return await NotOfferedAsync(accountId, await ForAccountAsync(accountId, ct), wanted, ct);
    }

    public async Task<string?> BlockedFromSwitchingPropertyAsync(
        Guid accountId, Guid propertyId, string listing, CancellationToken ct)
    {
        if (!Enum.TryParse<ListingType>(listing, ignoreCase: true, out var kind))
        {
            return null;
        }

        var current = await db.Properties.AsNoTracking()
            .Where(p => p.Id == propertyId)
            .Select(p => (ListingType?)p.Listing)
            .FirstOrDefaultAsync(ct);

        if (current is null || current == kind)
        {
            return null;
        }

        return await NotOfferedAsync(
            accountId, await ForAccountAsync(accountId, ct), OfferRules.CategoryFor(kind), ct);
    }

    public async Task<string?> BlockedFromRelistingAsync(
        Guid accountId, ModeratedEntity kind, Guid id, CancellationToken ct)
    {
        // What is being put back, and only if it really was taken down:
        // anything else is not a new offer and is left to its own checks.
        string? categoryId = null;

        switch (kind)
        {
            case ModeratedEntity.ServiceListing:
                categoryId = await db.ServiceListings.AsNoTracking()
                    .Where(l => l.Id == id && l.State == ListingState.Removed)
                    .Select(l => l.CategoryId)
                    .FirstOrDefaultAsync(ct);
                break;

            case ModeratedEntity.Property:
                var listing = await db.Properties.AsNoTracking()
                    .Where(p => p.Id == id && p.State == ListingState.Removed)
                    .Select(p => (ListingType?)p.Listing)
                    .FirstOrDefaultAsync(ct);
                categoryId = listing is { } type ? OfferRules.CategoryFor(type) : null;
                break;

            case ModeratedEntity.Room:
                if (await db.RoomListings.AsNoTracking()
                        .AnyAsync(r => r.Id == id && r.State == ListingState.Removed, ct))
                {
                    categoryId = OfferRules.RoomsCategory;
                }
                break;
        }

        if (categoryId is null)
        {
            return null;
        }

        var e = await ForAccountAsync(accountId, ct);
        return e.CanWrite ? await NotOfferedAsync(accountId, e, categoryId, ct) : Ended(e);
    }

    /* ------------------------- what an owner offers ------------------------ */

    /*
     * The rule is in OfferRules: one type per business, and inside it 4
     * services on the free trial, 6 on a paid plan, any number on Unlimited.
     *
     * Listing under a service the owner has not chosen yet chooses it for
     * them, when it is their type and there is a place left — nobody should
     * have to go and tick a box before they can add the thing they came to
     * add. When there is no place left, or it belongs to another type, they
     * are told which rule stopped them.
     */

    private Task<string?> CategoryOfServiceAsync(long serviceId, CancellationToken ct) =>
        db.CatalogueServices.AsNoTracking()
            .Where(s => s.Id == serviceId)
            .Select(s => (string?)s.CategoryId)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Why this business may not list under this service, or null when it may
    /// — in which case the service is among its chosen ones from here on.
    /// </summary>
    private async Task<string?> NotOfferedAsync(
        Guid accountId, EntitlementDto e, string categoryId, CancellationToken ct)
    {
        var businessId = await db.Businesses.AsNoTracking()
            .Where(b => b.OwnerId == accountId)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        if (businessId is null)
        {
            return null;
        }

        var declared = await OfferRules.DeclaredAsync(db, businessId.Value, ct);
        if (declared.Any(d => d.CategoryId == categoryId))
        {
            return null;
        }

        var category = await db.ServiceCategories.AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => new { c.GroupId, c.Name })
            .FirstOrDefaultAsync(ct);

        if (category is null)
        {
            return null;
        }

        var type = await OfferRules.StoredTypeAsync(db, businessId.Value, ct) ?? OfferRules.TypeOf(declared);
        if (type is not null && type != category.GroupId)
        {
            return $"Your account is for {OfferRules.TypeName(type)}. {category.Name} is under "
                   + $"{OfferRules.TypeName(category.GroupId)}, so it cannot be added to this account.";
        }

        // An Education business adds only services from its own Education category.
        var track = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId.Value)
            .Select(b => b.EduTrack)
            .FirstOrDefaultAsync(ct);
        if (await EducationTracks.StrayAsync(db, track, [categoryId], ct) is { } stray)
        {
            return stray;
        }

        if (e.MaxServiceListings is { } cap && declared.Count >= cap)
        {
            var allows = e.Status == "trialing" ? "The free trial allows" : "Your plan allows";
            var upgrade = cap < ServiceAllowance.Pro
                ? $"Take one off under My services, or choose a paid plan for {ServiceAllowance.Pro}."
                : "Take one off under My services, or move to the yearly Unlimited plan for no limit.";

            return $"{allows} {cap} services, and you have chosen {declared.Count}: "
                   + $"{string.Join(", ", declared.Select(d => d.Name))}. "
                   + $"{category.Name} would be one more. {upgrade}";
        }

        db.BusinessCategories.Add(new BusinessCategory
        {
            BusinessId = businessId.Value,
            CategoryId = categoryId
        });
        await db.SaveChangesAsync(ct);

        return null;
    }

    private static string Ended(EntitlementDto e) =>
        e.Status == "trialing" || e.Status == "expired"
            ? "Your free trial has ended. Choose a plan to start listing again."
            : "Your plan has ended. Choose a plan to start listing again.";

    /* -------------------------------- trials ------------------------------- */

    /*
     * Held in platform settings rather than in code, next to the service-group
     * switches, because it is the same kind of thing: a decision the Super
     * Admin makes about how the platform behaves, which should not need a
     * deployment. Absent keys mean the defaults on the interface, so a database
     * that has never been touched behaves exactly as it always did.
     */

    private static string DaysKey(AccountRole role) =>
        $"trial.{(role == AccountRole.User ? "user" : "owner")}.days";

    private static string EnabledKey(AccountRole role) =>
        $"trial.{(role == AccountRole.User ? "user" : "owner")}.enabled";

    public async Task<TrialPolicyDto> TrialPolicyAsync(CancellationToken ct)
    {
        var settings = await db.PlatformSettings.AsNoTracking()
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);

        return new TrialPolicyDto(
            Read(settings, AccountRole.Owner),
            Read(settings, AccountRole.User));
    }

    private static TrialSideDto Read(
        IReadOnlyDictionary<string, string> settings, AccountRole role)
    {
        var days = settings.TryGetValue(DaysKey(role), out var raw)
                   && int.TryParse(raw, out var parsed)
            ? parsed
            : ISubscriptionService.TrialDaysFor(role);

        // Absent means running, the same way a new service group is live until
        // somebody switches it off.
        var enabled = !settings.TryGetValue(EnabledKey(role), out var on) || on != "false";

        return new TrialSideDto(
            role == AccountRole.User ? "user" : "owner",
            enabled ? Math.Clamp(days, 0, ISubscriptionService.MaxTrialDays) : 0,
            enabled);
    }

    /// <summary>One side's settings, for the code that hands out trials.</summary>
    private async Task<TrialSideDto> TrialForAsync(AccountRole role, CancellationToken ct)
    {
        var policy = await TrialPolicyAsync(ct);
        return role == AccountRole.User ? policy.User : policy.Owner;
    }

    public async Task<Result<TrialPolicyDto>> SetTrialAsync(
        string role, int days, bool enabled, CancellationToken ct)
    {
        if (!Enum.TryParse<AccountRole>(role, ignoreCase: true, out var which)
            || which == AccountRole.SuperAdmin)
        {
            return Result<TrialPolicyDto>.Invalid("Say which side: owner or user.");
        }

        // Only checked when the trial is running. Stopping it with the days
        // field left at zero is a perfectly ordinary thing to do.
        if (enabled && (days < 1 || days > ISubscriptionService.MaxTrialDays))
        {
            return Result<TrialPolicyDto>.Invalid(
                $"A running trial has to be between 1 and {ISubscriptionService.MaxTrialDays} days. "
                + "To give no free time at all, stop it instead.");
        }

        await SetAsync(DaysKey(which), days.ToString(), ct);
        await SetAsync(EnabledKey(which), enabled ? "true" : "false", ct);
        await db.SaveChangesAsync(ct);

        return Result<TrialPolicyDto>.Success(await TrialPolicyAsync(ct));
    }

    /// <summary>Upsert on the key/value store, without a second round trip.</summary>
    private async Task SetAsync(string key, string value, CancellationToken ct)
    {
        var row = await db.PlatformSettings.FirstOrDefaultAsync(x => x.Key == key, ct);

        if (row is null)
        {
            db.PlatformSettings.Add(new PlatformSetting
            {
                Key = key,
                Value = value
            });
            return;
        }

        row.Value = value;
        row.UpdatedAt = DateTimeOffset.UtcNow;
    }

    /* ------------------------------ Super Admin ---------------------------- */

    public async Task<SubscriptionOverviewDto> OverviewAsync(CancellationToken ct)
    {
        var rows = await SubscriberRowsAsync(ct);
        var plans = await db.SubscriptionPlans.AsNoTracking().ToListAsync(ct);

        // Counted from the same rows the list is built from, so the cards and
        // the table under them can never disagree about who has expired.
        SideTallyDto Tally(AccountRole role)
        {
            var mine = rows.Where(r => r.Account.Role == role).ToList();
            return new SideTallyDto(
                role.ToString().ToLowerInvariant(),
                mine.Count,
                mine.Count(r => r.Status == SubscriptionStatus.Trialing),
                mine.Count(r => r.Status == SubscriptionStatus.Active),
                mine.Count(r => r.Status == SubscriptionStatus.Expired),
                mine.Count(r => r.Status == SubscriptionStatus.Cancelled),
                mine.Count(r => r.Plan is not null && r.Plan.Price > 0
                                && r.Status is SubscriptionStatus.Active
                                    or SubscriptionStatus.Cancelled));
        }

        var uptake = plans
            .OrderBy(p => p.Audience)
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.Price)
            .Select(p => new PlanUptakeDto(
                p.Id,
                p.Audience.ToString().ToLowerInvariant(),
                p.Name,
                PriceLabel(p),
                p.Price,
                p.Active,
                rows.Count(r => r.Subscription != null && r.Subscription.PlanId == p.Id)))
            .ToList();

        return new SubscriptionOverviewDto(
            Tally(AccountRole.Owner), Tally(AccountRole.User), uptake);
    }

    public async Task<IReadOnlyList<SubscriberDto>> SubscribersAsync(
        string? role, string? status, string? search, CancellationToken ct)
    {
        var rows = await SubscriberRowsAsync(ct);

        if (!string.IsNullOrWhiteSpace(role)
            && Enum.TryParse<AccountRole>(role, ignoreCase: true, out var wantRole))
        {
            rows = rows.Where(r => r.Account.Role == wantRole).ToList();
        }

        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<SubscriptionStatus>(status, ignoreCase: true, out var wantStatus))
        {
            rows = rows.Where(r => r.Status == wantStatus).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            rows = rows.Where(r =>
                r.Account.FullName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || r.Account.Email.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return rows.Select(ToDto).ToList();
    }

    public async Task<Result<SubscriberDto>> ExtendAsync(
        Guid accountId, int days, CancellationToken ct)
    {
        // Forwards only, and not by a decade. Both ends are guarded because a
        // stray keystroke in a number field should not hand somebody a plan
        // until 2124, nor take time off one they have paid for.
        if (days <= 0)
        {
            return Result<SubscriberDto>.Invalid("Say how many days to add.");
        }
        if (days > 3650)
        {
            return Result<SubscriberDto>.Invalid("That is more than ten years. Add less.");
        }

        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account is null)
        {
            return Result<SubscriberDto>.NotFound("That account no longer exists.");
        }

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == accountId, ct);
        if (row is null)
        {
            await StartTrialAsync(accountId, ct);
            row = await db.Subscriptions.FirstAsync(s => s.AccountId == accountId, ct);
        }

        var now = DateTimeOffset.UtcNow;

        if (row.PlanId is null)
        {
            // Still on the trial, or never got past it. More trial, measured
            // from whichever is later: a trial that ran out last week must not
            // have its extra days eaten by the gap since.
            row.TrialEndsAt = (row.TrialEndsAt > now ? row.TrialEndsAt : now).AddDays(days);
            row.Status = SubscriptionStatus.Trialing;
        }
        else
        {
            var from = row.EndsAt is not null && row.EndsAt > now ? row.EndsAt.Value : now;
            row.EndsAt = from.AddDays(days);

            // A lapsed account comes back on. One that was cancelled stays
            // cancelled: time was added, it was not re-sold.
            if (row.Status == SubscriptionStatus.Expired)
            {
                row.Status = SubscriptionStatus.Active;
            }
        }

        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        return Result<SubscriberDto>.Success(await OneAsync(accountId, ct));
    }

    public async Task<Result<SubscriberDto>> StopAsync(Guid accountId, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account is null)
        {
            return Result<SubscriberDto>.NotFound("That account no longer exists.");
        }
        if (account.Role == AccountRole.SuperAdmin)
        {
            return Result<SubscriberDto>.Invalid(
                "The Super Admin runs the platform rather than subscribing to it.");
        }

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == accountId, ct);
        if (row is null || row.Status == SubscriptionStatus.Expired)
        {
            return Result<SubscriberDto>.Invalid("There is no running trial or plan to stop.");
        }

        // Ended now, on whichever clock was running. Adding days or applying a
        // plan later brings the account back.
        var now = DateTimeOffset.UtcNow;
        if (row.PlanId is null)
        {
            row.TrialEndsAt = now;
        }
        else
        {
            row.EndsAt = now;
        }
        row.Status = SubscriptionStatus.Expired;
        row.UpdatedAt = now;

        await db.SaveChangesAsync(ct);

        return Result<SubscriberDto>.Success(await OneAsync(accountId, ct));
    }

    public async Task<Result<SubscriberDto>> ApplyPlanAsync(
        Guid accountId, Guid planId, int? months, CancellationToken ct)
    {
        if (months is not null && (months < 1 || months > 120))
        {
            return Result<SubscriberDto>.Invalid("Months has to be between 1 and 120.");
        }

        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account is null)
        {
            return Result<SubscriberDto>.NotFound("That account no longer exists.");
        }
        if (account.Role == AccountRole.SuperAdmin)
        {
            return Result<SubscriberDto>.Invalid(
                "The Super Admin runs the platform rather than subscribing to it.");
        }

        var plan = await db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == planId, ct);

        if (plan is null)
        {
            return Result<SubscriberDto>.NotFound("That plan no longer exists.");
        }

        // The audience still has to match: an owner plan on a customer grants
        // limits that mean nothing and hides the plan they actually need. An
        // inactive plan is allowed here though, unlike the self-serve path —
        // see the interface for why.
        var wanted = account.Role == AccountRole.Owner ? PlanAudience.Owner : PlanAudience.User;
        if (plan.Audience != wanted)
        {
            return Result<SubscriberDto>.Invalid(
                $"That plan is for {plan.Audience.ToString().ToLowerInvariant()}s, and this "
                + $"account is {(account.Role == AccountRole.Owner ? "an owner" : "a customer")}.");
        }
        if (account.Role == AccountRole.Owner
            && OfferRules.PlanProblem(plan, await OfferRules.TypeOfAccountAsync(db, accountId, ct)) is { } wrongType)
        {
            return Result<SubscriberDto>.Invalid(wrongType);
        }

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.AccountId == accountId, ct);
        if (row is null)
        {
            await StartTrialAsync(accountId, ct);
            row = await db.Subscriptions.FirstAsync(s => s.AccountId == accountId, ct);
        }

        var now = DateTimeOffset.UtcNow;
        row.PlanId = plan.Id;
        row.Status = SubscriptionStatus.Active;
        row.StartedAt = now;
        row.EndsAt = months is not null ? now.AddMonths(months.Value) : NextRenewal(plan.Period);
        row.UpdatedAt = now;

        await db.SaveChangesAsync(ct);
        return Result<SubscriberDto>.Success(await OneAsync(accountId, ct));
    }

    /* --------------------- Super Admin reading, shared --------------------- */

    /// <summary>An account, its subscription and its plan, joined in memory.</summary>
    private sealed record Row(
        Account Account, Subscription? Subscription, SubscriptionPlan? Plan)
    {
        /// <summary>
        /// What the row means today, rather than what was last written down. A
        /// trial whose date has passed reads as expired here even though
        /// nothing has rewritten the row yet.
        /// </summary>
        public SubscriptionStatus Status =>
            Subscription is null
                ? SubscriptionStatus.Expired
                : Subscription.Status is not SubscriptionStatus.Expired && Lapsed(Subscription)
                    ? SubscriptionStatus.Expired
                    : Subscription.Status;
    }

    /// <summary>
    /// Every subscribable account with whatever subscription it has.
    ///
    /// Three reads stitched in memory rather than one left join: the join has
    /// to survive a null subscription and then a null plan hanging off that,
    /// and at this size — every account on the platform, not a page of them —
    /// the clarity is worth more than the round trip.
    /// </summary>
    private async Task<List<Row>> SubscriberRowsAsync(CancellationToken ct)
    {
        var accounts = await db.Accounts.AsNoTracking()
            .Where(a => a.Role != AccountRole.SuperAdmin)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var ids = accounts.Select(a => a.Id).ToList();

        var subs = await db.Subscriptions.AsNoTracking()
            .Where(s => ids.Contains(s.AccountId))
            .ToDictionaryAsync(s => s.AccountId, ct);

        var plans = await db.SubscriptionPlans.AsNoTracking()
            .ToDictionaryAsync(p => p.Id, ct);

        return accounts.Select(a =>
        {
            subs.TryGetValue(a.Id, out var sub);
            SubscriptionPlan? plan = null;
            if (sub is not null && sub.PlanId is not null)
            {
                plans.TryGetValue(sub.PlanId.Value, out plan);
            }
            return new Row(a, sub, plan);
        }).ToList();
    }

    /// <summary>One account's row, re-read after a change so the caller sees it.</summary>
    private async Task<SubscriberDto> OneAsync(Guid accountId, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstAsync(a => a.Id == accountId, ct);
        var sub = await db.Subscriptions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.AccountId == accountId, ct);

        SubscriptionPlan? plan = null;
        if (sub is not null && sub.PlanId is not null)
        {
            plan = await db.SubscriptionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == sub.PlanId.Value, ct);
        }

        return ToDto(new Row(account, sub, plan));
    }

    private static SubscriberDto ToDto(Row r) => new(
        r.Account.Id,
        r.Account.FullName,
        r.Account.Email,
        r.Account.Role.ToString().ToLowerInvariant(),
        r.Status.ToString().ToLowerInvariant(),
        r.Plan?.Id,
        r.Plan?.Name,
        r.Plan is null ? null : PriceLabel(r.Plan),
        r.Subscription?.TrialEndsAt,
        r.Subscription?.EndsAt,
        r.Subscription is null ? 0 : DaysLeft(r.Subscription),
        r.Account.CreatedAt);

    /* ------------------------------- plumbing ------------------------------ */

    private Task<Subscription?> Load(Guid accountId, CancellationToken ct) =>
        db.Subscriptions.Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.AccountId == accountId, ct);

    /// <summary>
    /// Writes down an expiry the moment it is noticed. Returns true when the
    /// row changed, so the caller knows to re-read it.
    /// </summary>
    private async Task<bool> ExpireIfLapsedAsync(Subscription row, CancellationToken ct)
    {
        if (row.Status is SubscriptionStatus.Expired || !Lapsed(row))
        {
            return false;
        }

        row.Status = SubscriptionStatus.Expired;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Whether the clock has run out. A trial ends on its own date; a plan ends
    /// on the period's, and a free plan has no date and never ends.
    /// </summary>
    private static bool Lapsed(Subscription row)
    {
        var now = DateTimeOffset.UtcNow;
        return row.Status switch
        {
            SubscriptionStatus.Trialing => row.TrialEndsAt <= now,
            SubscriptionStatus.Active or SubscriptionStatus.Cancelled =>
                row.EndsAt is not null && row.EndsAt <= now,
            _ => false
        };
    }

    private static bool Writable(Subscription row) =>
        row.Status is SubscriptionStatus.Trialing or SubscriptionStatus.Active
            or SubscriptionStatus.Cancelled && !Lapsed(row);

    /// <summary>
    /// Days remaining, going negative once the date has passed — which is what
    /// the contract promises and what lets a screen say "ended 3 days ago".
    ///
    /// An expired row is measured against whichever date ended it, so a lapsed
    /// trial reports the days since rather than a sentinel. Only a plan with no
    /// end date at all — a free one — has genuinely nothing to count, and that
    /// is the one case that returns int.MaxValue.
    /// </summary>
    private static int DaysLeft(Subscription row)
    {
        var until = row.Status switch
        {
            SubscriptionStatus.Trialing => row.TrialEndsAt,
            SubscriptionStatus.Expired => row.EndsAt ?? row.TrialEndsAt,
            _ => row.EndsAt
        };

        return until is null
            ? int.MaxValue
            : (int)Math.Ceiling((until.Value - DateTimeOffset.UtcNow).TotalDays);
    }

    private static DateTimeOffset? NextRenewal(BillingPeriod period)
    {
        var now = DateTimeOffset.UtcNow;
        return period switch
        {
            BillingPeriod.Monthly => now.AddMonths(1),
            BillingPeriod.Quarterly => now.AddMonths(3),
            BillingPeriod.Yearly => now.AddYears(1),
            // Free and one-off do not run out.
            _ => null
        };
    }

    private static string PriceLabel(SubscriptionPlan p) => p.Period switch
    {
        BillingPeriod.Free => "Free",
        BillingPeriod.Monthly => $"₹{p.Price:N0} a month",
        BillingPeriod.Quarterly => $"₹{p.Price:N0} a quarter",
        BillingPeriod.Yearly => $"₹{p.Price:N0} a year",
        BillingPeriod.OneTime => $"₹{p.Price:N0} once",
        _ => $"₹{p.Price:N0}"
    };

    private static string Label(OwnerServiceType t) => t switch
    {
        OwnerServiceType.Home => "Home services",
        OwnerServiceType.Education => "Education",
        OwnerServiceType.Services => "Services",
        OwnerServiceType.Rooms => "room sharing",
        _ => t.ToString()
    };

    /// <summary>
    /// The answer when there is no subscription row to read at all. Zero trial
    /// days rather than a guess: this is not a trial that ended, it is an
    /// account the platform could not say anything about.
    /// </summary>
    private static EntitlementDto Lapsed() => new(
        "expired", false, 0, 0, null, null, null, null, null,
        0, [], null, null, null, 0, 0, 0);
}
