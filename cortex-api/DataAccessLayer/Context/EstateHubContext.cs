using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.DataAccess.Context;

public class EstateHubContext(DbContextOptions<EstateHubContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<State> States => Set<State>();
    public DbSet<City> Cities => Set<City>();

    public DbSet<ServiceGroup> ServiceGroups => Set<ServiceGroup>();
    public DbSet<ServiceSection> ServiceSections => Set<ServiceSection>();
    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();
    public DbSet<CatalogueService> CatalogueServices => Set<CatalogueService>();

    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<BusinessCity> BusinessCities => Set<BusinessCity>();
    public DbSet<BusinessLocality> BusinessLocalities => Set<BusinessLocality>();
    public DbSet<BusinessHours> BusinessHours => Set<BusinessHours>();
    public DbSet<BusinessCategory> BusinessCategories => Set<BusinessCategory>();
    public DbSet<BusinessCategoryService> BusinessCategoryServices => Set<BusinessCategoryService>();
    public DbSet<BusinessPhoto> BusinessPhotos => Set<BusinessPhoto>();
    public DbSet<BusinessDocument> BusinessDocuments => Set<BusinessDocument>();

    public DbSet<Property> Properties => Set<Property>();
    public DbSet<PropertyAmenity> PropertyAmenities => Set<PropertyAmenity>();
    public DbSet<PropertyImage> PropertyImages => Set<PropertyImage>();
    public DbSet<PropertyDocument> PropertyDocuments => Set<PropertyDocument>();

    public DbSet<ServiceListing> ServiceListings => Set<ServiceListing>();
    public DbSet<ServiceListingImage> ServiceListingImages => Set<ServiceListingImage>();
    public DbSet<ServiceListingHighlight> ServiceListingHighlights => Set<ServiceListingHighlight>();
    public DbSet<ServiceListingLocality> ServiceListingLocalities => Set<ServiceListingLocality>();

    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadRecipient> LeadRecipients => Set<LeadRecipient>();
    public DbSet<LeadNote> LeadNotes => Set<LeadNote>();

    public DbSet<ModerationEvent> ModerationEvents => Set<ModerationEvent>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<PlanCountryPrice> PlanCountryPrices => Set<PlanCountryPrice>();
    public DbSet<OwnerPayment> OwnerPayments => Set<OwnerPayment>();
    public DbSet<AppNotification> AppNotifications => Set<AppNotification>();
    public DbSet<FcmToken> FcmTokens => Set<FcmToken>();
    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<RoomListing> RoomListings => Set<RoomListing>();
    public DbSet<RoomBed> RoomBeds => Set<RoomBed>();
    public DbSet<RoomBooking> RoomBookings => Set<RoomBooking>();
    public DbSet<ServiceBooking> ServiceBookings => Set<ServiceBooking>();
    public DbSet<ServiceBookingMember> ServiceBookingMembers => Set<ServiceBookingMember>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<EducationProfile> EducationProfiles => Set<EducationProfile>();
    public DbSet<EducationCourse> EducationCourses => Set<EducationCourse>();
    public DbSet<EducationBatch> EducationBatches => Set<EducationBatch>();
    public DbSet<EducationOption> EducationOptions => Set<EducationOption>();
    public DbSet<EducationProviderOption> EducationProviderOptions => Set<EducationProviderOption>();
    public DbSet<EducationStaff> EducationStaff => Set<EducationStaff>();
    public DbSet<EducationResult> EducationResults => Set<EducationResult>();
    public DbSet<SavedProvider> SavedProviders => Set<SavedProvider>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<EducationPlacement> EducationPlacements => Set<EducationPlacement>();
    public DbSet<EducationStory> EducationStories => Set<EducationStory>();
    public DbSet<EducationApplication> EducationApplications => Set<EducationApplication>();
    public DbSet<EducationApplicationDocument> EducationApplicationDocuments => Set<EducationApplicationDocument>();
    public DbSet<EducationApplicationEvent> EducationApplicationEvents => Set<EducationApplicationEvent>();
    public DbSet<JobVacancy> JobVacancies => Set<JobVacancy>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<CareerServiceRequest> CareerServiceRequests => Set<CareerServiceRequest>();
    public DbSet<BusinessApprovalEvent> BusinessApprovalEvents => Set<BusinessApprovalEvent>();
    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();
    public DbSet<BusinessPayout> BusinessPayouts => Set<BusinessPayout>();
    public DbSet<RoomAmenity> RoomAmenities => Set<RoomAmenity>();
    public DbSet<RoomImage> RoomImages => Set<RoomImage>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();
    public DbSet<MediaBlob> MediaBlobs => Set<MediaBlob>();

    public DbSet<MessageThread> MessageThreads => Set<MessageThread>();
    public DbSet<Message> Messages => Set<Message>();

    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<ContactRequest> ContactRequests => Set<ContactRequest>();

    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<SubscriptionPlanFeature> SubscriptionPlanFeatures =>
        Set<SubscriptionPlanFeature>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<BusinessServiceType> BusinessServiceTypes => Set<BusinessServiceType>();
    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Every enum is stored as its name. The database stays readable and
        // reordering a C# enum can never reinterpret existing rows.
        foreach (var entity in b.Model.GetEntityTypes())
        {
            foreach (var prop in entity.GetProperties())
            {
                var type = Nullable.GetUnderlyingType(prop.ClrType) ?? prop.ClrType;
                if (type.IsEnum)
                {
                    prop.SetProviderClrType(typeof(string));
                    prop.SetMaxLength(32);
                }
            }
        }

        /* ------------------------------ accounts ------------------------- */

        b.Entity<Account>(e =>
        {
            e.ToTable("account");
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(256).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(160).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.Initials).HasMaxLength(4);
            e.Property(x => x.Colour).HasMaxLength(16);
            e.Property(x => x.PhotoUrl).HasMaxLength(500);
        });

        b.Entity<Country>(e =>
        {
            e.ToTable("country");
            e.Property(x => x.Id).HasMaxLength(48);
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Code).HasMaxLength(4);
            e.Property(x => x.Currency).HasMaxLength(8);
            e.Property(x => x.RateFromInr).HasPrecision(18, 8);
            e.HasIndex(x => x.SortOrder);
        });

        b.Entity<State>(e =>
        {
            e.ToTable("state");
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.CountryId).HasMaxLength(48).IsRequired();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.CountryId, x.SortOrder });
            // Switching a country off hides its states; deleting one would
            // strand every listing in it, so the reference simply holds.
            e.HasOne(x => x.Country).WithMany(x => x.States)
                .HasForeignKey(x => x.CountryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<City>(e =>
        {
            e.ToTable("city");
            e.Property(x => x.Id).HasMaxLength(48);
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.State).HasMaxLength(80).IsRequired();
            e.Property(x => x.StateId).HasMaxLength(64);
            e.Property(x => x.PhotoUrl).HasMaxLength(400);
            e.Property(x => x.Landmark).HasMaxLength(32);
            e.HasIndex(x => new { x.StateId, x.SortOrder });
            e.HasOne(x => x.StateRef).WithMany(x => x.Cities)
                .HasForeignKey(x => x.StateId).OnDelete(DeleteBehavior.Restrict);
        });

        /* ----------------------------- catalogue ------------------------- */

        b.Entity<ServiceGroup>(e =>
        {
            e.ToTable("service_group");
            e.Property(x => x.Id).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
        });

        b.Entity<ServiceSection>(e =>
        {
            e.ToTable("service_section");
            e.HasIndex(x => new { x.GroupId, x.Name }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasOne(x => x.Group).WithMany(g => g!.Sections)
                .HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ServiceCategory>(e =>
        {
            e.ToTable("service_category");
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasOne(x => x.Group).WithMany(g => g!.Categories)
                .HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            // Both FKs cascade from the same root, which SQL Server refuses.
            e.HasOne(x => x.Section).WithMany(s => s!.Categories)
                .HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.GroupId);
        });

        b.Entity<CatalogueService>(e =>
        {
            e.ToTable("catalogue_service");
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.HasIndex(x => new { x.CategoryId, x.Name }).IsUnique();
            e.HasOne(x => x.Category).WithMany(c => c!.Services)
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ------------------------------ business ------------------------- */

        b.Entity<Business>(e =>
        {
            e.ToTable("business");
            // One business per owner account. The unique index is what makes
            // that a rule rather than a habit.
            e.HasIndex(x => x.OwnerId).IsUnique();
            e.Property(x => x.TradeName).HasMaxLength(160).IsRequired();
            e.Property(x => x.Tagline).HasMaxLength(240);
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Whatsapp).HasMaxLength(32);
            e.Property(x => x.Colour).HasMaxLength(16);
            e.Property(x => x.Initials).HasMaxLength(4);
            e.Property(x => x.GroupId).HasMaxLength(16);
            e.Property(x => x.EduTrack).HasMaxLength(16);
            e.Property(x => x.EduSubType).HasMaxLength(24);
            e.Property(x => x.RatingAvg).HasPrecision(3, 2);
            e.Property(x => x.ApprovalStatus).HasMaxLength(16).IsRequired();
            e.Property(x => x.ApprovalNote).HasMaxLength(400);
            e.HasOne(x => x.Owner).WithOne(a => a!.Business)
                .HasForeignKey<Business>(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint(
                "ck_business_since",
                "[TradingSince] IS NULL OR ([TradingSince] BETWEEN 1900 AND 2100)"));
        });

        b.Entity<BusinessCity>(e =>
        {
            e.ToTable("business_city");
            e.HasKey(x => new { x.BusinessId, x.CityId });
            e.HasOne(x => x.Business).WithMany(x => x!.Cities)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BusinessLocality>(e =>
        {
            e.ToTable("business_locality");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            // Not unique on the name: the same area name turns up in more than
            // one city. The save keeps them distinct per city instead.
            e.HasIndex(x => x.BusinessId);
            e.HasOne(x => x.Business).WithMany(x => x!.Localities)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BusinessHours>(e =>
        {
            e.ToTable("business_hours");
            e.HasKey(x => new { x.BusinessId, x.Day });
            e.HasOne(x => x.Business).WithMany(x => x!.Hours)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint(
                "ck_business_hours_present",
                "[IsClosed] = 1 OR ([Opens] IS NOT NULL AND [Closes] IS NOT NULL)"));
        });

        b.Entity<BusinessCategory>(e =>
        {
            e.ToTable("business_category");
            e.HasIndex(x => new { x.BusinessId, x.CategoryId }).IsUnique();
            e.HasIndex(x => x.CategoryId);
            e.Property(x => x.PriceFrom).HasPrecision(12, 2);
            e.Property(x => x.PriceUnit).HasMaxLength(48);
            e.HasOne(x => x.Business).WithMany(x => x!.Categories)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Category).WithMany()
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<BusinessCategoryService>(e =>
        {
            e.ToTable("business_category_service");
            e.HasKey(x => new { x.BusinessCategoryId, x.ServiceId });
            e.HasOne(x => x.BusinessCategory).WithMany(x => x!.Services)
                .HasForeignKey(x => x.BusinessCategoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Service).WithMany()
                .HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<BusinessPhoto>(e =>
        {
            e.ToTable("business_photo");
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasIndex(x => new { x.BusinessId, x.SortOrder });
            e.HasOne(x => x.Business).WithMany(x => x!.Photos)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BusinessDocument>(e =>
        {
            e.ToTable("business_document");
            e.Property(x => x.Name).HasMaxLength(240).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(64);
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasOne(x => x.Business).WithMany(x => x!.Documents)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ------------------------------ property ------------------------- */

        b.Entity<Property>(e =>
        {
            e.ToTable("property");
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Price).HasPrecision(14, 2);
            e.Property(x => x.Area).HasPrecision(12, 2);
            e.Property(x => x.Locality).HasMaxLength(120);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.Furnishing).HasMaxLength(64);
            e.Property(x => x.Facing).HasMaxLength(32);
            e.Property(x => x.Approval).HasMaxLength(64);
            e.Property(x => x.CoverFrom).HasMaxLength(16);
            e.Property(x => x.CoverTo).HasMaxLength(16);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.Status, x.Category, x.CityId });
            e.HasIndex(x => new { x.BusinessId, x.State });
            // The Super Admin's review queue: one status, newest first.
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.ClosedAmount).HasPrecision(14, 2);
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.HasOne(x => x.Business).WithMany(x => x!.Properties)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.City).WithMany()
                .HasForeignKey(x => x.CityId).OnDelete(DeleteBehavior.NoAction);

            // Co-working is always a rental, and only co-working has seats.
            // The database should say so, not the UI.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_property_price", "[Price] >= 0");
                t.HasCheckConstraint(
                    "ck_property_coworking_is_rental",
                    "[Category] <> 'Coworking' OR [Listing] = 'Rent'");
                t.HasCheckConstraint(
                    "ck_property_seats_only_coworking",
                    "[Seats] IS NULL OR [Category] = 'Coworking'");
                // A reason explains a refusal. Nothing else may carry one.
                t.HasCheckConstraint(
                    "ck_property_reason_only_rejected",
                    "[RejectionReason] IS NULL OR [Status] = 'Rejected'");
            });
        });

        b.Entity<PropertyAmenity>(e =>
        {
            e.ToTable("property_amenity");
            e.HasKey(x => new { x.PropertyId, x.Amenity });
            e.Property(x => x.Amenity).HasMaxLength(120);
            e.HasOne(x => x.Property).WithMany(x => x!.Amenities)
                .HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PropertyImage>(e =>
        {
            e.ToTable("property_image");
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasIndex(x => new { x.PropertyId, x.SortOrder });
            e.HasOne(x => x.Property).WithMany(x => x!.Images)
                .HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PropertyDocument>(e =>
        {
            e.ToTable("property_document");
            e.Property(x => x.Name).HasMaxLength(240).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(64);
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasOne(x => x.Property).WithMany(x => x!.Documents)
                .HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        /* --------------------------- service listing --------------------- */

        b.Entity<ServiceListing>(e =>
        {
            e.ToTable("service_listing");
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).IsRequired();
            e.Property(x => x.Price).HasPrecision(12, 2);
            e.Property(x => x.AdvanceAmount).HasPrecision(12, 2);
            e.Property(x => x.PriceUnit).HasMaxLength(48);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.Status, x.CategoryId, x.CityId });
            e.HasIndex(x => new { x.BusinessId, x.State });
            // The Super Admin's review queue: one status, newest first.
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.HasOne(x => x.Business).WithMany(x => x!.Listings)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Category).WithMany()
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Service).WithMany()
                .HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.City).WithMany()
                .HasForeignKey(x => x.CityId).OnDelete(DeleteBehavior.NoAction);

            // "Price on request" is the only listing allowed to carry no number.
            e.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "ck_service_listing_price_present",
                    "[Pricing] = 'Quote' OR [Price] IS NOT NULL");
                t.HasCheckConstraint(
                    "ck_service_listing_reason_only_rejected",
                    "[RejectionReason] IS NULL OR [Status] = 'Rejected'");
            });
        });

        b.Entity<ServiceListingImage>(e =>
        {
            e.ToTable("service_listing_image");
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasIndex(x => new { x.ListingId, x.SortOrder });
            e.HasOne(x => x.Listing).WithMany(x => x!.Images)
                .HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ServiceListingHighlight>(e =>
        {
            e.ToTable("service_listing_highlight");
            e.Property(x => x.Text).HasMaxLength(160).IsRequired();
            e.HasOne(x => x.Listing).WithMany(x => x!.Highlights)
                .HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ServiceListingLocality>(e =>
        {
            e.ToTable("service_listing_locality");
            e.HasKey(x => new { x.ListingId, x.Name });
            e.Property(x => x.Name).HasMaxLength(120);
            e.HasOne(x => x.Listing).WithMany(x => x!.Localities)
                .HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ------------------------------ enquiries ------------------------ */

        b.Entity<Lead>(e =>
        {
            e.ToTable("lead");
            e.Property(x => x.CustomerName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(32).IsRequired();
            e.Property(x => x.CustomerEmail).HasMaxLength(256);
            e.Property(x => x.Locality).HasMaxLength(120);
            e.Property(x => x.Requirement).IsRequired();
            e.Property(x => x.BudgetNote).HasMaxLength(160);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.CategoryId, x.CityId });
            e.HasOne(x => x.Customer).WithMany()
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Category).WithMany()
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Service).WithMany()
                .HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.NoAction);

            // A property enquiry must name a property, and so on.
            e.ToTable(t => t.HasCheckConstraint(
                "ck_lead_origin_target",
                "([Origin] = 'Property' AND [PropertyId] IS NOT NULL) OR " +
                "([Origin] = 'ServiceListing' AND [ListingId] IS NOT NULL) OR " +
                "([Origin] = 'Category' AND [CategoryId] IS NOT NULL)"));
        });

        b.Entity<LeadRecipient>(e =>
        {
            e.ToTable("lead_recipient");
            e.HasIndex(x => new { x.LeadId, x.BusinessId }).IsUnique();
            e.HasIndex(x => new { x.BusinessId, x.Status, x.CreatedAt });
            e.HasOne(x => x.Lead).WithMany(x => x!.Recipients)
                .HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<LeadNote>(e =>
        {
            e.ToTable("lead_note");
            e.Property(x => x.Body).IsRequired();
            e.HasIndex(x => new { x.LeadRecipientId, x.CreatedAt });
            e.HasOne(x => x.Recipient).WithMany(x => x!.Notes)
                .HasForeignKey(x => x.LeadRecipientId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Expense>(e =>
        {
            e.ToTable("expense");
            e.Property(x => x.Category).HasMaxLength(80).IsRequired();
            e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => new { x.BusinessId, x.SpentOn });
            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_expense_amount", "[Amount] > 0"));
        });

        /* ----------------------------- room sharing ----------------------- */

        b.Entity<RoomListing>(e =>
        {
            e.ToTable("room_listing");
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.PropertyName).HasMaxLength(160);
            e.Property(x => x.CityId).HasMaxLength(48).IsRequired();
            e.Property(x => x.Locality).HasMaxLength(120);
            e.Property(x => x.Address).HasMaxLength(400);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Rules).HasMaxLength(1000);
            e.Property(x => x.RentPerBed).HasPrecision(12, 2);
            e.Property(x => x.Deposit).HasPrecision(12, 2);

            // What the browse screen filters on.
            e.HasIndex(x => new { x.CityId, x.Status, x.State });
            e.HasIndex(x => new { x.BusinessId, x.State });
            // The Super Admin's review queue: one status, newest first.
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.RejectionReason).HasMaxLength(500);

            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.City).WithMany()
                .HasForeignKey(x => x.CityId).OnDelete(DeleteBehavior.Restrict);

            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_room_rent", "[RentPerBed] > 0");
                t.HasCheckConstraint(
                    "ck_room_reason_only_rejected",
                    "[RejectionReason] IS NULL OR [Status] = 'Rejected'");
            });
        });

        b.Entity<RoomBed>(e =>
        {
            e.ToTable("room_bed");
            e.Property(x => x.Label).HasMaxLength(80).IsRequired();
            e.Property(x => x.OccupantName).HasMaxLength(120);
            e.Property(x => x.OccupantPhone).HasMaxLength(24);
            e.Property(x => x.Rent).HasPrecision(12, 2);
            // Counting free beds per room is the commonest query on the site.
            e.HasIndex(x => new { x.RoomListingId, x.Status });
            e.HasOne(x => x.Room).WithMany(r => r.Beds)
                .HasForeignKey(x => x.RoomListingId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RoomBooking>(e =>
        {
            e.ToTable("room_booking");
            e.Property(x => x.BedLabel).HasMaxLength(80).IsRequired();
            e.Property(x => x.GuestName).HasMaxLength(120).IsRequired();
            e.Property(x => x.GuestPhone).HasMaxLength(24).IsRequired();
            e.Property(x => x.MonthlyRent).HasPrecision(12, 2);
            e.Property(x => x.AdvanceAmount).HasPrecision(12, 2);
            e.Property(x => x.PaymentMethod).HasMaxLength(16).IsRequired();
            e.Property(x => x.PaymentRef).HasMaxLength(64).IsRequired();
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.OwnerNote).HasMaxLength(500);
            e.HasIndex(x => x.AccountId);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasOne(x => x.Room).WithMany()
                .HasForeignKey(x => x.RoomListingId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ServiceBooking>(e =>
        {
            e.ToTable("service_booking");
            e.Property(x => x.ListingTitle).HasMaxLength(200).IsRequired();
            e.Property(x => x.CustomerName).HasMaxLength(120).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(24).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300).IsRequired();
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.OwnerNote).HasMaxLength(500);
            e.Property(x => x.AgentName).HasMaxLength(120);
            e.Property(x => x.AgentPhone).HasMaxLength(24);
            e.Property(x => x.TrackToken).HasMaxLength(64);
            e.Property(x => x.AgentLat).HasPrecision(9, 6);
            e.Property(x => x.AgentLng).HasPrecision(9, 6);
            e.Property(x => x.CustomerLat).HasPrecision(9, 6);
            e.Property(x => x.CustomerLng).HasPrecision(9, 6);
            e.Property(x => x.AdvanceAmount).HasPrecision(12, 2);
            e.Property(x => x.Purpose).HasMaxLength(16);
            e.Property(x => x.Place).HasMaxLength(16);
            e.Property(x => x.CourseName).HasMaxLength(160);
            e.Property(x => x.BatchName).HasMaxLength(120);
            e.Property(x => x.StudentName).HasMaxLength(120);
            e.Property(x => x.ParentName).HasMaxLength(120);
            e.Property(x => x.MeetingLink).HasMaxLength(400);
            e.Property(x => x.ProposedNote).HasMaxLength(300);
            e.Property(x => x.AdvanceMethod).HasMaxLength(16);
            e.Property(x => x.AdvanceRef).HasMaxLength(64);
            e.Property(x => x.AdvanceReceiptUrl).HasMaxLength(500);
            e.Property(x => x.AdvanceReceiptHash).HasMaxLength(64);
            e.HasIndex(x => x.AccountId);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            // What the reminder round looks for every few minutes.
            e.HasIndex(x => new { x.Status, x.ScheduledAt });
            e.HasIndex(x => x.TrackToken).IsUnique();
        });

        b.Entity<TeamMember>(e =>
        {
            e.ToTable("team_member");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(24);
            e.Property(x => x.Role).HasMaxLength(80);
            e.HasIndex(x => x.BusinessId);
        });

        b.Entity<ServiceBookingMember>(e =>
        {
            e.ToTable("service_booking_member");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(24);
            e.Property(x => x.Role).HasMaxLength(80);
            e.Property(x => x.TrackToken).HasMaxLength(64);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.HasIndex(x => x.BookingId);
            e.HasIndex(x => x.TrackToken).IsUnique();
            // Goes with the booking it belongs to.
            e.HasOne<ServiceBooking>().WithMany()
                .HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ----------------------------- education ----------------------------- */

        b.Entity<EducationProfile>(e =>
        {
            e.ToTable("education_profile");
            e.HasKey(x => x.BusinessId);
            e.Property(x => x.ProviderType).HasMaxLength(16).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            e.Property(x => x.LogoUrl).HasMaxLength(1024);
            e.Property(x => x.CityId).HasMaxLength(48).IsRequired();
            e.Property(x => x.Area).HasMaxLength(120);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.OwnershipType).HasMaxLength(80);
            e.Property(x => x.Affiliation).HasMaxLength(200);
            e.Property(x => x.Recognition).HasMaxLength(200);
            e.Property(x => x.Accreditation).HasMaxLength(200);
            e.Property(x => x.Website).HasMaxLength(200);
            e.Property(x => x.SocialLinks).HasMaxLength(800);
            e.Property(x => x.TeachingApproach).HasMaxLength(1500);
            e.Property(x => x.Highlights).HasMaxLength(1500);
            e.Property(x => x.ClassesFrom).HasMaxLength(40);
            e.Property(x => x.ClassesTo).HasMaxLength(40);
            e.Property(x => x.Qualification).HasMaxLength(200);
            e.Property(x => x.Languages).HasMaxLength(200);
            e.Property(x => x.Availability).HasMaxLength(300);
            e.Property(x => x.Modes).HasMaxLength(80);
            e.Property(x => x.AdmissionNote).HasMaxLength(500);
            e.Property(x => x.StatesServed).HasMaxLength(800);
            e.Property(x => x.CountriesServed).HasMaxLength(800);
            e.Property(x => x.MinFee).HasPrecision(12, 2);
            e.Property(x => x.MinFeeFrequency).HasMaxLength(16);
            e.Property(x => x.PlacementPercent).HasPrecision(5, 2);
            // What a results page asks for: published providers in a city.
            e.HasIndex(x => new { x.IsPublished, x.CityId });
            e.HasOne(x => x.Business).WithOne()
                .HasForeignKey<EducationProfile>(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EducationCourse>(e =>
        {
            e.ToTable("education_course");
            e.Property(x => x.CategoryId).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Duration).HasMaxLength(80);
            e.Property(x => x.Eligibility).HasMaxLength(300);
            e.Property(x => x.Fee).HasPrecision(12, 2);
            e.Property(x => x.FeeFrequency).HasMaxLength(16);
            e.Property(x => x.RegistrationFee).HasPrecision(12, 2);
            e.Property(x => x.AdmissionFee).HasPrecision(12, 2);
            e.Property(x => x.Mode).HasMaxLength(16);
            e.Property(x => x.Intake).HasMaxLength(80);
            e.Property(x => x.DocumentsRequired).HasMaxLength(600);
            e.Property(x => x.Board).HasMaxLength(60);
            e.Property(x => x.ClassLevel).HasMaxLength(80);
            e.Property(x => x.Topics).HasMaxLength(600);
            e.Property(x => x.LiveProjectsNote).HasMaxLength(400);
            e.Property(x => x.FeePlans).HasMaxLength(800);
            e.Property(x => x.Photos).HasMaxLength(1600);
            e.Property(x => x.ServiceKind).HasMaxLength(16);
            e.Property(x => x.VisaType).HasMaxLength(80);
            e.Property(x => x.Countries).HasMaxLength(600);
            e.Property(x => x.Process).HasMaxLength(2000);
            e.Property(x => x.Timeline).HasMaxLength(120);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => x.CategoryId);
        });

        b.Entity<EducationPlacement>(e =>
        {
            e.ToTable("education_placement");
            e.Property(x => x.PlacedPercent).HasPrecision(5, 2);
            e.Property(x => x.HighestPackage).HasPrecision(8, 2);
            e.Property(x => x.AveragePackage).HasPrecision(8, 2);
            e.Property(x => x.LowestPackage).HasPrecision(8, 2);
            e.Property(x => x.Recruiters).HasMaxLength(1500);
            e.Property(x => x.Roles).HasMaxLength(800);
            e.Property(x => x.InternshipNote).HasMaxLength(500);
            e.Property(x => x.ProofUrl).HasMaxLength(1024);
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.Property(x => x.ReviewNote).HasMaxLength(300);
            // One row per provider per year.
            e.HasIndex(x => new { x.BusinessId, x.Year }).IsUnique();
        });

        b.Entity<BusinessApprovalEvent>(e =>
        {
            e.ToTable("business_approval_event");
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.Property(x => x.Note).HasMaxLength(400);
            e.Property(x => x.ActorName).HasMaxLength(120).IsRequired();
            e.Property(x => x.ActorRole).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.BusinessId);
        });

        b.Entity<EducationApplication>(e =>
        {
            e.ToTable("education_application");
            e.Property(x => x.CourseName).HasMaxLength(160).IsRequired();
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.Property(x => x.StudentName).HasMaxLength(120);
            e.Property(x => x.Gender).HasMaxLength(16);
            e.Property(x => x.Phone).HasMaxLength(24);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Address).HasMaxLength(400);
            e.Property(x => x.PhotoUrl).HasMaxLength(1024);
            e.Property(x => x.ParentName).HasMaxLength(120);
            e.Property(x => x.ParentRelation).HasMaxLength(40);
            e.Property(x => x.ParentPhone).HasMaxLength(24);
            e.Property(x => x.ParentOccupation).HasMaxLength(120);
            e.Property(x => x.Qualification).HasMaxLength(160);
            e.Property(x => x.PreviousInstitution).HasMaxLength(200);
            e.Property(x => x.Board).HasMaxLength(80);
            e.Property(x => x.Marks).HasMaxLength(40);
            e.Property(x => x.Statement).HasMaxLength(1000);
            e.Property(x => x.RegistrationFee).HasPrecision(12, 2);
            e.Property(x => x.PayMethod).HasMaxLength(16);
            e.Property(x => x.PayRef).HasMaxLength(64);
            e.Property(x => x.ReceiptUrl).HasMaxLength(1024);
            e.Property(x => x.ReceiptHash).HasMaxLength(64);
            e.Property(x => x.InterviewNote).HasMaxLength(400);
            e.Property(x => x.OwnerNote).HasMaxLength(400);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasIndex(x => x.AccountId);
            e.HasIndex(x => x.PayRef);
        });

        b.Entity<EducationApplicationDocument>(e =>
        {
            e.ToTable("education_application_document");
            e.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Url).HasMaxLength(1024).IsRequired();
            e.HasIndex(x => x.ApplicationId);
        });

        b.Entity<EducationApplicationEvent>(e =>
        {
            e.ToTable("education_application_event");
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.By).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.ApplicationId);
        });

        b.Entity<EducationStory>(e =>
        {
            e.ToTable("education_story");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Course).HasMaxLength(160);
            e.Property(x => x.Organisation).HasMaxLength(160);
            e.Property(x => x.Outcome).HasMaxLength(160);
            e.Property(x => x.PhotoUrl).HasMaxLength(1024);
            e.Property(x => x.Text).HasMaxLength(1000);
            e.HasIndex(x => x.BusinessId);
        });

        b.Entity<EducationBatch>(e =>
        {
            e.ToTable("education_batch");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Days).HasMaxLength(80);
            e.Property(x => x.Timing).HasMaxLength(80);
            e.Property(x => x.Mode).HasMaxLength(16);
            e.Property(x => x.Instructor).HasMaxLength(120);
            e.Property(x => x.Location).HasMaxLength(160);
            e.HasIndex(x => x.CourseId);
            e.HasIndex(x => x.BusinessId);
            // Goes with the course it belongs to.
            e.HasOne(x => x.Course).WithMany(c => c!.Batches)
                .HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EducationStaff>(e =>
        {
            e.ToTable("education_staff");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Designation).HasMaxLength(120);
            e.Property(x => x.Subject).HasMaxLength(160);
            e.Property(x => x.Qualification).HasMaxLength(200);
            e.Property(x => x.PhotoUrl).HasMaxLength(1024);
            e.HasIndex(x => x.BusinessId);
        });

        b.Entity<EducationResult>(e =>
        {
            e.ToTable("education_result");
            e.Property(x => x.Exam).HasMaxLength(160).IsRequired();
            e.Property(x => x.PassPercent).HasPrecision(5, 2);
            e.Property(x => x.TopScore).HasMaxLength(120);
            e.Property(x => x.Note).HasMaxLength(400);
            e.HasIndex(x => new { x.BusinessId, x.Year });
        });

        b.Entity<SavedProvider>(e =>
        {
            e.ToTable("saved_provider");
            e.HasKey(x => new { x.AccountId, x.BusinessId });
            e.HasIndex(x => x.BusinessId);
        });

        b.Entity<Review>(e =>
        {
            e.ToTable("review");
            e.Property(x => x.AuthorName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Aspects).HasMaxLength(300);
            e.Property(x => x.Text).HasMaxLength(2000);
            e.Property(x => x.Basis).HasMaxLength(16).IsRequired();
            e.Property(x => x.Reply).HasMaxLength(1000);
            e.Property(x => x.ReportReason).HasMaxLength(500);
            e.Property(x => x.HiddenReason).HasMaxLength(300);
            // One review per customer per business.
            e.HasIndex(x => new { x.BusinessId, x.AccountId }).IsUnique();
            e.HasIndex(x => x.AccountId);
        });

        b.Entity<EducationOption>(e =>
        {
            e.ToTable("education_option");
            e.Property(x => x.Kind).HasMaxLength(24).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(32);
            e.HasIndex(x => new { x.Kind, x.SortOrder });
        });

        b.Entity<EducationProviderOption>(e =>
        {
            e.ToTable("education_provider_option");
            e.HasKey(x => new { x.BusinessId, x.OptionId });
            e.HasIndex(x => x.OptionId);
            e.HasOne(x => x.Option).WithMany()
                .HasForeignKey(x => x.OptionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BankStatementLine>(e =>
        {
            e.ToTable("bank_statement_line");
            e.Property(x => x.LineKey).HasMaxLength(64).IsRequired();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Refs).HasMaxLength(300);
            e.Property(x => x.Narration).HasMaxLength(500);
            e.Property(x => x.FileName).HasMaxLength(200);
            // The same statement uploaded twice must not add its lines twice.
            e.HasIndex(x => x.LineKey).IsUnique();
            e.HasIndex(x => x.MatchedPaymentId);
            e.HasIndex(x => x.TxnDate);
        });

        b.Entity<BusinessPayout>(e =>
        {
            e.ToTable("business_payout");
            e.HasKey(x => x.BusinessId);
            e.Property(x => x.BusinessId).ValueGeneratedNever();
            e.Property(x => x.UpiId).HasMaxLength(100);
            e.Property(x => x.UpiName).HasMaxLength(120);
            e.Property(x => x.QrUrl).HasMaxLength(500);
            e.Property(x => x.BankHolder).HasMaxLength(120);
            e.Property(x => x.BankAccount).HasMaxLength(40);
            e.Property(x => x.BankIfsc).HasMaxLength(20);
            e.Property(x => x.BankName).HasMaxLength(120);
        });

        b.Entity<RoomAmenity>(e =>
        {
            e.ToTable("room_amenity");
            e.Property(x => x.Amenity).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Room).WithMany(r => r.Amenities)
                .HasForeignKey(x => x.RoomListingId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RoomImage>(e =>
        {
            e.ToTable("room_image");
            e.Property(x => x.Url).HasMaxLength(400).IsRequired();
            e.HasOne(x => x.Room).WithMany(r => r.Images)
                .HasForeignKey(x => x.RoomListingId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ------------------------------- messages ------------------------- */

        b.Entity<MessageThread>(e =>
        {
            e.ToTable("message_thread");
            e.Property(x => x.CustomerName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(24).IsRequired();
            e.Property(x => x.CustomerPhoneKey).HasMaxLength(16).IsRequired();
            e.Property(x => x.CustomerEmail).HasMaxLength(256);

            // The owner's inbox is read by business, newest first.
            e.HasIndex(x => new { x.BusinessId, x.LastMessageAt });
            // A second message from the same person about the same listing has
            // to find its thread, not start another notification. Matched on
            // the canonical key, never on what they happened to type.
            e.HasIndex(x => new { x.BusinessId, x.PropertyId, x.CustomerPhoneKey });
            e.HasIndex(x => new { x.BusinessId, x.ListingId, x.CustomerPhoneKey });
            e.HasIndex(x => new { x.BusinessId, x.RoomId, x.CustomerPhoneKey });

            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);

            // A thread reaches a business twice — directly, and through the
            // listing it is about — so SQL Server refuses a second cascade
            // path. These stay NoAction and the services detach the thread
            // themselves before deleting a listing, which is also the only
            // behaviour that keeps the conversation readable afterwards.
            e.HasOne(x => x.Property).WithMany()
                .HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Listing).WithMany()
                .HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Room).WithMany()
                .HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Message>(e =>
        {
            e.ToTable("message");
            e.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            e.HasIndex(x => new { x.ThreadId, x.CreatedAt });
            // What the notification badge counts.
            e.HasIndex(x => new { x.ThreadId, x.FromOwner, x.ReadAt });
            e.HasOne(x => x.Thread).WithMany(x => x.Messages)
                .HasForeignKey(x => x.ThreadId).OnDelete(DeleteBehavior.Cascade);
        });

        /* -------------------------------- media --------------------------- */

        b.Entity<MediaFile>(e =>
        {
            e.ToTable("media_file");
            e.Property(x => x.Kind).HasMaxLength(24).IsRequired();
            e.Property(x => x.OriginalName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            e.Property(x => x.StoragePath).HasMaxLength(400).IsRequired();
            e.Property(x => x.Url).HasMaxLength(400).IsRequired();
            e.HasIndex(x => new { x.BusinessId, x.Kind });
            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t => t.HasCheckConstraint("ck_media_size", "[ByteSize] > 0"));
        });

        b.Entity<MediaBlob>(e =>
        {
            e.ToTable("media_blob");
            e.HasKey(x => x.MediaId);
            e.Property(x => x.Content).IsRequired();
            // Goes when the file's row goes, however that row is removed.
            e.HasOne<MediaFile>().WithOne()
                .HasForeignKey<MediaBlob>(x => x.MediaId).OnDelete(DeleteBehavior.Cascade);
        });

        /* ------------------------------- billing -------------------------- */

        b.Entity<Invoice>(e =>
        {
            e.ToTable("invoice");
            // Bill numbers are shown to customers, so they must not collide
            // within a business. Two businesses may both have EH-0001.
            e.HasIndex(x => new { x.BusinessId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.Property(x => x.Number).HasMaxLength(24).IsRequired();
            e.Property(x => x.CustomerName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(24).IsRequired();
            e.Property(x => x.CustomerEmail).HasMaxLength(256);
            e.Property(x => x.CustomerAddress).HasMaxLength(400);
            e.Property(x => x.Note).HasMaxLength(600);
            // A bill raised for a bed keeps the link, so the rent history of a
            // bed can be read back. No FK: deleting a room must not take the
            // money record with it.
            e.HasIndex(x => new { x.BusinessId, x.BedId });
            e.Property(x => x.TaxPercent).HasPrecision(5, 2);
            e.Property(x => x.Discount).HasPrecision(14, 2);
            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_invoice_tax", "[TaxPercent] >= 0 AND [TaxPercent] <= 100");
                t.HasCheckConstraint("ck_invoice_discount", "[Discount] >= 0");
            });
        });

        b.Entity<InvoiceLine>(e =>
        {
            e.ToTable("invoice_line");
            e.Property(x => x.Description).HasMaxLength(300).IsRequired();
            e.Property(x => x.Unit).HasMaxLength(32);
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.Rate).HasPrecision(14, 2);
            e.HasOne(x => x.Invoice).WithMany(x => x.Lines)
                .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_invoice_line_qty", "[Quantity] > 0"));
        });

        b.Entity<Payment>(e =>
        {
            e.ToTable("payment");
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.Property(x => x.Reference).HasMaxLength(120);
            e.HasIndex(x => new { x.InvoiceId, x.ReceivedOn });
            e.HasOne(x => x.Invoice).WithMany(x => x.Payments)
                .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_payment_amount", "[Amount] > 0"));
        });

        b.Entity<ContactRequest>(e =>
        {
            e.ToTable("contact_request");
            e.Property(x => x.Message).HasMaxLength(600);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.RejectionReason).HasMaxLength(400);

            // One row per business, requester and channel. Re-asking after a
            // refusal reopens that row, so the owner's queue counts people
            // waiting rather than times they clicked.
            e.HasIndex(x => new { x.BusinessId, x.RequesterId, x.Channel }).IsUnique();

            // The owner's queue: their requests, newest first.
            e.HasIndex(x => new { x.BusinessId, x.CreatedAt });
            // The user's side: what they have asked for, and what came back.
            e.HasIndex(x => new { x.RequesterId, x.CreatedAt });

            e.HasOne(x => x.Business).WithMany()
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);

            // A business reaches an account through its owner as well, so SQL
            // Server refuses a second cascade path. Removing an account clears
            // its requests explicitly, the same way threads are handled.
            e.HasOne(x => x.Requester).WithMany()
                .HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<SubscriptionPlan>(e =>
        {
            e.ToTable("subscription_plan");
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Code).HasMaxLength(60).IsRequired();
            e.Property(x => x.Tagline).HasMaxLength(200);
            e.Property(x => x.Price).HasPrecision(12, 2);
            e.Property(x => x.WasPrice).HasPrecision(12, 2);
            e.Property(x => x.GroupId).HasMaxLength(16);

            // A code identifies a plan within its audience, so "free" can exist
            // for owners and for users without one shadowing the other.
            e.HasIndex(x => new { x.Audience, x.Code }).IsUnique();

            // How the pricing table is read: one audience, in order.
            e.HasIndex(x => new { x.Audience, x.SortOrder });

            e.ToTable(t => t.HasCheckConstraint(
                "ck_subscription_plan_price", "[Price] >= 0"));
        });

        b.Entity<SubscriptionPayment>(e =>
        {
            e.ToTable("subscription_payment");
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.ChargedAmount).HasPrecision(14, 3);
            e.Property(x => x.CountryId).HasMaxLength(48);
            e.Property(x => x.OrderId).HasMaxLength(64);
            e.Property(x => x.PaymentRef).HasMaxLength(64);
            e.Property(x => x.Signature).HasMaxLength(256);
            e.Property(x => x.FailureReason).HasMaxLength(300);

            // The gateway's order id is how a webhook finds its way back here,
            // and it has to find exactly one row. Filtered, because a manual
            // payment has no order and several nulls are not a clash.
            e.HasIndex(x => x.OrderId).IsUnique().HasFilter("[OrderId] IS NOT NULL");

            // A UPI or bank transaction id pays for one plan, once. The
            // database refuses a second row with the same one, so two people
            // sending the same id at the same moment cannot both get through.
            e.HasIndex(x => x.PaymentRef)
                .IsUnique()
                .HasDatabaseName("UX_subscription_payment_DirectRef")
                .HasFilter("[PaymentRef] IS NOT NULL AND [Channel] IN ('Upi', 'BankTransfer')");

            e.Property(x => x.ReceiptUrl).HasMaxLength(500);
            e.Property(x => x.ReceiptHash).HasMaxLength(64);
            e.Property(x => x.ReceiptAmount).HasPrecision(12, 2);
            e.Property(x => x.ReceiptText).HasMaxLength(2000);
            // One receipt image pays for one plan, once.
            e.HasIndex(x => x.ReceiptHash).IsUnique().HasFilter("[ReceiptHash] IS NOT NULL");

            // How the account's own history is read: newest first.
            e.HasIndex(x => new { x.AccountId, x.CreatedAt });

            e.HasOne(x => x.Account).WithMany()
                .HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);

            // A plan is never deleted out from under a payment: the record of
            // what somebody paid for has to survive the price list changing.
            e.HasOne(x => x.Plan).WithMany()
                .HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.NoAction);

            e.ToTable(t => t.HasCheckConstraint(
                "ck_subscription_payment_amount", "[Amount] >= 0"));
        });

        b.Entity<SubscriptionPlanFeature>(e =>
        {
            e.ToTable("subscription_plan_feature");
            e.Property(x => x.Text).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.PlanId, x.SortOrder });
            e.HasOne(x => x.Plan).WithMany(x => x.Features)
                .HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Subscription>(e =>
        {
            e.ToTable("subscription");

            // One per account: this answers "what may this account do today",
            // and two answers to that question is one too many.
            e.HasIndex(x => x.AccountId).IsUnique();

            // Finding what has lapsed is the one sweep this table exists for.
            e.HasIndex(x => new { x.Status, x.TrialEndsAt });

            e.HasOne(x => x.Account).WithMany()
                .HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);

            // A plan that is still being sold must not be deletable out from
            // under the people on it; the service refuses that case with a
            // message rather than letting the database decide.
            e.HasOne(x => x.Plan).WithMany()
                .HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<BusinessServiceType>(e =>
        {
            e.ToTable("business_service_type");
            e.HasIndex(x => new { x.BusinessId, x.Type }).IsUnique();
            e.HasOne(x => x.Business).WithMany(x => x.ServiceTypes)
                .HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PushSubscription>(e =>
        {
            e.ToTable("push_subscription");
            // A browser's push address is unique to it, so one row per device.
            e.Property(x => x.Endpoint).HasMaxLength(800).IsRequired();
            e.HasIndex(x => x.Endpoint).IsUnique();
            e.Property(x => x.P256dh).HasMaxLength(200).IsRequired();
            e.Property(x => x.Auth).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.AccountId);
            e.Property(x => x.CityId).HasMaxLength(48);
            e.HasIndex(x => x.CityId);
            e.Property(x => x.Origin).HasMaxLength(200);
            e.HasOne(x => x.Account).WithMany()
                .HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AppNotification>(e =>
        {
            e.ToTable("app_notification");
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Body).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Url).HasMaxLength(300).IsRequired();
            e.Property(x => x.Tag).HasMaxLength(120);
            e.HasIndex(x => new { x.AccountId, x.CreatedAt });
        });

        b.Entity<FcmToken>(e =>
        {
            e.ToTable("fcm_token");
            e.Property(x => x.Token).HasMaxLength(400).IsRequired();
            e.HasIndex(x => x.Token).IsUnique();
            e.Property(x => x.Platform).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.AccountId);
        });

        b.Entity<OwnerPayment>(e =>
        {
            e.ToTable("owner_payment");
            e.Property(x => x.Kind).HasMaxLength(24).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.OrderId).HasMaxLength(64);
            e.Property(x => x.PaymentRef).HasMaxLength(64);
            e.Property(x => x.Signature).HasMaxLength(256);
            e.Property(x => x.FailureReason).HasMaxLength(300);
            e.Property(x => x.Payout).HasMaxLength(16).IsRequired();
            e.Property(x => x.PayoutRef).HasMaxLength(100);
            e.Property(x => x.Problem).HasMaxLength(300);
            e.HasIndex(x => x.OrderId);
        });

        b.Entity<PlanCountryPrice>(e =>
        {
            e.ToTable("plan_country_price");
            e.HasKey(x => new { x.PlanId, x.CountryId });
            e.Property(x => x.CountryId).HasMaxLength(48);
            e.Property(x => x.Price).HasPrecision(14, 3);
            e.Property(x => x.WasPrice).HasPrecision(14, 3);
        });

        b.Entity<PlatformSetting>(e =>
        {
            e.ToTable("platform_setting");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Value).IsRequired();
        });

        b.Entity<ModerationEvent>(e =>
        {
            e.ToTable("moderation_event");
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => new { x.Entity, x.EntityId, x.CreatedAt });
        });

        b.Entity<JobVacancy>(e =>
        {
            e.ToTable("job_vacancy");
            e.Property(x => x.JobTitle).HasMaxLength(160).IsRequired();
            e.Property(x => x.CategoryId).HasMaxLength(64);
            e.Property(x => x.Subcategory).HasMaxLength(120);
            e.Property(x => x.CompanyName).HasMaxLength(160);
            e.Property(x => x.RequiredQualification).HasMaxLength(200);
            e.Property(x => x.RequiredSkills).HasMaxLength(500);
            e.Property(x => x.ExperienceRange).HasMaxLength(60);
            e.Property(x => x.SalaryRange).HasMaxLength(80);
            e.Property(x => x.Country).HasMaxLength(80);
            e.Property(x => x.State).HasMaxLength(80);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.JobType).HasMaxLength(24).IsRequired();
            e.Property(x => x.WorkMode).HasMaxLength(24).IsRequired();
            e.Property(x => x.ContactDetails).HasMaxLength(240);
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasIndex(x => new { x.CategoryId, x.Status });
        });

        b.Entity<JobApplication>(e =>
        {
            e.ToTable("job_application");
            e.Property(x => x.CandidateName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Email).HasMaxLength(160);
            e.Property(x => x.Mobile).HasMaxLength(24);
            e.Property(x => x.Qualification).HasMaxLength(160);
            e.Property(x => x.Experience).HasMaxLength(80);
            e.Property(x => x.Skills).HasMaxLength(400);
            e.Property(x => x.CurrentLocation).HasMaxLength(120);
            e.Property(x => x.ExpectedSalary).HasMaxLength(80);
            e.Property(x => x.ResumeUrl).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.OwnerNote).HasMaxLength(500);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasIndex(x => new { x.JobVacancyId, x.Status });
            e.HasIndex(x => x.AccountId);
        });

        b.Entity<CareerServiceRequest>(e =>
        {
            e.ToTable("career_service_request");
            e.Property(x => x.ServiceKind).HasMaxLength(24).IsRequired();
            e.Property(x => x.ServiceName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CustomerName).HasMaxLength(120).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(24);
            e.Property(x => x.CustomerEmail).HasMaxLength(160);
            e.Property(x => x.DeliveryMode).HasMaxLength(32);
            e.Property(x => x.PreferredTiming).HasMaxLength(80);
            e.Property(x => x.ResumeUrl).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.OwnerNote).HasMaxLength(500);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasIndex(x => x.AccountId);
        });
    }

    /// <summary>Keeps every UpdatedAt honest without callers having to remember.</summary>
    public override int SaveChanges()
    {
        Touch();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        Touch();
        return base.SaveChangesAsync(ct);
    }

    private void Touch()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Modified)
            {
                continue;
            }
            var prop = entry.Metadata.FindProperty("UpdatedAt");
            if (prop is not null)
            {
                entry.Property("UpdatedAt").CurrentValue = now;
            }
        }
    }
}
