using System.Text.RegularExpressions;

using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="ISubscriptionPlanService"/>
public partial class SubscriptionPlanService(EstateHubContext db) : ISubscriptionPlanService
{
    private IQueryable<SubscriptionPlan> Full => db.SubscriptionPlans.Include(p => p.Features);

    /* ------------------------------- reading ------------------------------- */

    public async Task<IReadOnlyList<SubscriptionPlanDto>> AllAsync(
        string? audience, CancellationToken ct)
    {
        var query = Full.AsNoTracking();

        if (Enum.TryParse<PlanAudience>(audience, ignoreCase: true, out var who))
        {
            query = query.Where(p => p.Audience == who);
        }

        var rows = await query
            .OrderBy(p => p.Audience)
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.Price)
            .ToListAsync(ct);

        // The Super Admin sees every plan's price in every other country.
        var countries = await PricedCountriesAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var manual = await db.PlanCountryPrices.AsNoTracking()
            .Where(x => ids.Contains(x.PlanId))
            .ToListAsync(ct);

        return rows.Select(p => ToDto(p) with
        {
            CountryPrices = countries
                .Select(c => PlanPricing.For(p, c, manual.FirstOrDefault(m => m.PlanId == p.Id && m.CountryId == c.Id)) is { } lp
                    ? new PlanCountryPriceDto(
                        lp.CountryId, lp.CountryName, lp.Currency, lp.Price, lp.WasPrice,
                        CurrencyRules.PriceLabel(lp.Price, p.Period, lp.Currency), lp.Manual, c.IsActive)
                    : null)
                .Where(x => x is not null)
                .Select(x => x!)
                .ToList()
        }).ToList();
    }

    public async Task<IReadOnlyList<SellingCountryDto>> SellingCountriesAsync(CancellationToken ct)
    {
        var rows = await db.Countries.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        return rows
            .Where(c => c.Currency is null || c.Currency == CurrencyRules.Base || c.RateFromInr is > 0)
            .Select(c => new SellingCountryDto(
                c.Id, c.Name, c.Code,
                c.Currency is null || c.Currency == CurrencyRules.Base
                    ? CurrencyRules.Base
                    : CurrencyRules.ChargeCurrency(c.Currency)))
            .ToList();
    }

    /// <summary>Countries that pay in something other than rupees.</summary>
    private Task<List<Country>> PricedCountriesAsync(CancellationToken ct) =>
        db.Countries.AsNoTracking()
            .Where(c => c.Currency != null && c.Currency != CurrencyRules.Base)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

    private static SubscriptionPlanDto Localize(
        SubscriptionPlanDto dto, SubscriptionPlan plan, Country country, PlanCountryPrice? manual) =>
        PlanPricing.For(plan, country, manual) is { } lp
            ? dto with
            {
                Price = lp.Price,
                WasPrice = lp.WasPrice,
                PriceLabel = CurrencyRules.PriceLabel(lp.Price, plan.Period, lp.Currency),
                Currency = lp.Currency,
                PriceInInr = plan.Price,
            }
            : dto;

    public async Task<IReadOnlyList<SubscriptionPlanDto>> PublicAsync(
        string audience, string? type, CancellationToken ct) =>
        await PublicAsync(audience, type, null, ct);

    public async Task<IReadOnlyList<SubscriptionPlanDto>> PublicAsync(
        string audience, string? type, string? countryId, CancellationToken ct)
    {
        if (!Enum.TryParse<PlanAudience>(audience, ignoreCase: true, out var who))
        {
            return [];
        }

        // An owner is shown the plans for their own type, and any sold to
        // every owner. No type given — or one nobody recognises — shows all.
        var only = OfferRules.ParseType(type).Type;

        var rows = await Full.AsNoTracking()
            .Where(p => p.Audience == who && p.Active)
            .Where(p => only == null || p.GroupId == null || p.GroupId == only)
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.Price)
            .ToListAsync(ct);

        // Priced for the buyer's country when one is given.
        var country = string.IsNullOrWhiteSpace(countryId)
            ? null
            : await db.Countries.AsNoTracking().FirstOrDefaultAsync(c => c.Id == countryId && c.IsActive, ct);
        if (country is null)
        {
            return rows.Select(ToDto).ToList();
        }

        var ids = rows.Select(r => r.Id).ToList();
        var manual = await db.PlanCountryPrices.AsNoTracking()
            .Where(m => m.CountryId == country.Id && ids.Contains(m.PlanId))
            .ToListAsync(ct);
        return rows.Select(p => Localize(ToDto(p), p, country, manual.FirstOrDefault(m => m.PlanId == p.Id))).ToList();
    }

    public async Task<SubscriptionPlanDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return row is null ? null : ToDto(row);
    }

    /* ------------------------------- writing ------------------------------- */

    public async Task<Result<SubscriptionPlanDto>> SaveAsync(
        SavePlanRequest req, CancellationToken ct)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length < 2)
        {
            return Result<SubscriptionPlanDto>.Invalid("Give the plan a name.");
        }

        if (!Enum.TryParse<PlanAudience>(req.Audience, ignoreCase: true, out var audience))
        {
            return Result<SubscriptionPlanDto>.Invalid("Say whether this is for owners or users.");
        }

        if (!Enum.TryParse<BillingPeriod>(req.Period, ignoreCase: true, out var period))
        {
            return Result<SubscriptionPlanDto>.Invalid("Choose how often it is charged.");
        }

        if (req.Price < 0)
        {
            return Result<SubscriptionPlanDto>.Invalid("A price cannot be negative.");
        }

        // "Free" and a price are a contradiction, and the pricing table would
        // have to pick one to show. Better to refuse than to guess.
        if (period == BillingPeriod.Free && req.Price > 0)
        {
            return Result<SubscriptionPlanDto>.Invalid(
                "A free plan cannot have a price. Set the price to 0, or choose a billing period.");
        }

        if (req.WasPrice is not null && req.WasPrice <= req.Price)
        {
            return Result<SubscriptionPlanDto>.Invalid(
                "The old price has to be higher than the new one, or there is no saving to show.");
        }

        var (typeOk, planType) = OfferRules.ParseType(req.Type);
        if (!typeOk)
        {
            return Result<SubscriptionPlanDto>.Invalid(
                "A plan is for one type of business ("
                + string.Join(", ", FiveGroups.Groups.Select(g => g.Name)) + ") — or for every owner.");
        }

        var code = Slug(string.IsNullOrWhiteSpace(req.Code) ? name : req.Code!);
        if (code.Length == 0)
        {
            return Result<SubscriptionPlanDto>.Invalid("That name cannot be turned into a code.");
        }

        var row = req.PlanId is null
            ? null
            : await Full.FirstOrDefaultAsync(p => p.Id == req.PlanId, ct);

        if (req.PlanId is not null && row is null)
        {
            return Result<SubscriptionPlanDto>.NotFound("That plan no longer exists.");
        }

        // A code has to be unique within its audience, and the message should
        // say so rather than letting a unique index surface as a 500.
        var clash = await db.SubscriptionPlans.AnyAsync(
            p => p.Audience == audience && p.Code == code && (row == null || p.Id != row.Id), ct);

        if (clash)
        {
            var who = audience == PlanAudience.Owner ? "an owner" : "a user";
            return Result<SubscriptionPlanDto>.Invalid(
                $"There is already {who} plan with the code \"{code}\". Give this one a different name or code.");
        }

        if (row is null)
        {
            row = new SubscriptionPlan { Audience = audience };
            db.SubscriptionPlans.Add(row);
        }

        row.Name = name;
        row.Code = code;
        row.Audience = audience;
        row.Tagline = Blank(req.Tagline);
        row.Price = req.Price;
        row.Period = period;
        row.WasPrice = req.WasPrice;
        row.Active = req.Active;
        row.SortOrder = req.SortOrder;

        // What the plan allows. Clamped rather than refused: a negative cap is
        // a slip of the keyboard, not a decision worth an error message.
        row.MaxServiceTypes = Math.Clamp(req.MaxServiceTypes, 0, 4);
        // Owner plans: 4 services, or 6 on a Pro plan. See ServiceAllowance.
        row.MaxServiceListings = ServiceAllowance.Stored(row, NonNegative(req.MaxServiceListings));
        row.MaxProperties = NonNegative(req.MaxProperties);
        row.MaxRooms = NonNegative(req.MaxRooms);

        // Only an owner plan has a type; a customer plan is for every customer.
        row.GroupId = audience == PlanAudience.Owner ? planType : null;

        row.UpdatedAt = DateTimeOffset.UtcNow;

        // Features are replaced wholesale: the screen edits the whole list, so
        // a partial merge would only reintroduce bullets somebody deleted.
        db.SubscriptionPlanFeatures.RemoveRange(row.Features);
        row.Features.Clear();

        var order = 0;
        foreach (var text in (req.Features ?? [])
                     .Where(f => !string.IsNullOrWhiteSpace(f))
                     .Select(f => f.Trim()))
        {
            row.Features.Add(new SubscriptionPlanFeature { Text = text, SortOrder = order++ });
        }

        await db.SaveChangesAsync(ct);

        // Prices in other countries: a figure is the Super Admin's own price
        // there; an empty one goes back to the converted rupee price.
        if (req.CountryPrices is { } prices)
        {
            foreach (var cp in prices)
            {
                if (cp.Price is < 0 || (cp.Price is { } pr && cp.WasPrice is { } wp && wp <= pr))
                {
                    return Result<SubscriptionPlanDto>.Invalid(
                        "A country price cannot be negative, and its old price has to be higher than the new one.");
                }
            }

            var existing = await db.PlanCountryPrices.Where(x => x.PlanId == row.Id).ToListAsync(ct);
            foreach (var cp in prices.Where(x => !string.IsNullOrWhiteSpace(x.CountryId)))
            {
                var have = existing.FirstOrDefault(x => x.CountryId == cp.CountryId);
                if (cp.Price is null)
                {
                    if (have is not null)
                    {
                        db.PlanCountryPrices.Remove(have);
                    }
                    continue;
                }
                if (have is null)
                {
                    have = new PlanCountryPrice { PlanId = row.Id, CountryId = cp.CountryId };
                    db.PlanCountryPrices.Add(have);
                }
                have.Price = cp.Price.Value;
                have.WasPrice = cp.WasPrice;
                have.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(ct);
        }

        // At most one plan per audience is drawn larger, so setting this one
        // clears the others rather than leaving two competing for the badge.
        if (req.Highlighted)
        {
            await SetHighlightAsync(row, ct);
        }
        else if (row.Highlighted)
        {
            row.Highlighted = false;
            await db.SaveChangesAsync(ct);
        }

        // Read back the way the Super Admin's list shows it, prices in other countries included.
        var saved = (await AllAsync(row.Audience.ToString(), ct)).First(p => p.Id == row.Id);
        return Result<SubscriptionPlanDto>.Success(saved);
    }

    public async Task<Result<SubscriptionPlanDto>> SetActiveAsync(
        Guid id, bool active, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (row is null)
        {
            return Result<SubscriptionPlanDto>.NotFound("That plan no longer exists.");
        }

        row.Active = active;
        // A plan nobody can buy should not still be the one drawn largest.
        if (!active)
        {
            row.Highlighted = false;
        }
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Result<SubscriptionPlanDto>.Success(ToDto(row));
    }

    public async Task<Result<SubscriptionPlanDto>> ReorderAsync(
        Guid id, int sortOrder, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (row is null)
        {
            return Result<SubscriptionPlanDto>.NotFound("That plan no longer exists.");
        }

        row.SortOrder = Math.Max(0, sortOrder);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Result<SubscriptionPlanDto>.Success(ToDto(row));
    }

    public async Task<Result<bool>> DeleteAsync(Guid id, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (row is null)
        {
            return Result<bool>.NotFound("That plan no longer exists.");
        }

        db.SubscriptionPlans.Remove(row);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /* ------------------------------- plumbing ------------------------------ */

    /// <summary>Makes this the one highlighted plan for its audience.</summary>
    private async Task SetHighlightAsync(SubscriptionPlan row, CancellationToken ct)
    {
        var others = await db.SubscriptionPlans
            .Where(p => p.Audience == row.Audience && p.Id != row.Id && p.Highlighted)
            .ToListAsync(ct);

        others.ForEach(p => p.Highlighted = false);
        row.Highlighted = true;

        await db.SaveChangesAsync(ct);
    }

    private static string? Blank(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Null stays null and means unlimited; a negative becomes zero.</summary>
    private static int? NonNegative(int? n) => n is null ? null : Math.Max(0, n.Value);

    /// <summary>"Growth Plan" becomes "growth-plan".</summary>
    private static string Slug(string s) =>
        NotSlug().Replace(s.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();

    /// <summary>
    /// "₹499 a month", "Free". Worked out here so the admin screen, a pricing
    /// page and an invoice cannot drift into wording it three different ways.
    /// </summary>
    private static string PriceLabel(decimal price, BillingPeriod period) =>
        CurrencyRules.PriceLabel(price, period, CurrencyRules.Base);

    private static SubscriptionPlanDto ToDto(SubscriptionPlan p) => new(
        p.Id,
        p.Audience.ToString().ToLowerInvariant(),
        p.Name,
        p.Code,
        p.Tagline,
        p.Price,
        p.Period.ToString().ToLowerInvariant(),
        PriceLabel(p.Price, p.Period),
        p.WasPrice,
        p.Highlighted,
        p.Active,
        p.SortOrder,
        p.MaxServiceTypes,
        p.Audience == PlanAudience.Owner ? ServiceAllowance.For(p) : p.MaxServiceListings,
        p.MaxProperties,
        p.MaxRooms,
        p.Features.OrderBy(f => f.SortOrder).Select(f => f.Text).ToList(),
        p.CreatedAt)
    {
        Type = p.GroupId
    };
}
