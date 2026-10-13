namespace Billable.Modules.Invoicing.Domain;

public enum InvoiceStatus
{
    Draft,
    Issued,
    PartiallyPaid,
    Paid,
    Void,
}

// Each state change lists exactly the reasons it can be rejected. The same failure type
// (InvoiceNotDraft) appears in several unions; a class hierarchy could not express that.

public union AddTimeLineRejection(InvoiceNotDraft, TimeEntryAlreadyOnInvoice, InvalidInvoiceLine);

public union AddLineRejection(InvoiceNotDraft, InvalidInvoiceLine);

public union RemoveLineRejection(InvoiceNotDraft, InvoiceLineNotFound);

public union IssueRejection(InvoiceNotDraft, ClientOnHold, NothingToBill);

public union VoidRejection(InvoiceAlreadyVoid, InvoiceHasSettlements);

public union SettlementRejection(InvoiceNotOpen, AmountExceedsBalance);

public union LateFeeRejection(InvoiceNotOverdue, LateFeeAlreadyApplied);

/// <summary>
/// The rich aggregate of the example. All invoice rules live here; handlers only load, call and save.
/// <para>Lifecycle: Draft → Issued → PartiallyPaid → Paid, or Draft/Issued → Void.</para>
/// <para>An issued invoice is immutable: corrections are made with credit notes.</para>
/// </summary>
public sealed class Invoice : Entity
{
    private readonly List<InvoiceLine> _lines = [];
    private readonly List<CreditNote> _creditNotes = [];
    private readonly List<PaymentAllocation> _payments = [];

    private Invoice()
    {
    }

    public Guid ClientId { get; private set; }

    public string Currency { get; private set; } = null!;

    public InvoiceStatus Status { get; private set; }

    /// <summary>Assigned when issued.</summary>
    public string? Number { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateOnly? IssuedOn { get; private set; }

    public DateOnly? DueOn { get; private set; }

    public string? VoidReason { get; private set; }

    // Totals are stored (not only computed) so read slices can filter and project them in SQL.
    public decimal Total { get; private set; }

    public decimal LateFee { get; private set; }

    public decimal AmountPaid { get; private set; }

    public decimal AmountCredited { get; private set; }

    public decimal OpenBalance => Total + LateFee - AmountPaid - AmountCredited;

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public IReadOnlyList<CreditNote> CreditNotes => _creditNotes;

    public IReadOnlyList<PaymentAllocation> Payments => _payments;

    public bool IsOpen => Status is InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid;

    public bool IsOverdue(DateOnly today) => IsOpen && DueOn < today;

    public static Invoice CreateDraft(Guid clientId, string currency, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            ClientId = clientId,
            Currency = currency,
            Status = InvoiceStatus.Draft,
            CreatedAt = now,
        };

    // ---- Draft editing ------------------------------------------------------------------
    // ---- Draft editing ------------------------------------------------------------------
    // State changes return null when they succeed, or the reason they were rejected.

    public AddTimeLineRejection? AddTimeLine(Guid timeEntryId, string description, decimal hours, decimal hourlyRate)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return new InvoiceNotDraft(Id);
        }

        if (_lines.Any(l => l.TimeEntryId == timeEntryId))
        {
            return new TimeEntryAlreadyOnInvoice(timeEntryId);
        }

        // Not "return AddLine(...)": a null InvalidInvoiceLine would become a union holding null.
        if (AddLine(InvoiceLine.ForTime(timeEntryId, description, hours, hourlyRate)) is { } invalid)
        {
            return invalid;
        }

        return null;
    }

    public AddLineRejection? AddManualLine(string description, decimal quantity, decimal unitPrice)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return new InvoiceNotDraft(Id);
        }

        if (AddLine(InvoiceLine.Manual(description, quantity, unitPrice)) is { } invalid)
        {
            return invalid;
        }

        return null;
    }

    public RemoveLineRejection? RemoveLine(Guid lineId)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return new InvoiceNotDraft(Id);
        }

        var line = _lines.SingleOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return new InvoiceLineNotFound(lineId);
        }

        _lines.Remove(line);
        Total = _lines.Sum(l => l.Amount);
        return null;
    }

    // ---- Issuing ------------------------------------------------------------------------

    /// <summary>Checks the issuing rules without changing state (lets the handler avoid wasting an invoice number).</summary>
    /// <remarks>
    /// Deliberately not a <c>a ? x : b ? y : null</c> chain: the last <c>b ? y : null</c> is typed as
    /// <c>y</c>'s record, so its null becomes a union holding null (not "no rejection"), silently.
    /// </remarks>
    public IssueRejection? CanBeIssued(bool clientOnHold)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return new InvoiceNotDraft(Id);
        }

        if (clientOnHold)
        {
            return new ClientOnHold(ClientId);
        }

        if (_lines.Count == 0 || Total <= 0)
        {
            return new NothingToBill(Id);
        }

        return null;
    }

    public IssueRejection? Issue(string number, DateOnly today, int paymentTermDays, bool clientOnHold)
    {
        if (CanBeIssued(clientOnHold) is { } rejected)
        {
            return rejected;
        }

        Number = number;
        IssuedOn = today;
        DueOn = today.AddDays(paymentTermDays);
        Status = InvoiceStatus.Issued;

        Raise(new InvoiceIssuedDomainEvent(Id, ClientId, number, BilledTimeEntryIds()));
        return null;
    }

    public VoidRejection? Void(string reason)
    {
        switch (Status)
        {
            case InvoiceStatus.Draft:
                Status = InvoiceStatus.Void;
                VoidReason = reason;
                return null;

            case InvoiceStatus.Issued when AmountPaid == 0 && AmountCredited == 0:
                Status = InvoiceStatus.Void;
                VoidReason = reason;
                Raise(new InvoiceVoidedDomainEvent(Id, BilledTimeEntryIds()));
                return null;

            case InvoiceStatus.Void:
                return new InvoiceAlreadyVoid(Id);

            default:
                return new InvoiceHasSettlements(Id);
        }
    }

    // ---- Settlement ---------------------------------------------------------------------

    /// <summary>Idempotent per payment: the same payment applied twice is a no-op.</summary>
    public SettlementRejection? ApplyPayment(Guid paymentId, decimal amount, DateOnly receivedOn)
    {
        if (_payments.Any(p => p.PaymentId == paymentId))
        {
            return null;
        }

        if (CheckSettlement(amount) is { } rejected)
        {
            return rejected;
        }

        _payments.Add(new PaymentAllocation(paymentId, amount, receivedOn));
        AmountPaid += amount;
        UpdateSettlementStatus();
        return null;
    }

    public SettlementRejection? IssueCreditNote(decimal amount, string reason, DateOnly today)
    {
        if (CheckSettlement(amount) is { } rejected)
        {
            return rejected;
        }

        _creditNotes.Add(new CreditNote(amount, reason, today));
        AmountCredited += amount;
        UpdateSettlementStatus();
        return null;
    }

    /// <summary>A one-off fee on overdue invoices, as a percentage of the open balance.</summary>
    public LateFeeRejection? ApplyLateFee(decimal rate, DateOnly today)
    {
        if (!IsOverdue(today))
        {
            return new InvoiceNotOverdue(Id);
        }

        if (LateFee > 0)
        {
            return new LateFeeAlreadyApplied(Id);
        }

        LateFee = Math.Round(OpenBalance * rate, 2, MidpointRounding.AwayFromZero);
        return null;
    }

    private SettlementRejection? CheckSettlement(decimal amount)
    {
        if (!IsOpen)
        {
            return new InvoiceNotOpen(Id);
        }

        if (amount <= 0 || amount > OpenBalance)
        {
            return new AmountExceedsBalance(amount, OpenBalance);
        }

        return null;
    }

    private InvalidInvoiceLine? AddLine(InvoiceLine line)
    {
        if (line.Quantity <= 0 || line.UnitPrice < 0)
        {
            return new InvalidInvoiceLine();
        }

        _lines.Add(line);
        Total = _lines.Sum(l => l.Amount);
        return null;
    }

    private void UpdateSettlementStatus()
    {
        if (OpenBalance == 0)
        {
            Status = InvoiceStatus.Paid;
            Raise(new InvoicePaidDomainEvent(Id, ClientId, Number!));
        }
        else
        {
            Status = InvoiceStatus.PartiallyPaid;
        }
    }

    private List<Guid> BilledTimeEntryIds() =>
        _lines.Where(l => l.TimeEntryId is not null).Select(l => l.TimeEntryId!.Value).ToList();
}
