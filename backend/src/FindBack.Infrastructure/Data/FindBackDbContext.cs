using FindBack.Application.Common;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FindBack.Infrastructure.Data;

public class FindBackDbContext(DbContextOptions<FindBackDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<ReportStatus> ReportStatuses => Set<ReportStatus>();
    public DbSet<LostItem> LostItems => Set<LostItem>();
    public DbSet<FoundItem> FoundItems => Set<FoundItem>();
    public DbSet<ItemImage> ItemImages => Set<ItemImage>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimMessage> ClaimMessages => Set<ClaimMessage>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ReportFlag> ReportFlags => Set<ReportFlag>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ReportStatusHistory> ReportStatusHistory => Set<ReportStatusHistory>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<OneTimeCode> OneTimeCodes => Set<OneTimeCode>();
    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();
    public DbSet<MatchingConfiguration> MatchingConfigurations => Set<MatchingConfiguration>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(100).IsRequired();
            e.Property(u => u.PhoneNumber).HasMaxLength(32);
            e.Property(u => u.ConsentVersion).HasMaxLength(40);
            e.Property(u => u.DeactivationReason).HasMaxLength(300);
            e.HasIndex(u => u.AccountState);
            e.HasIndex(u => u.CreatedAt);
        });

        b.Entity<Category>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(80).IsRequired();
            e.Property(c => c.Description).HasMaxLength(300);
            e.HasIndex(c => c.Name).IsUnique();
            e.HasOne(c => c.Parent).WithMany(c => c.Children).HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasData(SeedData.Categories);
        });

        b.Entity<Location>(e =>
        {
            e.Property(l => l.Name).HasMaxLength(120).IsRequired();
            e.Property(l => l.NormalizedName).HasMaxLength(120).IsRequired();
            e.Property(l => l.AreaOrCity).HasMaxLength(120);
            e.Property(l => l.NormalizedArea).HasMaxLength(120).IsRequired();
            // Only curated places are shared between reports, so only they must be unique.
            e.HasIndex(l => new { l.NormalizedName, l.NormalizedArea }).IsUnique().HasFilter("[IsCurated] = 1");
            e.HasIndex(l => l.IsCurated);
            e.ToTable(t => t.HasCheckConstraint("CK_Locations_Coordinates",
                "(Latitude IS NULL AND Longitude IS NULL) OR (Latitude BETWEEN -90 AND 90 AND Longitude BETWEEN -180 AND 180)"));
        });

        b.Entity<ReportStatus>(e =>
        {
            e.ToTable("ReportStatuses");
            e.Property(s => s.Id).ValueGeneratedNever();
            e.Property(s => s.StatusName).HasMaxLength(30).IsRequired();
            e.Property(s => s.AppliesTo).HasMaxLength(10).IsRequired();
            e.HasData(Enum.GetValues<ReportStatusCode>().Select(s => new ReportStatus { Id = (int)s, StatusName = s.ToString(), AppliesTo = "Both" }));
        });

        ConfigureReport(b.Entity<LostItem>(), "LostItems");
        b.Entity<LostItem>(e =>
        {
            e.HasIndex(r => new { r.StatusId, r.IsDeleted, r.CategoryId, r.LostDate }).HasDatabaseName("IX_LostItems_Blocking");
        });
        ConfigureReport(b.Entity<FoundItem>(), "FoundItems");
        b.Entity<FoundItem>(e =>
        {
            e.Property(r => r.HoldingLocation).HasMaxLength(200);
            e.Property(r => r.WithheldDetails).HasMaxLength(500);
            e.HasIndex(r => new { r.StatusId, r.IsDeleted, r.CategoryId, r.FoundDate }).HasDatabaseName("IX_FoundItems_Blocking");
        });

        b.Entity<ItemImage>(e =>
        {
            e.Property(i => i.StorageKey).HasMaxLength(200).IsRequired();
            e.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
            e.Property(i => i.RemovalReason).HasMaxLength(300);
            e.HasOne(i => i.LostItem).WithMany().HasForeignKey(i => i.LostItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.FoundItem).WithMany().HasForeignKey(i => i.FoundItemId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(i => i.ItemType);
            e.Ignore(i => i.ItemId);
            e.ToTable(t => t.HasCheckConstraint("CK_ItemImages_OneParent", ExactlyOne("LostItemId", "FoundItemId")));
        });

        b.Entity<Match>(e =>
        {
            e.HasOne(m => m.LostItem).WithMany().HasForeignKey(m => m.LostItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(m => m.FoundItem).WithMany().HasForeignKey(m => m.FoundItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => new { m.LostItemId, m.FoundItemId }).IsUnique();
            e.HasIndex(m => m.FoundItemId);
            e.HasIndex(m => m.MatchStatus);
            e.Property(m => m.EvidenceJson).HasMaxLength(4000).IsRequired();
            e.Property(m => m.SettingsVersion).HasMaxLength(20);
            e.ToTable(t => t.HasCheckConstraint("CK_Matches_Score", "MatchScore >= 0 AND MatchScore <= 1"));
        });

        b.Entity<Claim>(e =>
        {
            e.HasOne(c => c.LostItem).WithMany().HasForeignKey(c => c.LostItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.FoundItem).WithMany().HasForeignKey(c => c.FoundItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Claimant).WithMany().HasForeignKey(c => c.ClaimantUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(c => c.Message).HasMaxLength(1000).IsRequired();
            e.OwnsMany(c => c.Answers, a => a.ToJson());
            e.Property(c => c.ReportReason).HasMaxLength(500);
            e.Property(c => c.ModerationNote).HasMaxLength(500);
            e.Property(c => c.ResponseNote).HasMaxLength(500);
            e.Property(c => c.SharedOwnerName).HasMaxLength(100);
            e.Property(c => c.SharedOwnerEmail).HasMaxLength(256);
            e.Property(c => c.SharedOwnerPhone).HasMaxLength(32);
            e.Property(c => c.SharedClaimantName).HasMaxLength(100);
            e.Property(c => c.SharedClaimantEmail).HasMaxLength(256);
            e.Property(c => c.SharedClaimantPhone).HasMaxLength(32);
            e.HasIndex(c => c.LostItemId);
            e.HasIndex(c => c.FoundItemId);
            // At most one accepted claim per report, enforced by the database even for simultaneous requests.
            e.HasIndex(c => c.LostItemId, "UX_Claims_OneAcceptedPerLostItem").IsUnique().HasFilter("[Status] = 1 AND [LostItemId] IS NOT NULL");
            e.HasIndex(c => c.FoundItemId, "UX_Claims_OneAcceptedPerFoundItem").IsUnique().HasFilter("[Status] = 1 AND [FoundItemId] IS NOT NULL");
            e.HasIndex(c => new { c.ClaimantUserId, c.Status });
            e.Ignore(c => c.ItemType);
            e.Ignore(c => c.ItemId);
            e.ToTable(t => t.HasCheckConstraint("CK_Claims_OneParent", ExactlyOne("LostItemId", "FoundItemId")));
        });

        b.Entity<ClaimMessage>(e =>
        {
            e.Property(m => m.Body).HasMaxLength(1000).IsRequired();
            e.HasOne(m => m.Claim).WithMany().HasForeignKey(m => m.ClaimId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.SenderUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => new { m.ClaimId, m.CreatedAt });
        });

        b.Entity<Notification>(e =>
        {
            e.Property(n => n.Title).HasMaxLength(120).IsRequired();
            e.Property(n => n.Message).HasMaxLength(500).IsRequired();
            e.Property(n => n.DedupeKey).HasMaxLength(120).IsRequired();
            e.Property(n => n.RelatedEntityType).HasMaxLength(30);
            e.Property(n => n.RelatedEntityId).HasMaxLength(64);
            e.HasIndex(n => new { n.UserId, n.DedupeKey }).IsUnique();
            e.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ReportFlag>(e =>
        {
            e.HasOne(f => f.LostItem).WithMany().HasForeignKey(f => f.LostItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(f => f.FoundItem).WithMany().HasForeignKey(f => f.FoundItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(f => f.ReportedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(f => f.Details).HasMaxLength(500).IsRequired();
            e.Property(f => f.ReviewOutcome).HasMaxLength(500);
            e.HasIndex(f => new { f.ReviewStatus, f.CreatedAt });
            e.Ignore(f => f.ItemType);
            e.Ignore(f => f.ItemId);
            e.ToTable(t => t.HasCheckConstraint("CK_ReportFlags_OneParent", ExactlyOne("LostItemId", "FoundItemId")));
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(a => a.Action).HasMaxLength(60).IsRequired();
            e.Property(a => a.EntityType).HasMaxLength(40).IsRequired();
            e.Property(a => a.EntityId).HasMaxLength(64).IsRequired();
            e.Property(a => a.Details).HasMaxLength(500);
            e.HasIndex(a => a.Timestamp);
            e.HasIndex(a => new { a.EntityType, a.EntityId });
            e.HasIndex(a => a.ActorUserId);
        });

        b.Entity<ReportStatusHistory>(e =>
        {
            e.ToTable("ReportStatusHistory");
            e.Property(h => h.Note).HasMaxLength(300);
            e.HasIndex(h => new { h.ItemType, h.ItemId });
        });

        b.Entity<RefreshToken>(e =>
        {
            e.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.UserId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OneTimeCode>(e =>
        {
            e.Property(c => c.CodeHash).HasMaxLength(64).IsRequired();
            e.Property(c => c.Subject).HasMaxLength(20);
            e.HasIndex(c => new { c.UserId, c.Purpose });
            e.HasIndex(c => c.CodeHash);
        });

        b.Entity<BackgroundJob>(e =>
        {
            e.Property(j => j.JobType).HasMaxLength(40).IsRequired();
            e.Property(j => j.Payload).HasMaxLength(1000).IsRequired();
            e.Property(j => j.LastError).HasMaxLength(1000);
            e.HasIndex(j => new { j.Status, j.NextAttemptAt });
        });

        b.Entity<MatchingConfiguration>(e =>
        {
            e.Property(c => c.Id).ValueGeneratedNever();
            var d = MatchingSettings.ProposalDefaults;
            e.HasData(new MatchingConfiguration
            {
                Id = 1,
                TextWeight = d.TextWeight,
                CategoryWeight = d.CategoryWeight,
                LocationWeight = d.LocationWeight,
                AttributeWeight = d.AttributeWeight,
                DateWeight = d.DateWeight,
                Threshold = d.Threshold,
                DateWindowDays = d.DateWindowDays,
                DateToleranceDays = d.DateToleranceDays,
                LocationRadiusKm = d.LocationRadiusKm,
                RelatedCategoryScore = d.RelatedCategoryScore,
                MaxCandidatesPerReport = d.MaxCandidatesPerReport,
                UpdatedAt = new DateTime(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc)
            });
        });
    }

    private static string ExactlyOne(string a, string b) =>
        $"({a} IS NOT NULL AND {b} IS NULL) OR ({a} IS NULL AND {b} IS NOT NULL)";

    private static void ConfigureReport<T>(EntityTypeBuilder<T> e, string table) where T : ItemReport
    {
        e.ToTable(table);
        e.Ignore(r => r.StatusCode);
        e.Ignore(r => r.IsPubliclyVisible);
        e.Ignore(r => r.ItemType);
        e.Ignore(r => r.EventDate);
        e.Property(r => r.Title).HasMaxLength(120).IsRequired();
        e.Property(r => r.Description).HasMaxLength(2000).IsRequired();
        e.Property(r => r.Color).HasMaxLength(60);
        e.Property(r => r.Brand).HasMaxLength(60);
        e.Property(r => r.Model).HasMaxLength(60);
        e.Property(r => r.Material).HasMaxLength(60);
        e.Property(r => r.Size).HasMaxLength(60);
        e.Property(r => r.IdentifyingMarks).HasMaxLength(500);
        e.Property(r => r.UniqueIdentifierHash).HasMaxLength(64);
        e.Property(r => r.UniqueIdentifierHint).HasMaxLength(20);
        e.Property(r => r.PlaceDetail).HasMaxLength(200);
        e.Property(r => r.SearchTitle).HasMaxLength(400).IsRequired();
        e.Property(r => r.SearchText).HasMaxLength(4000).IsRequired();
        e.Property(r => r.ModerationNote).HasMaxLength(300);
        e.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(r => r.Category).WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(r => r.Location).WithMany().HasForeignKey(r => r.LocationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(r => r.Status).WithMany().HasForeignKey(r => r.StatusId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(r => new { r.UserId, r.IsDeleted });
        e.HasIndex(r => r.CreatedAt);
        e.HasIndex(r => r.LocationId);
        e.HasIndex(r => r.UniqueIdentifierHash);
        e.HasIndex(r => r.ClosedAt);
    }
}
