using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Text.Json.Serialization;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Seed;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.BusinessLayer.Services;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);


builder.Configuration
    .AddUserSecrets(typeof(Program).Assembly, optional: true, reloadOnChange: false)
    .AddEnvironmentVariables();


var connection = builder.Configuration.GetConnectionString("Default");

if (string.IsNullOrWhiteSpace(connection))
{
    throw new InvalidOperationException(
        "ConnectionStrings:Default is not set. In development, store it with: "
        + "dotnet user-secrets set \"ConnectionStrings:Default\" \"<connection string>\" "
        + "--project EstateHub_Backend. Elsewhere, set the environment variable "
        + "ConnectionStrings__Default.");
}

builder.Services.AddDbContext<EstateHubContext>(options =>
    options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));

/* --------------------------------- auth ---------------------------------- */

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();

// A short dev key is fine; an empty one in production is not.
if (string.IsNullOrWhiteSpace(jwt.Key))
{
    if (builder.Environment.IsDevelopment())
    {
        jwt.Key = "dev-only-signing-key-change-me-before-you-deploy-anything";
    }
    else
    {
        throw new InvalidOperationException("Jwt:Key must be configured outside development.");
    }
}

builder.Services.AddSingleton(jwt);


builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<LeadService>();
builder.Services.AddScoped<ICatalogueService, CatalogueService>();
builder.Services.AddScoped<IServiceListingService, ServiceListingService>();
builder.Services.AddScoped<IMediaService, MediaService>();
builder.Services.AddScoped<IPropertyService, PropertyService>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<IBusinessResolver, BusinessResolver>();
builder.Services.AddScoped<IBusinessService, BusinessProfileService>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<IRoomService, RoomService>();
builder.Services.AddScoped<IRoomBookingService, RoomBookingService>();
builder.Services.AddScoped<IContactRequestService, ContactRequestService>();
builder.Services.AddScoped<ISubscriptionPlanService, SubscriptionPlanService>();
builder.Services.AddScoped<ISubscriptionService, SubscriptionService>();


builder.Services.AddSingleton(
    builder.Configuration.GetSection("Push").Get<PushOptions>() ?? new PushOptions());
builder.Services.AddSingleton<PushQueue>();

// Pop-ups on phones through the CorHub mobile app (Firebase Cloud Messaging).
// The service-account file is pasted on Super Admin → Integrations → Firebase.
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Firebase").Get<FirebaseOptions>() ?? new FirebaseOptions());
builder.Services.AddSingleton<FirebaseMessaging>();
builder.Services.AddHostedService<PushDispatcher>();
builder.Services.AddScoped<IPushService, PushService>();


builder.Services.AddSingleton(
    builder.Configuration.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions());
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Sms").Get<SmsOptions>() ?? new SmsOptions());
builder.Services.AddSingleton<WelcomeQueue>();
builder.Services.AddHostedService<WelcomeDispatcher>();
builder.Services.AddSingleton<PasswordResetMailer>();

// Morning and evening reminders for the last 3 days of a trial or plan (push + email).
builder.Services.AddHostedService<PlanReminderDispatcher>();

// Payments made straight to the Super Admin's UPI ID or bank, checked by hand.
builder.Services.AddScoped<IDirectPaymentService, DirectPaymentService>();
builder.Services.AddScoped<IBankStatementService, BankStatementService>();

// Services booked for a day and time: the day-before reminder, and the live
// position of whoever is on the way.
builder.Services.AddScoped<IServiceBookingService, ServiceBookingService>();

// Education: schools, colleges, institutes, tutors and consultants, with their courses.
builder.Services.AddScoped<EducationService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<EducationAdvancedService>();
builder.Services.AddScoped<EducationApplicationService>();
builder.Services.AddScoped<EducationReportService>();
builder.Services.AddScoped<TrainingCareerService>();
builder.Services.AddScoped<BusinessApprovalService>();

// Copies uploads that are only on this machine's disk into the database, once.
builder.Services.AddHostedService<MediaBackfill>();
builder.Services.AddHostedService<VisitReminderDispatcher>();


var razorpay = builder.Configuration.GetSection("Razorpay").Get<RazorpayOptions>()
               ?? new RazorpayOptions();

builder.Services.AddSingleton(razorpay);


builder.Services
    .AddHttpClient<IPaymentService, RazorpayPaymentService>(client =>
        RazorpayPaymentService.Configure(client, razorpay));

// Every payment to an owner goes through CorHub's Razorpay too; CorHub pays the owners.
builder.Services.AddHttpClient<RazorpayGateway>(client => RazorpayPaymentService.Configure(client, razorpay));
builder.Services.AddScoped<OwnerPaymentService>();

// Super Admin → Integrations: keys for Razorpay, SMTP, Twilio and calling saved
// in the database (secrets encrypted). They win over the values above and are
// written into those same settings objects, so a save needs no restart.
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Calling").Get<CallingOptions>() ?? new CallingOptions());
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Integrations").Get<IntegrationOptions>() ?? new IntegrationOptions());
builder.Services.AddSingleton<IntegrationSettingsService>();

// Today's exchange rates from rupees, for prices in other countries.
builder.Services.AddSingleton<ExchangeRateService>();
builder.Services.AddHostedService<IntegrationSettingsLoader>();


builder.Services.AddSingleton(_ => new MediaStorageOptions
{
    WebRootPath = Path.Combine(builder.Environment.ContentRootPath, "wwwroot"),
    Folder = "uploads",
    MaxBytes = 8 * 1024 * 1024
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

builder.Services.AddAuthorization();

/* --------------------------------- CORS ---------------------------------- */

const string WebOrigin = "web";

builder.Services.AddCors(options =>
{
    options.AddPolicy(WebOrigin, policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:4200",
                "https://corhub.cortracker360.com",
                "https://scm.cortracker360.com",
                "http://localhost:4469"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});


builder.Services.AddMemoryCache();

// Smaller answers: JSON compresses about 6x, which is most of the wait on a phone connection.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

builder.Services
    .AddControllers()
    .AddJsonOptions(o =>
    {
        // camelCase out of the box matches what the Angular app expects.
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "EstateHub API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the token from POST /api/auth/login."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

/* ------------------------- abuse limits (27 Nov 2026) ------------------------- */

// Each address (IP) gets a fair share. Sign-in and sign-up are kept tight so a
// password cannot be guessed by trying thousands; password reset tighter still.
static string ClientKey(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/json";
        await ctx.HttpContext.Response.WriteAsync(
            "{\"error\":\"Too many tries from this connection. Wait a minute and try again.\"}", ct);
    };
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(ClientKey(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("reset", http => RateLimitPartition.GetFixedWindowLimiter(ClientKey(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0 }));
    // Everything else: generous, only there to blunt floods.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        RateLimitPartition.GetFixedWindowLimiter(ClientKey(http),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
app.UseResponseCompression();

/* -------------------------------- pipeline ------------------------------- */



// Security headers on every answer (27 Nov 2026): no guessing file types (an
// upload is never run as a script), no framing of the API, no referrer leaks.
app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// The full list of API addresses (Swagger) is for developers. On the live site it
// stays closed unless "Swagger:Enabled" is true in appsettings.json.
var swaggerOn = app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", false);
if (swaggerOn)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "EstateHub API v1"));
}


// An upload this machine's disk does not have — because it was uploaded
// through another copy of the API, or the folder was replaced by a deployment
// — is fetched from the database and put back, just before the ordinary file
// handling looks for it.
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "";
    var reading = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

    if (reading && path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
    {
        try
        {
            var media = context.RequestServices.GetRequiredService<IMediaService>();
            var found = await media.RecoverAsync(path, context.RequestAborted);

            // Could not be written back to disk: answer with the bytes themselves.
            if (found is { OnDisk: false })
            {
                context.Response.ContentType = found.ContentType;
                context.Response.ContentLength = found.Content.Length;
                context.Response.Headers.CacheControl = "public, max-age=86400";
                if (!HttpMethods.IsHead(context.Request.Method))
                {
                    await context.Response.Body.WriteAsync(found.Content, context.RequestAborted);
                }
                return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The database being unreachable must not stop the files that are
            // on disk from being served.
            app.Logger.LogWarning(ex, "Could not look for {Path} in the database.", path);
        }
    }

    await next();
});

// Uploaded photographs are served straight off disk from /uploads.
app.UseStaticFiles();

app.UseCors(WebOrigin);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.MapGet("/", () => Results.Ok(new
{
    service = "EstateHub API",
    docs = swaggerOn ? "/swagger" : "off"
})).AllowAnonymous();


{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

    if (app.Configuration.GetValue("Database:MigrateOnStart", false))
    {
        await Seed.MigrateAsync(db);
    }

    // Profile photos need one extra column on the account table. Added here
    // if it is missing, so the API works against CorHub without anyone
    // having to run a migration by hand first. Does nothing once it exists.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.AccountPhoto);

    // Room bookings and owners' UPI / QR / bank details: two new tables,
    // created here the same way if they are not there yet.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.RoomBookings);

    // Direct plan payments: automatic checks, one use per transaction id, and
    // what is needed to undo a payment the Super Admin marks as not received.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.DirectPayChecks);

    // The Super Admin's uploaded bank statement lines, used to confirm plan payments.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.BankStatement);

    // Payment receipts (screenshots) uploaded with a transaction id.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.PaymentReceipt);

    // The city each browser is set to, so a new listing is announced to the
    // people looking there.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.PushCity);

    // Uploaded files are kept in the database as well as on disk.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.MediaBlobs);

    // A business's areas are listed under each city, so an area name may
    // repeat across cities.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.AreasPerCity);

    // Service bookings, with who is going and where each side last was.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.ServiceBookings);

    // An owner's saved team, and the people put on each booked visit.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.Team);

    // Owner plans are priced separately for Home, Education and Services.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.PlanType);

    // The advance an owner asks for on a service, and its payment on a booking.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.ServiceAdvance);

    // Education providers: profile, courses with fees, batches, and the lists
    // (boards, exams, facilities) their forms are built from.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.Education);

    // Education staff, yearly results, seats still free, topics, and the states
    // and countries a consultant serves.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationDetails);

    // The type an owner chose when the account was made, kept on the business.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.BusinessType);

    // Which of the three Education categories a business is (schools / training / abroad).
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationTrack);

    // Expiry emails: the day before a trial or plan ends, and when it has ended. Each sent once.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.ExpiryEmails);

    // A photo for each city on the city picker, uploaded by the Super Admin.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.CityPhotos);

    // Campus visits, demo classes and counselling as bookings; saved providers.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationBookings);

    // Ratings and reviews, and the score kept on each business.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.Reviews);

    // Placements by year, success stories, and what a consultant's service adds.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationAdvanced);

    // Admission applications, their documents and their history.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationApplications);

    // CorHub's one-time approval of a business. Providers already live are taken as approved.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.BusinessApproval);

    // The website each notified browser subscribed on.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.PushOrigin);

    // The Education upload page: trainers, live projects, fee options and pictures on a course.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationCourseDetails);
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.EducationSubType);
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.TrainingAndCareer);

    // Selling in every country: exchange rates, per-country plan prices, charged amounts.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.WorldPricing);

    // Payments to owners through CorHub's Razorpay, and CorHub's payouts to them.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.OwnerPayments);

    // The saved notification list (bell) and the CorHub mobile app's Firebase tokens.
    await db.Database.ExecuteSqlRawAsync(EstateHub.DataAccess.Migrations.SchemaPatches.MobilePush);

    // 3-day free trials for new owners and users (written once), and the
    // ₹1,399 yearly unlimited owner plan (added if missing).
    await PlatformDefaults.ApplyAsync(db);

    // Keys saved on the Super Admin's Integrations screen, applied before the
    // first request. If they cannot be read now, the loader tries every minute.
    try
    {
        await app.Services.GetRequiredService<IntegrationSettingsService>().ReloadAsync(CancellationToken.None);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Could not read the saved integration keys at start.");
    }

    if (app.Configuration.GetValue("Database:SeedOnStart", true))
    {
        await Seed.RunAsync(db);
    }

    // Five business groups instead of three (13 Nov 2026): categories, owners'
    // types, listings and plans moved once. Does nothing after the first run.
    await FiveGroups.ApplyAsync(db);

    // Owners who were listing before services had to be chosen have what they
    // already list written down as their choice. Adds only what is missing.
    await OfferRules.BackfillAsync(db);

    // The starting Education lists, and a profile with courses for every
    // business that was already advertising under Education. Adds only what
    // is missing.
    await EducationDefaults.ApplyAsync(db);

    // There is no approval step any more: owners publish directly. Anything
    // still waiting in the old review queue is published here, once — after
    // the first run nothing is pending, so this touches no rows.
    await db.Properties
        .Where(p => p.Status == ModerationStatus.Pending)
        .ExecuteUpdateAsync(s => s
            .SetProperty(p => p.Status, ModerationStatus.Approved)
            .SetProperty(p => p.ReviewedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
    await db.ServiceListings
        .Where(l => l.Status == ModerationStatus.Pending)
        .ExecuteUpdateAsync(s => s
            .SetProperty(l => l.Status, ModerationStatus.Approved)
            .SetProperty(l => l.ReviewedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
    await db.RoomListings
        .Where(r => r.Status == ModerationStatus.Pending)
        .ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, ModerationStatus.Approved)
            .SetProperty(r => r.ReviewedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
}

app.Run();
