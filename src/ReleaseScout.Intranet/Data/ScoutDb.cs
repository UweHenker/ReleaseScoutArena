using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Data;

public sealed class ScoutDb(DbContextOptions<ScoutDb> options) : DbContext(options)
{
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<ApprovedProfile> Profiles => Set<ApprovedProfile>();
    public DbSet<ReleaseBuild> Releases => Set<ReleaseBuild>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ReportImage> Images => Set<ReportImage>();
    public DbSet<ReportEvent> Events => Set<ReportEvent>();
    public DbSet<PointRule> Rules => Set<PointRule>();
    public DbSet<Mission> Missions => Set<Mission>();
    public DbSet<PointEntry> Points => Set<PointEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder conventions)
    {
        conventions.Properties<Enum>().HaveConversion<string>();
        conventions.Properties<DateTime>().HaveConversion<UtcConverter>();
        conventions.Properties<Quarter>().HaveConversion<QuarterConverter>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Historie bleibt erhalten: Teilnehmer, Profile und Releases mit Meldungen sind nicht löschbar.
        model.Entity<Participant>().HasIndex(p => p.Account).IsUnique();
        model.Entity<ApprovedProfile>().HasKey(p => new { p.ProfileId, p.Version });
        model.Entity<ReleaseBuild>().HasIndex(r => new { r.ProductId, r.Build }).IsUnique();

        model.Entity<Report>(report =>
        {
            report.Property(r => r.Title).HasMaxLength(ReportPackage.MaxTitleLength);
            report.HasIndex(r => r.ReceivedAtUtc);
            report.HasOne(r => r.Participant).WithMany().HasForeignKey(r => r.ParticipantId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(r => r.ReleaseBuild).WithMany().HasForeignKey(r => r.ReleaseBuildId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(r => r.Profile).WithMany().HasForeignKey(r => new { r.ProfileId, r.ProfileVersion }).OnDelete(DeleteBehavior.Restrict);
            report.Property(r => r.Version).IsConcurrencyToken();
            report.HasIndex(r => new { r.Quarter, r.Status });
            report.HasOne(r => r.DuplicateOf).WithMany().HasForeignKey(r => r.DuplicateOfId).OnDelete(DeleteBehavior.Restrict);
            report.HasMany(r => r.Events).WithOne().HasForeignKey(e => e.ReportId);
            report.HasMany(r => r.Entries).WithOne().HasForeignKey(e => e.ReportId);
        });
        model.Entity<ReportEntry>(entry =>
        {
            entry.HasKey(e => new { e.ReportId, e.Id });
            entry.HasOne(e => e.Image).WithOne().HasForeignKey<ReportImage>(i => new { i.ReportId, i.EntryId });
        });
        model.Entity<ReportImage>().HasKey(i => new { i.ReportId, i.EntryId });

        model.Entity<ReportEvent>().HasOne(e => e.Participant).WithMany().HasForeignKey(e => e.ParticipantId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PointRule>().HasOne(r => r.CreatedBy).WithMany().HasForeignKey(r => r.CreatedById).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Mission>().HasOne(m => m.ReleaseBuild).WithMany().HasForeignKey(m => m.ReleaseBuildId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<PointEntry>(point =>
        {
            point.HasIndex(p => new { p.ProductId, p.Quarter });
            point.HasIndex(p => p.OperationId).IsUnique();
            point.HasOne(p => p.Participant).WithMany().HasForeignKey(p => p.ParticipantId).OnDelete(DeleteBehavior.Restrict);
            point.HasOne(p => p.CreatedBy).WithMany().HasForeignKey(p => p.CreatedById).OnDelete(DeleteBehavior.Restrict);
            point.HasOne(p => p.Report).WithMany().HasForeignKey(p => p.ReportId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private sealed class QuarterConverter() : ValueConverter<Quarter, int>(value => value.Key, value => Quarter.FromKey(value));

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
