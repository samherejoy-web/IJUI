using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace InfoJoy.Api.Data;

public class InfoJoyContext : IdentityDbContext<AppUser>
{
    public InfoJoyContext(DbContextOptions<InfoJoyContext> options) : base(options) { }

    // Core
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserList> UserLists => Set<UserList>();
    public DbSet<UserListItem> UserListItems => Set<UserListItem>();
    public DbSet<Download> Downloads => Set<Download>();
    public DbSet<FileUpload> FileUploads => Set<FileUpload>();
    public DbSet<ExchangeData> ExchangeData => Set<ExchangeData>();

    // Phase 3 — Search power + Notifications
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Activity> Activities => Set<Activity>();

    // Phase 4 — Suppression + Sequencing
    public DbSet<SuppressionList> SuppressionLists => Set<SuppressionList>();
    public DbSet<SuppressionRecord> SuppressionRecords => Set<SuppressionRecord>();
    public DbSet<UserSequence> UserSequences => Set<UserSequence>();

    // Phase 5 — Billing
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<PaymentHistory> PaymentHistories => Set<PaymentHistory>();

    // Phase 6 — Contact Reveals
    // NOTE: Run: DROP DATABASE InfoJoyDB in SQL Server to apply new table (EF uses EnsureCreatedAsync)
    public DbSet<ContactReveal> ContactReveals => Set<ContactReveal>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // ── Contact ──────────────────────────────────────────────────────────
        builder.Entity<Contact>(e => {
            e.HasKey(x => x.LeadProfileId);
            e.HasIndex(x => x.Email);
            e.HasIndex(x => x.CompanyId);
            e.HasIndex(x => x.SeniorityLevel);
            e.HasIndex(x => new { x.FirstName, x.LastName });
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Title).HasMaxLength(200);
            e.HasOne(x => x.Company)
             .WithMany(c => c.Contacts)
             .HasForeignKey(x => x.CompanyId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Company ──────────────────────────────────────────────────────────
        builder.Entity<Company>(e => {
            e.HasKey(x => x.CompanyId);
            e.HasIndex(x => x.CompanyName);
            e.HasIndex(x => x.IndustryType);
            e.HasIndex(x => x.Country);
            e.Property(x => x.CompanyName).HasMaxLength(200);
            e.Property(x => x.CompanyURL).HasMaxLength(300);
            e.Property(x => x.Technology).HasMaxLength(500);
        });

        // ── Tenant ───────────────────────────────────────────────────────────
        builder.Entity<Tenant>(e => {
            e.HasKey(x => x.TenantId);
            e.Property(x => x.TenantId).HasMaxLength(100);
        });

        // ── UserList / UserListItem ───────────────────────────────────────────
        builder.Entity<UserList>(e => {
            e.HasKey(x => x.ListId);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => x.CreatedBy);
        });

        builder.Entity<UserListItem>(e => {
            e.HasKey(x => x.ItemId);
            e.HasIndex(x => x.ListId);
            e.HasIndex(x => x.LeadProfileId);
            e.HasOne(x => x.List)
             .WithMany(l => l.Items)
             .HasForeignKey(x => x.ListId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Download ─────────────────────────────────────────────────────────
        builder.Entity<Download>(e => {
            e.HasKey(x => x.MyDownloadsId);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => x.CreatedBy);
            e.HasIndex(x => x.ExportStatus);
        });

        // ── FileUpload / ExchangeData ─────────────────────────────────────────
        builder.Entity<FileUpload>(e => {
            e.HasKey(x => x.FileUploadId);
            e.HasIndex(x => x.TenantId);
        });

        builder.Entity<ExchangeData>(e => {
            e.HasKey(x => x.ExchangeDataId);
            e.HasIndex(x => x.TenantId);
        });

        // ── AppUser ─────────────────────────────────────────────────────────
        builder.Entity<AppUser>()
            .HasIndex(u => u.RefreshTokenFamily)
            .HasDatabaseName("IX_AspNetUsers_RefreshTokenFamily");

        // ── SavedSearch ──────────────────────────────────────────────────────
        builder.Entity<SavedSearch>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.SearchType });
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.SearchType).HasMaxLength(20);
        });

        // ── Notification ─────────────────────────────────────────────────────
        builder.Entity<Notification>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedOnUtc });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Type).HasMaxLength(20);
        });

        // ── Activity ─────────────────────────────────────────────────────────
        builder.Entity<Activity>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CreatedOnUtc });
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.EntityType).HasMaxLength(50);
        });

        // ── SuppressionList / SuppressionRecord ──────────────────────────────
        builder.Entity<SuppressionList>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.ListName).HasMaxLength(200);
            e.Property(x => x.ListType).HasMaxLength(20);
        });

        builder.Entity<SuppressionRecord>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ListId, x.Value }).IsUnique()
             .HasDatabaseName("IX_SuppressionRecord_ListId_Value");
            e.HasOne(x => x.List)
             .WithMany(l => l.Records)
             .HasForeignKey(x => x.ListId)
             .OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Value).HasMaxLength(300);
        });

        // ── UserSequence ─────────────────────────────────────────────────────
        builder.Entity<UserSequence>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.EntityType }).IsUnique()
             .HasDatabaseName("IX_UserSequence_UserId_EntityType");
            e.Property(x => x.EntityType).HasMaxLength(20);
        });

        // ── SubscriptionPlan ─────────────────────────────────────────────────
        builder.Entity<SubscriptionPlan>(e => {
            e.HasKey(x => x.Id);
            e.Property(x => x.PlanName).HasMaxLength(100);
            e.Property(x => x.Price).HasColumnType("decimal(18,2)");
        });

        // ── TenantSubscription ───────────────────────────────────────────────
        builder.Entity<TenantSubscription>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TenantId).IsUnique()
             .HasDatabaseName("IX_TenantSubscription_TenantId");
            e.HasIndex(x => x.StripeSubscriptionId);
            e.HasOne(x => x.Plan)
             .WithMany()
             .HasForeignKey(x => x.PlanId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // ── PaymentHistory ────────────────────────────────────────────────────
        builder.Entity<PaymentHistory>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => x.StripePaymentIntentId);
            e.Property(x => x.Amount).HasColumnType("decimal(18,2)");
        });

        // ── ContactReveal ─────────────────────────────────────────────────────
        builder.Entity<ContactReveal>(e => {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.LeadProfileId });
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.RevealedOnUtc);
        });
    }
}
