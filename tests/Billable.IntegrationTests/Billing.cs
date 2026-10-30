namespace Billable.IntegrationTests;

// The parts of the API responses the tests read. Unknown fields are ignored.
public sealed record Created(Guid Id);

public sealed record Invoice(
    Guid Id, string Status, DateOnly? DueOn, decimal Total, decimal LateFee, decimal AmountPaid, decimal OpenBalance,
    IReadOnlyList<InvoiceLine> Lines);

public sealed record InvoiceLine(string Description, decimal Quantity);

public sealed record Payment(Guid Id, Guid InvoiceId, decimal Amount, string Status, string? UnappliedReason);

public sealed record TimeEntry(Guid Id, Guid? InvoiceId, DateTimeOffset? ReservedUntil);

/// <summary>A client of its own for each test, and the steps every billing scenario starts with.</summary>
public sealed class Billing(BillableApi api, Guid clientId, Guid projectId)
{
    /// <summary>Yesterday, so a draft for "this week" includes it whatever the server's time zone.</summary>
    public static readonly DateOnly WorkDay = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

    public const decimal HourlyRate = 100m;

    public Guid ClientId => clientId;

    public static async Task<Billing> NewClientAsync(BillableApi api)
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var client = await api.PostAsync<Created>("/clients", new
        {
            name = $"Client {run}", email = $"client-{run}@example.com", hourlyRate = HourlyRate, currency = "EUR", paymentTermDays = 30,
        });
        var project = await api.PostAsync<Created>("/projects", new { clientId = client.Id, name = "Project" });
        return new Billing(api, client.Id, project.Id);
    }

    public async Task<Guid> LogTimeAsync(decimal hours = 1m) =>
        (await api.PostAsync<Created>("/time-entries", new { projectId, date = WorkDay, hours, description = "Work" })).Id;

    public async Task<Guid> DraftAsync() =>
        (await api.PostAsync<Created>("/invoices", new { clientId, periodFrom = WorkDay.AddDays(-6), periodTo = WorkDay })).Id;

    public Task<Invoice> IssueAsync(Guid invoiceId) => api.PostAsync<Invoice>($"/invoices/{invoiceId}/issue");

    /// <summary>Logs an hour, drafts an invoice for it and issues it.</summary>
    public async Task<(Invoice Invoice, Guid EntryId)> IssuedInvoiceAsync()
    {
        var entryId = await LogTimeAsync();
        return (await IssueAsync(await DraftAsync()), entryId);
    }

    public Task<Invoice> InvoiceAsync(Guid invoiceId) => api.GetAsync<Invoice>($"/invoices/{invoiceId}");

    public async Task<TimeEntry> TimeEntryAsync(Guid entryId) =>
        (await api.GetAsync<List<TimeEntry>>($"/time-entries?projectId={projectId}")).Single(e => e.Id == entryId);

    public Task<Payment> PayAsync(Guid invoiceId, decimal amount) =>
        api.PostAsync<Payment>("/payments", new
        {
            invoiceId, amount, currency = "EUR", receivedOn = WorkDay.AddDays(1), reference = $"REF-{Guid.NewGuid():N}",
        });

    public async Task<Payment> PaymentAsync(Guid paymentId) =>
        (await api.GetAsync<List<Payment>>($"/payments?clientId={clientId}")).Single(p => p.Id == paymentId);
}
