namespace Billable.Modules.Clients.Domain;

public sealed class Client : Entity
{
    private Client()
    {
    }

    public string Name { get; private set; } = null!;

    public string Email { get; private set; } = null!;

    public decimal HourlyRate { get; private set; }

    /// <summary>ISO 4217 code. Fixed per client, invoices are issued in this currency.</summary>
    public string Currency { get; private set; } = null!;

    public int PaymentTermDays { get; private set; }

    public bool IsOnHold { get; private set; }

    public string? HoldReason { get; private set; }

    public static Result<Client> Create(string name, string email, decimal hourlyRate, string currency, int paymentTermDays)
    {
        var terms = ValidateTerms(hourlyRate, paymentTermDays);
        if (!terms.IsSuccess)
        {
            return terms;
        }

        return new Client
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Email = email,
            HourlyRate = hourlyRate,
            Currency = currency.ToUpperInvariant(),
            PaymentTermDays = paymentTermDays,
        };
    }

    public Result ChangeTerms(decimal hourlyRate, int paymentTermDays)
    {
        var terms = ValidateTerms(hourlyRate, paymentTermDays);
        if (!terms.IsSuccess)
        {
            return terms;
        }

        HourlyRate = hourlyRate;
        PaymentTermDays = paymentTermDays;
        return Result.Success();
    }

    public Result PutOnHold(string reason)
    {
        if (IsOnHold)
        {
            return ClientErrors.AlreadyOnHold(Id);
        }

        IsOnHold = true;
        HoldReason = reason;
        return Result.Success();
    }

    public Result Release()
    {
        if (!IsOnHold)
        {
            return ClientErrors.NotOnHold(Id);
        }

        IsOnHold = false;
        HoldReason = null;
        return Result.Success();
    }

    private static Result ValidateTerms(decimal hourlyRate, int paymentTermDays) =>
        hourlyRate <= 0 ? ClientErrors.InvalidHourlyRate
        : paymentTermDays is < 0 or > 120 ? ClientErrors.InvalidPaymentTerms
        : Result.Success();
}
