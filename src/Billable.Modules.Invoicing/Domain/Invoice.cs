namespace Billable.Modules.Invoicing.Domain;

public enum InvoiceStatus
{
    Draft,
    Issued,
    PartiallyPaid,
    Paid,
    Void,
}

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

    public Result AddTimeLine(Guid timeEntryId, string description, decimal hours, decimal hourlyRate)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft(Id);
        }

        if (_lines.Any(l => l.TimeEntryId == timeEntryId))
        {
            return InvoiceErrors.TimeEntryAlreadyOnInvoice(timeEntryId);
        }

        return AddLine(InvoiceLine.ForTime(timeEntryId, description, hours, hourlyRate));
    }

    public Result AddManualLine(string description, decimal quantity, decimal unitPrice)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft(Id);
        }

        return AddLine(InvoiceLine.Manual(description, quantity, unitPrice));
    }

    public Result RemoveLine(Guid lineId)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft(Id);
        }

        var line = _lines.SingleOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return InvoiceErrors.LineNotFound(lineId);
        }

        _lines.Remove(line);
        Total = _lines.Sum(l => l.Amount);
        return Result.Success();
    }

    // ---- Issuing ------------------------------------------------------------------------

    /// <summary>Checks the issuing rules without changing state (lets the handler avoid wasting an invoice number).</summary>
    public Result CanBeIssued(bool clientOnHold) =>
        Status != InvoiceStatus.Draft ? InvoiceErrors.NotDraft(Id)
        : clientOnHold ? InvoiceErrors.ClientOnHold(ClientId)
        : _lines.Count == 0 || Total <= 0 ? InvoiceErrors.NothingToBill(Id)
        : Result.Success();

    public Result Issue(string number, DateOnly today, int paymentTermDays, bool clientOnHold)
    {
        var check = CanBeIssued(clientOnHold);
        if (!check.IsSuccess)
        {
            return check;
        }

        Number = number;
        IssuedOn = today;
        DueOn = today.AddDays(paymentTermDays);
        Status = InvoiceStatus.Issued;

        Raise(new InvoiceIssuedDomainEvent(Id, ClientId, number, BilledTimeEntryIds()));
        return Result.Success();
    }

    public Result Void(string reason)
    {
        switch (Status)
        {
            case InvoiceStatus.Draft:
                Status = InvoiceStatus.Void;
                VoidReason = reason;
                return Result.Success();

            case InvoiceStatus.Issued when AmountPaid == 0 && AmountCredited == 0:
                Status = InvoiceStatus.Void;
                VoidReason = reason;
                Raise(new InvoiceVoidedDomainEvent(Id, BilledTimeEntryIds()));
                return Result.Success();

            case InvoiceStatus.Void:
                return InvoiceErrors.AlreadyVoid(Id);

            default:
                return InvoiceErrors.CannotVoidWithSettlements(Id);
        }
    }

    // ---- Settlement ---------------------------------------------------------------------

    /// <summary>Idempotent per payment: the same payment applied twice is a no-op.</summary>
    public Result ApplyPayment(Guid paymentId, decimal amount, DateOnly receivedOn)
    {
        if (_payments.Any(p => p.PaymentId == paymentId))
        {
            return Result.Success();
        }

        if (!IsOpen)
        {
            return InvoiceErrors.NotOpen(Id);
        }

        if (amount <= 0 || amount > OpenBalance)
        {
            return InvoiceErrors.AmountExceedsBalance(amount, OpenBalance);
        }

        _payments.Add(new PaymentAllocation(paymentId, amount, receivedOn));
        AmountPaid += amount;
        UpdateSettlementStatus();
        return Result.Success();
    }

    /// <summary>
    /// Records that a payment received for this invoice could not be applied (see <see cref="ApplyPayment"/>), so the
    /// module that recorded it can follow up. The invoice itself does not change.
    /// </summary>
    public void RefusePayment(Guid paymentId, string reason)
    {
        if (_payments.Any(p => p.PaymentId == paymentId))
        {
            throw new InvalidOperationException($"Payment '{paymentId}' is already applied to invoice '{Id}'; it can't be refused.");
        }

        Raise(new PaymentRefusedDomainEvent(Id, paymentId, reason));
    }

    public Result IssueCreditNote(decimal amount, string reason, DateOnly today)
    {
        if (!IsOpen)
        {
            return InvoiceErrors.NotOpen(Id);
        }

        if (amount <= 0 || amount > OpenBalance)
        {
            return InvoiceErrors.AmountExceedsBalance(amount, OpenBalance);
        }

        _creditNotes.Add(new CreditNote(amount, reason, today));
        AmountCredited += amount;
        UpdateSettlementStatus();
        return Result.Success();
    }

    /// <summary>
    /// A one-off fee on invoices overdue by more than <paramref name="graceDays"/>, as a percentage of the open balance.
    /// </summary>
    /// <remarks>
    /// The grace period also covers payments that are recorded but not applied yet: Payments reports them to Invoicing
    /// through an event, a moment after the payment is recorded.
    /// </remarks>
    public Result ApplyLateFee(decimal rate, DateOnly today, int graceDays)
    {
        if (!IsOverdue(today.AddDays(-graceDays)))
        {
            return InvoiceErrors.NotOverdue(Id);
        }

        if (LateFee > 0)
        {
            return InvoiceErrors.LateFeeAlreadyApplied(Id);
        }

        LateFee = Math.Round(OpenBalance * rate, 2, MidpointRounding.AwayFromZero);
        return Result.Success();
    }

    private Result AddLine(InvoiceLine line)
    {
        if (line.Quantity <= 0 || line.UnitPrice < 0)
        {
            return InvoiceErrors.InvalidLine;
        }

        _lines.Add(line);
        Total = _lines.Sum(l => l.Amount);
        return Result.Success();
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
