using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Security;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EstateHub.Backend.Controllers;

public class AuthController(
    EstateHubContext db,
    TokenService tokens,
    IMemoryCache cache,
    ISubscriptionService subscriptions,
    WelcomeQueue welcomes,
    PushQueue push,
    IMediaService media,
    PasswordResetMailer resetMailer,
    IWebHostEnvironment env) : ApiControllerBase
{
    /// <summary>Wrong passwords allowed on one email before it is locked for a while (27 Nov 2026).</summary>
    private const int LoginMaxMisses = 5;
    private static readonly TimeSpan LoginLock = TimeSpan.FromMinutes(15);

    private static string MissKey(string email) => "login-miss:" + email.Trim().ToLowerInvariant();

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req, CancellationToken ct)
    {
        var email = (req.Email ?? "").Trim();

        // Five wrong passwords lock the email for 15 minutes, from any address.
        // Counted for every email typed, real or not, so the lock gives nothing away.
        if (cache.TryGetValue<int>(MissKey(email), out var misses) && misses >= LoginMaxMisses)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                error = "Too many wrong passwords for this email. Wait 15 minutes, or use \"Forgot password\" to set a new one."
            });
        }

        var account = await db.Accounts
            .FirstOrDefaultAsync(a => a.Email == email, ct);

        // One message for both cases — telling a caller which half was wrong
        // hands them a way to enumerate accounts.
        if (account is null || !PasswordHasher.Verify(req.Password ?? "", account.PasswordHash))
        {
            cache.Set(MissKey(email), misses + 1, LoginLock);
            return Unauthorized(new { error = "That email and password do not match." });
        }
        cache.Remove(MissKey(email));
        if (!account.IsActive)
        {
            return Unauthorized(new { error = "This account has been disabled." });
        }

        var businessId = await db.Businesses
            .Where(b => b.OwnerId == account.Id)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        account.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var (token, expires) = tokens.Issue(account, businessId);
        return Ok(new AuthResponse(token, expires, account.ToDto(businessId)));
    }

    /* ------------------------------ registering ----------------------------- */

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req, CancellationToken ct)
    {
        var name = (req.Name ?? "").Trim();
        var email = (req.Email ?? "").Trim();

        if (name.Length < 2)
        {
            return BadRequest(new { error = "Enter your full name." });
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[A-Za-z]{2,}$") || !MailAddress.TryCreate(email, out _))
        {
            return BadRequest(new { error = "That does not look like an email address." });
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch((req.Phone ?? "").Trim(), @"^[0-9]{10}$"))
        {
            return BadRequest(new { error = "Enter a 10-digit mobile number." });
        }
        if (await db.Accounts.AnyAsync(a => a.Email == email, ct))
        {
            return Conflict(new { error = "An account with that email already exists. Sign in instead." });
        }
        if (PasswordProblem(req.Password) is { } weak)
        {
            return BadRequest(new { error = weak });
        }
        // Only these two roles can be self-selected; super admin is seeded.
        if (!Enum.TryParse<AccountRole>(req.Role, ignoreCase: true, out var role) ||
            role == AccountRole.SuperAdmin)
        {
            return BadRequest(new { error = "Choose whether you are looking or listing." });
        }

        // An owner says only what type of business this is as they sign up:
        // Home, Education or Services. The services themselves — up to four on
        // the free trial — are chosen after signing in, from that type alone.
        // Checked before the account is made, so a bad choice does not leave
        // half an account.
        var offers = new List<string>();
        string? businessType = null;
        string? eduTrack = null;
        string? eduSubType = null;
        if (role == AccountRole.Owner)
        {
            var type = (req.GroupId ?? "").Trim().ToLowerInvariant();
            if (!OfferRules.Types.Contains(type))
            {
                return BadRequest(new
                {
                    error = "Choose what your business offers: "
                            + string.Join(", ", FiveGroups.Groups.Select(g => g.Name)) + "."
                });
            }
            businessType = type;

            // An Education owner also says which of the three Education
            // categories they are; the dashboard and services follow it.
            if (type == FiveGroups.Education)
            {
                eduTrack = EducationTracks.Known(req.EduTrack);
                if (eduTrack is null)
                {
                    return BadRequest(new
                    {
                        error = "Choose your Education category: "
                                + string.Join(", ", EducationTracks.All.Select(t => t.Name)) + "."
                    });
                }
                if (eduTrack == EducationTracks.Schools && !string.IsNullOrWhiteSpace(req.EduSubType))
                {
                    eduSubType = EducationTracks.KnownSubType(req.EduSubType);
                    if (eduSubType is null)
                    {
                        return BadRequest(new
                        {
                            error = "Choose your Education business type: "
                                    + string.Join(", ", EducationTracks.SubTypes.Select(s => s.Name)) + "."
                        });
                    }
                }
            }

            offers = (req.Categories ?? [])
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .Distinct()
                .ToList();

            if (offers.Count > ServiceAllowance.Standard)
            {
                return BadRequest(new
                {
                    error = $"The free trial allows {ServiceAllowance.Standard} services. "
                            + $"Choose {ServiceAllowance.Standard} for now — a paid plan allows {ServiceAllowance.Pro}."
                });
            }

            var valid = await db.ServiceCategories.CountAsync(
                c => offers.Contains(c.Id) && c.GroupId == type, ct);
            if (valid != offers.Count)
            {
                return BadRequest(new
                {
                    error = $"Those services are not all under {OfferRules.TypeName(type)}. Choose from one type only."
                });
            }

            if (await EducationTracks.StrayAsync(db, eduTrack, offers, ct) is { } stray)
            {
                return BadRequest(new { error = stray });
            }
        }

        var account = new Account
        {
            Email = email,
            PasswordHash = PasswordHasher.Hash(req.Password),
            FullName = name,
            Phone = req.Phone?.Trim(),
            Role = role,
            Initials = InitialsOf(name),
            Colour = "#2c62b6",
            LastLoginAt = DateTimeOffset.UtcNow
        };

        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);

        // Every new account gets the free trial (its length is the Super
        // Admin's setting for that side). Done here rather than on first use
        // so the clock starts when they sign up.
        await subscriptions.StartTrialAsync(account.Id, ct);

        // The welcome email states when the trial ends; none when trials are off.
        var trialEndsAt = await db.Subscriptions.AsNoTracking()
            .Where(s => s.AccountId == account.Id && s.Status == SubscriptionStatus.Trialing)
            .Select(s => (DateTimeOffset?)s.TrialEndsAt)
            .FirstOrDefaultAsync(ct);

        // Sent in the background: the account exists whether or not the mail
        // server or the SMS gateway is answering right now.
        welcomes.Enqueue(new WelcomeNote(
            account.FullName, account.Email, account.Phone, account.Role.ToString(),
            trialEndsAt, businessType));

        // The business starts with the owner's own name and its type; the
        // services and the rest of the profile are filled in after signing in.
        Guid? businessId = null;
        if (businessType is not null)
        {
            var business = new Business
            {
                OwnerId = account.Id,
                TradeName = name,
                Phone = account.Phone,
                Email = account.Email,
                Initials = InitialsOf(name),
                GroupId = businessType,
                EduTrack = eduTrack,
                EduSubType = eduSubType
            };
            foreach (var categoryId in offers)
            {
                business.Categories.Add(new BusinessCategory { CategoryId = categoryId });
            }

            db.Businesses.Add(business);
            await db.SaveChangesAsync(ct);
            businessId = business.Id;

            // The Super Admin is told a new business has joined and needs checking.
            await AdminNotify.SendAsync(db, push, "New business registered",
                PushQueue.Preview($"{business.TradeName} ({businessType}) — {account.Email}. Check the profile and verify it."),
                "/admin/owners", $"admin-owner-{business.Id}", ct);
        }

        var (token, expires) = tokens.Issue(account, businessId);
        return Ok(new AuthResponse(token, expires, account.ToDto(businessId)));
    }

    /* ---------------------------- password reset ---------------------------- */

    /// <summary>In memory: a 15-minute code does not deserve a table.</summary>
    private const int ResetMinutes = 15;

    /// <summary>Wrong guesses allowed on one code before it is thrown away.</summary>
    private const int ResetMaxMisses = 5;

    private static string CacheKey(string email) => "reset:" + email.Trim().ToLowerInvariant();

    /// <summary>An issued code and how many wrong guesses it has had.</summary>
    private sealed class ResetTicket(string code)
    {
        public string Code { get; } = code;
        public int Misses;
    }

    /// <summary>
    /// Starts a reset. The code goes only to the account's inbox — never back
    /// to the caller, or anyone who knew an address could take the account.
    /// The reply is the same whether or not the address has an account, so it
    /// cannot be used to find out who is signed up.
    /// </summary>
    [HttpPost("forgot-password")]
    [EnableRateLimiting("reset")]
    [AllowAnonymous]
    public async Task<ActionResult<ForgotPasswordResponse>> Forgot(
        ForgotPasswordRequest req, CancellationToken ct)
    {
        var email = (req.Email ?? "").Trim();
        if (email.Length == 0)
        {
            return BadRequest(new { error = "Enter the email address on your account." });
        }

        var account = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Email == email, ct);

        string? code = null;
        if (account is { IsActive: true })
        {
            code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            cache.Set(CacheKey(email), new ResetTicket(code), TimeSpan.FromMinutes(ResetMinutes));
            resetMailer.Send(account.Email, account.FullName, code, ResetMinutes);
        }

        // Sent says whether email is switched on at all — the same for every
        // address. The code itself comes back only on a developer's machine.
        return Ok(new ForgotPasswordResponse(
            resetMailer.Enabled, ResetMinutes, env.IsDevelopment() ? code : null));
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("reset")]
    [AllowAnonymous]
    public async Task<IActionResult> Reset(ResetPasswordRequest req, CancellationToken ct)
    {
        var email = (req.Email ?? "").Trim();
        var key = CacheKey(email);

        if (!cache.TryGetValue<ResetTicket>(key, out var ticket) || ticket is null)
        {
            return BadRequest(new { error = "That code has expired or is not correct. Ask for a new one." });
        }

        var given = Encoding.UTF8.GetBytes((req.Code ?? "").Trim());
        var issued = Encoding.UTF8.GetBytes(ticket.Code);
        if (!CryptographicOperations.FixedTimeEquals(given, issued))
        {
            // A six-digit code falls to guessing unless the guesses run out.
            if (Interlocked.Increment(ref ticket.Misses) >= ResetMaxMisses)
            {
                cache.Remove(key);
                return BadRequest(new { error = "Too many wrong codes. Ask for a new one." });
            }
            return BadRequest(new { error = "That code is not correct." });
        }
        if (PasswordProblem(req.Password) is { } weak)
        {
            return BadRequest(new { error = weak });
        }

        var account = await db.Accounts.FirstOrDefaultAsync(a => a.Email == email, ct);
        if (account is null)
        {
            cache.Remove(key);
            return BadRequest(new { error = "That code has expired or is not correct. Ask for a new one." });
        }

        account.PasswordHash = PasswordHasher.Hash(req.Password);
        await db.SaveChangesAsync(ct);

        // One code, one use.
        cache.Remove(key);
        return NoContent();
    }

    /* --------------------------------- rules -------------------------------- */

    /// <summary>The reason a password is unacceptable, or null when it is fine.</summary>
    private static string? PasswordProblem(string? password)
    {
        password ??= "";
        if (password.Length < 8)
        {
            return "Use at least 8 characters in your password.";
        }
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return "Mix letters and numbers in your password.";
        }
        return null;
    }

    private static string InitialsOf(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0
            ? "U"
            : string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AccountDto>> Me(CancellationToken ct)
    {
        if (AccountId is null)
        {
            return Unauthorized();
        }

        var account = await db.Accounts.FindAsync([AccountId.Value], ct);
        if (account is null)
        {
            return NotFound();
        }

        var businessId = await db.Businesses
            .Where(b => b.OwnerId == account.Id)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        return Ok(account.ToDto(businessId));
    }

    /* ------------------------------ my profile ----------------------------- */

    /// <summary>Changes the signed-in person's own name and phone.</summary>
    [HttpPost("profile")]
    [Authorize]
    public async Task<ActionResult<AccountDto>> UpdateProfile(
        UpdateProfileRequest req, CancellationToken ct)
    {
        var account = AccountId is null ? null : await db.Accounts.FindAsync([AccountId.Value], ct);
        if (account is null)
        {
            return Unauthorized();
        }

        var name = (req.Name ?? "").Trim();
        if (name.Length < 2)
        {
            return BadRequest(new { error = "Enter your full name." });
        }
        if (name.Length > 160)
        {
            return BadRequest(new { error = "That name is too long." });
        }

        var phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
        if (phone is { Length: > 32 })
        {
            return BadRequest(new { error = "That phone number is too long." });
        }

        account.FullName = name;
        account.Initials = InitialsOf(name);
        account.Phone = phone;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Ok(account.ToDto(await BusinessOf(account.Id, ct)));
    }

    /// <summary>
    /// Uploads a profile photo for the signed-in person — user or owner — and
    /// makes it theirs. Send multipart/form-data with the image in `file`.
    /// </summary>
    [HttpPost("photo")]
    [Authorize]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<AccountDto>> UploadPhoto(IFormFile file, CancellationToken ct)
    {
        var account = AccountId is null ? null : await db.Accounts.FindAsync([AccountId.Value], ct);
        if (account is null)
        {
            return Unauthorized();
        }
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Choose a photo to upload." });
        }
        if (!(file.ContentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Use a JPG, PNG or WebP photo." });
        }

        await using var stream = file.OpenReadStream();
        var upload = new UploadedFile(file.FileName, file.ContentType!, file.Length, stream);

        var saved = await media.SaveAsync(upload, "avatar", null, account.Id, ct);
        if (!saved.Ok || saved.Value is null)
        {
            return BadRequest(new { error = saved.Error ?? "The photo could not be saved." });
        }

        account.PhotoUrl = saved.Value.Url;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Ok(account.ToDto(await BusinessOf(account.Id, ct)));
    }

    /// <summary>Takes the profile photo off. Initials show again.</summary>
    [HttpPost("photo/remove")]
    [Authorize]
    public async Task<ActionResult<AccountDto>> RemovePhoto(CancellationToken ct)
    {
        var account = AccountId is null ? null : await db.Accounts.FindAsync([AccountId.Value], ct);
        if (account is null)
        {
            return Unauthorized();
        }

        account.PhotoUrl = null;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Ok(account.ToDto(await BusinessOf(account.Id, ct)));
    }

    private Task<Guid?> BusinessOf(Guid accountId, CancellationToken ct) =>
        db.Businesses
            .Where(b => b.OwnerId == accountId)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);
}
