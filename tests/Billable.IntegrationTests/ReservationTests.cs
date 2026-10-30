using Ardalis.Result;
using Billable.Modules.TimeTracking.Features.ExpireReservations;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.IntegrationTests;

/// <summary>What happens to reserved time when issuing doesn't complete normally.</summary>
public sealed class ReservationTests(BillableApi api)
{
    [Fact]
    public async Task Time_reserved_for_an_invoice_cannot_be_reserved_for_another()
    {
        var billing = await Billing.NewClientAsync(api);
        var entryId = await billing.LogTimeAsync();

        var first = await ReserveAsync(Guid.NewGuid(), entryId);
        var second = await ReserveAsync(Guid.NewGuid(), entryId);

        Assert.True(first.IsSuccess);
        Assert.Equal(ResultStatus.Conflict, second.Status);
    }

    [Fact]
    public async Task An_expired_reservation_for_an_invoice_that_was_never_issued_is_released()
    {
        var billing = await Billing.NewClientAsync(api);
        var entryId = await billing.LogTimeAsync();
        var draftId = await billing.DraftAsync();

        // Issuing reserved the time, then failed before the invoice was saved: no InvoiceIssued.
        Assert.True((await ReserveAsync(draftId, entryId)).IsSuccess);
        await ExpireReservationAsync(entryId);

        await api.RunAsync<ExpireReservationsHandler>(job => job.HandleAsync(TestContext.Current.CancellationToken));

        var entry = await billing.TimeEntryAsync(entryId);
        Assert.Null(entry.InvoiceId);
        Assert.Null(entry.ReservedUntil);

        // Issuing it now succeeds.
        Assert.Equal("Issued", (await billing.IssueAsync(draftId)).Status);
    }

    [Fact]
    public async Task An_expired_reservation_for_an_issued_invoice_is_confirmed()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, entryId) = await billing.IssuedInvoiceAsync();
        await api.DeliverOutboxAsync();

        // As if InvoiceIssued had not arrived before the reservation expired.
        await ExpireReservationAsync(entryId);

        await api.RunAsync<ExpireReservationsHandler>(job => job.HandleAsync(TestContext.Current.CancellationToken));

        var entry = await billing.TimeEntryAsync(entryId);
        Assert.Equal(invoice.Id, entry.InvoiceId);
        Assert.Null(entry.ReservedUntil);
    }

    private async Task<Result> ReserveAsync(Guid invoiceId, Guid entryId)
    {
        Result result = null!;
        await api.RunAsync<ITimeTrackingModuleApi>(async timeTracking =>
            result = await timeTracking.ReserveEntriesAsync(invoiceId, [entryId], TestContext.Current.CancellationToken));
        return result;
    }

    private Task ExpireReservationAsync(Guid entryId) =>
        api.ExecuteAsync(
            "UPDATE time_tracking.time_entries SET reserved_until = now() - interval '1 minute' WHERE id = @id",
            ("id", entryId));
}
