namespace Billable.Modules.Invoicing.Domain;

public enum InvoiceLineKind
{
    Time,
    Manual,
}

/// <summary>Part of the Invoice aggregate. Only the aggregate creates or removes lines.</summary>
public sealed class InvoiceLine
{
    private InvoiceLine()
    {
    }

    public Guid Id { get; private set; }

    public InvoiceLineKind Kind { get; private set; }

    public string Description { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>Set for lines billed from tracked time.</summary>
    public Guid? TimeEntryId { get; private set; }

    public decimal Amount => Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    internal static InvoiceLine ForTime(Guid timeEntryId, string description, decimal hours, decimal hourlyRate) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Kind = InvoiceLineKind.Time,
            Description = description,
            Quantity = hours,
            UnitPrice = hourlyRate,
            TimeEntryId = timeEntryId,
        };

    internal static InvoiceLine Manual(string description, decimal quantity, decimal unitPrice) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Kind = InvoiceLineKind.Manual,
            Description = description,
            Quantity = quantity,
            UnitPrice = unitPrice,
        };
}

/// <summary>Reduces the open balance of an issued invoice; the invoice itself never changes.</summary>
public sealed class CreditNote
{
    private CreditNote()
    {
    }

    internal CreditNote(decimal amount, string reason, DateOnly issuedOn)
    {
        Id = Guid.CreateVersion7();
        Amount = amount;
        Reason = reason;
        IssuedOn = issuedOn;
    }

    public Guid Id { get; private set; }

    public decimal Amount { get; private set; }

    public string Reason { get; private set; } = null!;

    public DateOnly IssuedOn { get; private set; }
}

/// <summary>A payment (owned by the Payments module) applied to this invoice.</summary>
public sealed class PaymentAllocation
{
    private PaymentAllocation()
    {
    }

    internal PaymentAllocation(Guid paymentId, decimal amount, DateOnly receivedOn)
    {
        PaymentId = paymentId;
        Amount = amount;
        ReceivedOn = receivedOn;
    }

    public Guid PaymentId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly ReceivedOn { get; private set; }
}
