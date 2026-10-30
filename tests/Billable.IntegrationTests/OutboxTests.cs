namespace Billable.IntegrationTests;

public sealed class OutboxTests(BillableApi api)
{
    [Fact]
    public async Task A_message_that_keeps_failing_is_dead_lettered_and_reported_by_the_health_check()
    {
        var id = Guid.NewGuid();
        try
        {
            // A consumer that doesn't exist (e.g. renamed), on its last attempt (MaxAttempts is 10).
            await api.ExecuteAsync("""
                INSERT INTO payments.outbox_messages (id, event_id, message_type, consumer, content, occurred_at, attempts, next_attempt_at)
                VALUES (@id, gen_random_uuid(), 'Tests.Event', 'Tests.MissingConsumer', '{}', now(), 9, now())
                """, ("id", id));

            var deadline = DateTime.UtcNow.AddSeconds(15);
            string? error = null;
            while (error is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
                error = await api.ScalarAsync<string?>(
                    "SELECT last_error FROM payments.outbox_messages WHERE id = @id AND failed_at IS NOT NULL", ("id", id));
            }

            Assert.NotNull(error);
            Assert.Equal(10, await api.ScalarAsync<int>("SELECT attempts FROM payments.outbox_messages WHERE id = @id", ("id", id)));
            Assert.Equal("Degraded", await api.Http.GetStringAsync("/health", TestContext.Current.CancellationToken));
        }
        finally
        {
            await api.ExecuteAsync("DELETE FROM payments.outbox_messages WHERE id = @id", ("id", id));
        }

        Assert.Equal("Healthy", await api.Http.GetStringAsync("/health", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_message_carries_the_trace_of_the_request_that_wrote_it()
    {
        var billing = await Billing.NewClientAsync(api);
        await billing.LogTimeAsync();
        var draftId = await billing.DraftAsync();

        const string traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/invoices/{draftId}/issue");
        request.Headers.Add("traceparent", $"00-{traceId}-00f067aa0ba902b7-01");
        (await api.Http.SendAsync(request, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        var traceParent = await api.ScalarAsync<string?>("""
            SELECT trace_parent FROM invoicing.outbox_messages
            WHERE message_type LIKE '%.InvoiceIssuedIntegrationEvent' AND content ->> 'InvoiceId' = @invoiceId
            """, ("invoiceId", draftId.ToString()));

        // Same trace, so the consumer's work shows up under the request that caused it.
        Assert.StartsWith($"00-{traceId}-", traceParent);
    }
}
