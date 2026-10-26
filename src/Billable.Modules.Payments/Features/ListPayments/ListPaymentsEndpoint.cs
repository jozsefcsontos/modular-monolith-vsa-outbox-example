using Billable.Modules.Payments.Features.Shared;
using Billable.Modules.Payments.Infrastructure;

namespace Billable.Modules.Payments.Features.ListPayments;

internal sealed class ListPaymentsEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(PaymentRoutes.Base, async (Guid? invoiceId, Guid? clientId, PaymentsDbContext db, CancellationToken ct) =>
            {
                var payments = db.Payments.AsNoTracking();

                if (invoiceId is not null)
                {
                    payments = payments.Where(p => p.InvoiceId == invoiceId);
                }

                if (clientId is not null)
                {
                    payments = payments.Where(p => p.ClientId == clientId);
                }

                return Results.Ok(await payments
                    .OrderByDescending(p => p.ReceivedOn)
                    .Select(PaymentMappings.Projection)
                    .ToListAsync(ct));
            })
            .WithName("ListPayments")
            .WithTags(PaymentRoutes.Tag)
            .Produces<List<PaymentResponse>>();
}
