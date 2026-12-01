using CountryDocs.Domain;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserCountry> UserCountries => Set<UserCountry>();
    public DbSet<Recipient> Recipients => Set<Recipient>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<DraftDocument> DraftDocuments => Set<DraftDocument>();
    public DbSet<DecisionAttempt> DecisionAttempts => Set<DecisionAttempt>();
    public DbSet<DocumentSnapshot> DocumentSnapshots => Set<DocumentSnapshot>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Country>(entity => { entity.HasKey(item => item.Code); entity.Property(item => item.Code).HasMaxLength(2); entity.Property(item => item.Name).HasMaxLength(100); });
        modelBuilder.Entity<User>(entity => { entity.HasKey(item => item.Id); entity.HasIndex(item => item.Email).IsUnique(); entity.Property(item => item.Name).HasMaxLength(200); entity.Property(item => item.Email).HasMaxLength(320); entity.Property(item => item.PasswordHash).HasMaxLength(1000); });
        modelBuilder.Entity<UserCountry>(entity => { entity.HasKey(item => new { item.UserId, item.CountryCode }); entity.HasOne(item => item.User).WithMany(item => item.UserCountries).HasForeignKey(item => item.UserId); entity.HasOne(item => item.Country).WithMany(item => item.UserCountries).HasForeignKey(item => item.CountryCode); });
        modelBuilder.Entity<Recipient>(entity => { entity.HasKey(item => item.Id); entity.Property(item => item.Name).HasMaxLength(200); entity.HasOne(item => item.Country).WithMany(item => item.Recipients).HasForeignKey(item => item.CountryCode); });
        modelBuilder.Entity<Submission>(entity => { entity.HasKey(item => item.Id); entity.HasIndex(item => item.CountryCode); entity.Property(item => item.Title).HasMaxLength(200); entity.Property(item => item.Version).IsConcurrencyToken(); entity.HasOne(item => item.Country).WithMany().HasForeignKey(item => item.CountryCode).OnDelete(DeleteBehavior.Restrict); entity.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<DraftDocument>(entity => { entity.HasKey(item => item.SubmissionId); entity.Property(item => item.FileName).HasMaxLength(255); entity.Property(item => item.ContentType).HasMaxLength(100); entity.Property(item => item.Sha256).HasMaxLength(64); entity.HasOne(item => item.Submission).WithOne(item => item.DraftDocument).HasForeignKey<DraftDocument>(item => item.SubmissionId); entity.HasOne(item => item.UploadedBy).WithMany().HasForeignKey(item => item.UploadedById).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<DecisionAttempt>(entity => { entity.HasKey(item => item.Id); entity.HasIndex(item => new { item.SubmissionId, item.AttemptNo }).IsUnique(); entity.Property(item => item.Comment).HasMaxLength(2000); entity.HasOne(item => item.Submission).WithMany(item => item.Attempts).HasForeignKey(item => item.SubmissionId); entity.HasOne(item => item.Snapshot).WithMany(item => item.Attempts).HasForeignKey(item => item.SnapshotId).OnDelete(DeleteBehavior.Restrict); entity.HasOne(item => item.Reviewer).WithMany().HasForeignKey(item => item.ReviewerId).OnDelete(DeleteBehavior.Restrict); entity.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedById).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<DocumentSnapshot>(entity => { entity.HasKey(item => item.Id); entity.Property(item => item.FileName).HasMaxLength(255); entity.Property(item => item.ContentType).HasMaxLength(100); entity.Property(item => item.Sha256).HasMaxLength(64); });
        modelBuilder.Entity<AuditEvent>(entity => { entity.HasKey(item => item.Id); entity.HasIndex(item => item.SubmissionId); entity.Property(item => item.Action).HasMaxLength(50); entity.Property(item => item.CountryCode).HasMaxLength(2); entity.HasOne(item => item.Submission).WithMany(item => item.AuditEvents).HasForeignKey(item => item.SubmissionId); entity.HasOne(item => item.Actor).WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict); });
    }
}
