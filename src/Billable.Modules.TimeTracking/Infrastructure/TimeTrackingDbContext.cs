using Billable.Common.Persistence;
using Billable.Modules.TimeTracking.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billable.Modules.TimeTracking.Infrastructure;

internal sealed class TimeTrackingDbContext(DbContextOptions<TimeTrackingDbContext> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();

    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TimeTrackingModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TimeTrackingDbContext).Assembly);
        modelBuilder.IgnoreDomainEvents().AddOutbox();
    }
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.HasIndex(p => p.ClientId);
    }
}

internal sealed class TimeEntryConfiguration : IEntityTypeConfiguration<TimeEntry>
{
    public void Configure(EntityTypeBuilder<TimeEntry> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Hours).HasPrecision(5, 2);
        builder.Property(e => e.Description).HasMaxLength(1000);
        builder.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId);
        builder.HasIndex(e => new { e.ClientId, e.Date });
        builder.HasIndex(e => e.InvoiceId);
        builder.HasIndex(e => e.ReservedUntil).HasFilter("reserved_until IS NOT NULL");

        // Optimistic concurrency on PostgreSQL's xmin: the expiry job and the InvoiceIssued handler may change the same entry.
        builder.Property<uint>("Version").IsRowVersion();
    }
}
