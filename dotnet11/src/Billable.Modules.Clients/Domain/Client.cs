namespace Billable.Modules.Clients.Domain;

/// <summary>A factory either builds the client or says why it can't.</summary>
public union CreateClientOutcome(Client, InvalidClientTerms);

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

    public static CreateClientOutcome Create(string name, string email, decimal hourlyRate, string currency, int paymentTermDays)
    {
        if (CheckTerms(hourlyRate, paymentTermDays) is { } invalid)
        {
            return invalid;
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

    // State changes return null when they succeed, or the reason they were rejected.

    public InvalidClientTerms? ChangeTerms(decimal hourlyRate, int paymentTermDays)
    {
        if (CheckTerms(hourlyRate, paymentTermDays) is { } invalid)
        {
            return invalid;
        }

        HourlyRate = hourlyRate;
        PaymentTermDays = paymentTermDays;
        return null;
    }

    public ClientAlreadyOnHold? PutOnHold(string reason)
    {
        if (IsOnHold)
        {
            return new ClientAlreadyOnHold(Id);
        }

        IsOnHold = true;
        HoldReason = reason;
        return null;
    }

    public ClientNotOnHold? Release()
    {
        if (!IsOnHold)
        {
            return new ClientNotOnHold(Id);
        }

        IsOnHold = false;
        HoldReason = null;
        return null;
    }

    private static InvalidClientTerms? CheckTerms(decimal hourlyRate, int paymentTermDays) =>
        hourlyRate <= 0 ? new InvalidClientTerms("Hourly rate must be positive.")
        : paymentTermDays is < 0 or > 120 ? new InvalidClientTerms("Payment terms must be between 0 and 120 days.")
        : null;
}
