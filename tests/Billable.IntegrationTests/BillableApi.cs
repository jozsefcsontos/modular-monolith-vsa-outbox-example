using System.Net.Http.Json;
using Billable.IntegrationTests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

// One PostgreSQL container and one API for the whole run; tests isolate themselves by creating their own client.
[assembly: AssemblyFixture(typeof(BillableApi))]
// Every test drains (and redelivers) the shared outbox, so tests run one at a time.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Billable.IntegrationTests;

/// <summary>The real API on a real PostgreSQL (Testcontainers; Docker must be running).</summary>
public sealed class BillableApi : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string[] Schemas = ["clients", "time_tracking", "invoicing", "payments"];

    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(15);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private readonly HashSet<Guid> _redelivered = [];

    public NpgsqlDataSource Db { get; private set; } = null!;

    public HttpClient Http { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        Db = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        Http = CreateClient(); // starts the API, which applies the migrations (Development)
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Db.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:billable", _postgres.GetConnectionString());

        // Pick up redelivered rows quickly (a commit wakes the processor anyway).
        builder.UseSetting("Outbox:PollingInterval", "00:00:00.100");
        builder.UseSetting("Outbox:MaxRetryDelay", "00:00:01");

        // The jobs run when a test asks for them (RunAsync), not on their timers.
        builder.UseSetting("TimeTracking:Reservations:CheckInterval", "01:00:00");
        builder.UseSetting("Invoicing:LateFees:Interval", "01:00:00");
    }

    /// <summary>
    /// Waits until every module's outbox is delivered, then delivers every message a second time and waits again.
    /// After this, the state must be what one delivery gives: consumers are idempotent. Fails on a dead-lettered message.
    /// </summary>
    public async Task DeliverOutboxAsync()
    {
        await WaitForEmptyOutboxAsync();

        var reset = 0;
        foreach (var schema in Schemas)
        {
            await using var cmd = Db.CreateCommand($"""
                UPDATE {schema}.outbox_messages
                SET processed_at = NULL, attempts = 0, next_attempt_at = now(), last_error = NULL
                WHERE processed_at IS NOT NULL AND NOT (id = ANY(@done))
                RETURNING id
                """);
            cmd.Parameters.AddWithValue("done", _redelivered.ToArray());
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                _redelivered.Add(reader.GetGuid(0));
                reset++;
            }
        }

        if (reset > 0)
        {
            await WaitForEmptyOutboxAsync();
        }
    }

    public async Task WaitForEmptyOutboxAsync()
    {
        var until = DateTime.UtcNow + DeliveryTimeout;
        while (true)
        {
            var deadLettered = await ScalarAsync<string?>(OverSchemas(
                "SELECT message_type || ' -> ' || consumer || ': ' || last_error FROM {0}.outbox_messages WHERE failed_at IS NOT NULL"));
            Assert.Null(deadLettered);

            var pending = await ScalarAsync<long>("SELECT count(*) FROM (" + OverSchemas(
                "SELECT 1 FROM {0}.outbox_messages WHERE processed_at IS NULL AND failed_at IS NULL") + ") pending");
            if (pending == 0)
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, $"{pending} outbox message(s) still pending after {DeliveryTimeout}.");
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// Holds back the messages a module writes until the result is disposed: the outbox "is behind", deterministically.
    /// A temporary trigger makes new rows due at infinity; disposing makes them due now.
    /// </summary>
    public async Task<IAsyncDisposable> HoldOutboxAsync(string schema)
    {
        await ExecuteAsync($"""
            CREATE FUNCTION {schema}.hold_outbox() RETURNS trigger LANGUAGE plpgsql AS
                'BEGIN NEW.next_attempt_at := ''infinity''; RETURN NEW; END';
            CREATE TRIGGER hold_outbox BEFORE INSERT ON {schema}.outbox_messages
                FOR EACH ROW EXECUTE FUNCTION {schema}.hold_outbox();
            """);
        return new OutboxHold(this, schema);
    }

    private sealed class OutboxHold(BillableApi api, string schema) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() =>
            await api.ExecuteAsync($"""
                DROP TRIGGER hold_outbox ON {schema}.outbox_messages;
                DROP FUNCTION {schema}.hold_outbox();
                UPDATE {schema}.outbox_messages SET next_attempt_at = now() WHERE next_attempt_at = 'infinity';
                """);
    }

    /// <summary>Runs a service, such as a job's handler, in its own scope.</summary>
    public async Task RunAsync<TService>(Func<TService, Task> action) where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = Db.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        var result = await cmd.ExecuteScalarAsync();
        return result is null or DBNull ? default! : (T)result;
    }

    public Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters) =>
        ScalarAsync<object?>(sql, parameters);

    public async Task<T> GetAsync<T>(string url) =>
        (await Http.GetFromJsonAsync<T>(url, TestContext.Current.CancellationToken))!;

    public async Task<T> PostAsync<T>(string url, object? body = null)
    {
        var response = await PostAsync(url, body);
        await EnsureSuccessAsync(response);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) =>
        Http.PostAsJsonAsync(url, body ?? new { }, TestContext.Current.CancellationToken);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            Assert.Fail($"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    private static string OverSchemas(string query) =>
        string.Join(" UNION ALL ", Schemas.Select(s => string.Format(query, s)));
}
