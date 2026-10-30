using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.TimeTracking.Features.ReserveEntries;
using Billable.Modules.TimeTracking.Infrastructure;
using Microsoft.Extensions.Options;

namespace Billable.Modules.TimeTracking.Features.ExpireReservations;

/// <summary>A slice triggered by time: settles reservations whose invoice never confirmed them.</summary>
internal sealed class ExpireReservationsJob(
    IServiceScopeFactory scopeFactory,
    IOptions<ReservationOptions> options,
    ILogger<ExpireReservationsJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CheckInterval);

        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ExpireReservationsHandler>().HandleAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Expiring time reservations failed; retrying on the next tick");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>
/// The backstop behind the <c>InvoiceIssued</c> event. Normally the event confirms a reservation within milliseconds.
/// If it hasn't when the reservation expires, this asks Invoicing before deciding: an issued invoice is confirmed
/// (its event is only late), anything else (a draft whose issue failed, a void invoice) is released.
/// </summary>
internal sealed class ExpireReservationsHandler(
    TimeTrackingDbContext db,
    IInvoicingModuleApi invoicing,
    TimeProvider timeProvider,
    ILogger<ExpireReservationsHandler> logger) : IHandler
{
    public async Task HandleAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();

        var expired = await db.TimeEntries
            .Where(e => e.ReservedUntil != null && e.ReservedUntil < now)
            .ToListAsync(ct);

        foreach (var invoice in expired.GroupBy(e => e.InvoiceId!.Value))
        {
            var state = await invoicing.GetBillingStateAsync(invoice.Key, ct);

            foreach (var entry in invoice)
            {
                if (state == InvoiceBillingState.Issued)
                {
                    entry.ConfirmBilled(invoice.Key);
                }
                else
                {
                    entry.ReleaseFrom(invoice.Key);
                }
            }

            logger.LogInformation("Reservation of {Count} time entries for invoice {InvoiceId} expired; invoice is {State}, so they are {Outcome}",
                invoice.Count(), invoice.Key, state, state == InvoiceBillingState.Issued ? "confirmed" : "released");
        }

        // Concurrency token on TimeEntry: if the InvoiceIssued handler changed an entry meanwhile, this throws and
        // the next tick decides again.
        await db.SaveChangesAsync(ct);
    }
}
