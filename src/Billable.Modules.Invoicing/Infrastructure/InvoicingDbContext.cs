using Billable.Common.Persistence;
using Billable.Modules.Invoicing.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billable.Modules.Invoicing.Infrastructure;

internal sealed class InvoicingDbContext(DbContextOptions<InvoicingDbContext> options) : DbContext(options)
{
    public const string InvoiceNumberSequence = "invoice_number_seq";

    public DbSet<Invoice> Invoices => Set<Invoice>();

    /// <summary>Next value of the invoice number sequence. Values are never reused (gaps are possible).</summary>
    public async Task<long> NextInvoiceNumberAsync(CancellationToken ct) =>
        await Database
            .SqlQueryRaw<long>($"SELECT nextval('{InvoicingModule.Schema}.{InvoiceNumberSequence}') AS \"Value\"")
            .SingleAsync(ct);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(InvoicingModule.Schema);
        modelBuilder.HasSequence<long>(InvoiceNumberSequence);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InvoicingDbContext).Assembly);
        modelBuilder.IgnoreDomainEvents().AddOutbox();
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.Number).HasMaxLength(20);
        builder.HasIndex(i => i.Number).IsUnique();
        builder.HasIndex(i => new { i.ClientId, i.Status });
        builder.Property(i => i.VoidReason).HasMaxLength(500);

        foreach (var money in new[] { nameof(Invoice.Total), nameof(Invoice.LateFee), nameof(Invoice.AmountPaid), nameof(Invoice.AmountCredited) })
        {
            builder.Property(money).HasPrecision(18, 2);
        }

        // Optimistic concurrency on PostgreSQL's xmin: protects payments vs. the late-fee job.
        builder.Property<uint>("Version").IsRowVersion();

        builder.OwnsMany(i => i.Lines, line =>
        {
            line.ToTable("invoice_lines");
            line.WithOwner().HasForeignKey("InvoiceId");
            line.HasKey(l => l.Id);
            line.Property(l => l.Id).ValueGeneratedNever();
            line.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
            line.Property(l => l.Description).HasMaxLength(500);
            line.Property(l => l.Quantity).HasPrecision(18, 2);
            line.Property(l => l.UnitPrice).HasPrecision(18, 2);
        });

        builder.OwnsMany(i => i.CreditNotes, note =>
        {
            note.ToTable("credit_notes");
            note.WithOwner().HasForeignKey("InvoiceId");
            note.HasKey(n => n.Id);
            note.Property(n => n.Id).ValueGeneratedNever();
            note.Property(n => n.Amount).HasPrecision(18, 2);
            note.Property(n => n.Reason).HasMaxLength(500);
        });

        builder.OwnsMany(i => i.Payments, payment =>
        {
            payment.ToTable("payment_allocations");
            payment.WithOwner().HasForeignKey("InvoiceId");
            payment.HasKey(p => p.PaymentId);
            payment.Property(p => p.PaymentId).ValueGeneratedNever();
            payment.Property(p => p.Amount).HasPrecision(18, 2);
        });

        builder.Navigation(i => i.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(i => i.CreditNotes).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(i => i.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
