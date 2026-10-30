using Billable.Common;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Infrastructure;
using Microsoft.Extensions.Options;

namespace Billable.Modules.Invoicing.Features.ApplyLateFees;

internal sealed class LateFeeOptions
{
    public const string SectionName = "Invoicing:LateFees";

    /// <summary>Fraction of the open balance, e.g. 0.02 = 2 %.</summary>
    public decimal Rate { get; init; } = 0.02m;

    /// <summary>
    /// Days after the due date before the fee applies. Must exceed the time a recorded payment can take to reach
    /// Invoicing (the outbox delivers within seconds, retries within minutes), so a paid invoice is never charged.
    /// </summary>
    public int GraceDays { get; init; } = 3;

    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);
}

/// <summary>A slice triggered by time instead of HTTP: the job is the "endpoint".</summary>
internal sealed class ApplyLateFeesJob(
    IServiceScopeFactory scopeFactory,
    IOptions<LateFeeOptions> options,
    ILogger<ApplyLateFeesJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval);

        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ApplyLateFeesHandler>().HandleAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Applying late fees failed; retrying on the next tick");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

internal sealed class ApplyLateFeesHandler(
    InvoicingDbContext db,
    TimeProvider timeProvider,
    IOptions<LateFeeOptions> options,
    ILogger<ApplyLateFeesHandler> logger) : IHandler
{
    public async Task HandleAsync(CancellationToken ct)
    {
        var today = timeProvider.Today();
        var dueBefore = today.AddDays(-options.Value.GraceDays);

        var overdue = await db.Invoices
            .Where(i => (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid)
                        && i.DueOn < dueBefore
                        && i.LateFee == 0)
            .ToListAsync(ct);

        foreach (var invoice in overdue)
        {
            invoice.ApplyLateFee(options.Value.Rate, today, options.Value.GraceDays);
        }

        await db.SaveChangesAsync(ct);

        if (overdue.Count > 0)
        {
            logger.LogInformation("Applied late fees to {Count} overdue invoices", overdue.Count);
        }
    }
}
