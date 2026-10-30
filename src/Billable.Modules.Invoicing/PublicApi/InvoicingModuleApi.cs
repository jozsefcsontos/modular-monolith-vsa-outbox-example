using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Infrastructure;

namespace Billable.Modules.Invoicing.PublicApi;

internal sealed class InvoicingModuleApi(InvoicingDbContext db) : IInvoicingModuleApi
{
    public Task<InvoicePaymentInfo?> GetPaymentInfoAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        db.Invoices
            .AsNoTracking()
            .Where(i => i.Id == invoiceId)
            .Select(i => new InvoicePaymentInfo(
                i.Id,
                i.ClientId,
                i.Currency,
                i.Total + i.LateFee - i.AmountPaid - i.AmountCredited,
                i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<InvoiceBillingState> GetBillingStateAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        var status = await db.Invoices
            .AsNoTracking()
            .Where(i => i.Id == invoiceId)
            .Select(i => (InvoiceStatus?)i.Status)
            .SingleOrDefaultAsync(cancellationToken);

        return status switch
        {
            null => InvoiceBillingState.NotFound,
            InvoiceStatus.Draft => InvoiceBillingState.Draft,
            InvoiceStatus.Void => InvoiceBillingState.Void,
            InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid or InvoiceStatus.Paid => InvoiceBillingState.Issued,
            _ => throw new InvalidOperationException($"Unknown invoice status {status}."),
        };
    }
}
