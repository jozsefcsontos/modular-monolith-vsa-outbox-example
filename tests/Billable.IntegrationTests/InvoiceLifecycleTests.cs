namespace Billable.IntegrationTests;

/// <summary>The cross-module flows, end to end. Every message in them is delivered twice.</summary>
public sealed class InvoiceLifecycleTests(BillableApi api)
{
    [Fact]
    public async Task Issuing_reserves_the_time_and_InvoiceIssued_confirms_it()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, entryId) = await billing.IssuedInvoiceAsync();

        Assert.Equal("Issued", invoice.Status);
        Assert.Equal(Billing.HourlyRate, invoice.Total);

        await api.DeliverOutboxAsync();

        var entry = await billing.TimeEntryAsync(entryId);
        Assert.Equal(invoice.Id, entry.InvoiceId);
        Assert.Null(entry.ReservedUntil);
    }

    [Fact]
    public async Task A_payment_settles_the_invoice_once()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, _) = await billing.IssuedInvoiceAsync();

        var payment = await billing.PayAsync(invoice.Id, invoice.Total);
        await api.DeliverOutboxAsync();

        var paid = await billing.InvoiceAsync(invoice.Id);
        Assert.Equal("Paid", paid.Status);
        Assert.Equal(invoice.Total, paid.AmountPaid);
        Assert.Equal(0m, paid.OpenBalance);
        Assert.Equal("Recorded", (await billing.PaymentAsync(payment.Id)).Status);
    }

    [Fact]
    public async Task A_payment_Invoicing_refuses_is_reported_back_as_unapplied()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, _) = await billing.IssuedInvoiceAsync();
        await api.DeliverOutboxAsync();

        // Payments checks the open balance when it records a payment, but the balance only changes when Invoicing
        // applies one. Two payments recorded before either is applied both pass the check; together they overpay.
        var part = invoice.Total * 0.6m;
        Payment[] payments;
        await using (await api.HoldOutboxAsync("payments"))
        {
            payments = [await billing.PayAsync(invoice.Id, part), await billing.PayAsync(invoice.Id, part)];
        }

        await api.DeliverOutboxAsync();

        var invoiceAfter = await billing.InvoiceAsync(invoice.Id);
        Assert.Equal("PartiallyPaid", invoiceAfter.Status);
        Assert.Equal(part, invoiceAfter.AmountPaid);

        var statuses = await Task.WhenAll(payments.Select(p => billing.PaymentAsync(p.Id)));
        Assert.Single(statuses, p => p.Status == "Recorded");
        var refused = Assert.Single(statuses, p => p.Status == "Unapplied");
        Assert.Contains("Invoicing.AmountExceedsBalance", refused.UnappliedReason);
    }

    [Fact]
    public async Task Voiding_releases_the_time_and_a_late_InvoiceIssued_does_not_take_it_back()
    {
        var billing = await Billing.NewClientAsync(api);
        var (invoice, entryId) = await billing.IssuedInvoiceAsync();
        await api.DeliverOutboxAsync();

        var voided = await api.PostAsync($"/invoices/{invoice.Id}/void", new { reason = "Wrong period" });
        Assert.True(voided.IsSuccessStatusCode);
        await api.DeliverOutboxAsync();

        Assert.Null((await billing.TimeEntryAsync(entryId)).InvoiceId);

        // The InvoiceIssued event arrives (again) after the void.
        await api.ExecuteAsync("""
            UPDATE invoicing.outbox_messages SET processed_at = NULL, next_attempt_at = now()
            WHERE message_type LIKE '%.InvoiceIssuedIntegrationEvent' AND content ->> 'InvoiceId' = @invoiceId
            """, ("invoiceId", invoice.Id.ToString()));
        await api.WaitForEmptyOutboxAsync();

        Assert.Null((await billing.TimeEntryAsync(entryId)).InvoiceId);

        // So the time can be billed again.
        var reissued = await billing.IssueAsync(await billing.DraftAsync());
        await api.DeliverOutboxAsync();

        Assert.Single(reissued.Lines);
        var entry = await billing.TimeEntryAsync(entryId);
        Assert.Equal(reissued.Id, entry.InvoiceId);
        Assert.Null(entry.ReservedUntil);
    }

    [Fact]
    public async Task A_payment_records_and_applies_with_two_API_instances_sharing_the_outbox()
    {
        // A second host on the same database: two outbox processors claim rows with FOR UPDATE SKIP LOCKED.
        await using var second = api.WithWebHostBuilder(_ => { });
        using var secondHttp = second.CreateClient();

        var billing = await Billing.NewClientAsync(api);
        var (invoice, _) = await billing.IssuedInvoiceAsync();
        await api.DeliverOutboxAsync();

        const int payments = 10;
        var part = invoice.Total / payments;
        await Task.WhenAll(Enumerable.Range(0, payments).Select(_ => billing.PayAsync(invoice.Id, part)));
        await api.DeliverOutboxAsync();

        var paid = await billing.InvoiceAsync(invoice.Id);
        Assert.Equal("Paid", paid.Status);
        Assert.Equal(invoice.Total, paid.AmountPaid);
    }
}
