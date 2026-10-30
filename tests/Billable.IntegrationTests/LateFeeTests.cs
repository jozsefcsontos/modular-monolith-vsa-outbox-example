using Billable.Modules.Invoicing.Features.ApplyLateFees;

namespace Billable.IntegrationTests;

public sealed class LateFeeTests(BillableApi api)
{
    // Defaults: 2 % after a 3-day grace period.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 2)]
    public async Task The_late_fee_waits_for_the_grace_period(int daysOverdue, decimal expectedFee)
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, _) = await billing.IssuedInvoiceAsync();
        await api.ExecuteAsync(
            "UPDATE invoicing.invoices SET due_on = current_date - @days WHERE id = @id",
            ("days", daysOverdue), ("id", invoice.Id));

        await api.RunAsync<ApplyLateFeesHandler>(job => job.HandleAsync(TestContext.Current.CancellationToken));

        Assert.Equal(expectedFee, (await billing.InvoiceAsync(invoice.Id)).LateFee);
    }

    [Fact]
    public async Task A_payment_still_in_the_outbox_when_the_invoice_falls_due_is_not_charged()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, _) = await billing.IssuedInvoiceAsync();
        await billing.PayAsync(invoice.Id, invoice.Total);
        await api.ExecuteAsync(
            "UPDATE invoicing.invoices SET due_on = current_date - 1 WHERE id = @id", ("id", invoice.Id));

        await api.RunAsync<ApplyLateFeesHandler>(job => job.HandleAsync(TestContext.Current.CancellationToken));
        await api.DeliverOutboxAsync();

        var paid = await billing.InvoiceAsync(invoice.Id);
        Assert.Equal("Paid", paid.Status);
        Assert.Equal(0m, paid.LateFee);
    }
}
