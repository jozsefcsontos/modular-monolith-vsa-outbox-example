using System.Linq.Expressions;
using Billable.Modules.Payments.Domain;

namespace Billable.Modules.Payments.Features.Shared;

internal static class PaymentRoutes
{
    public const string Tag = "Payments";
    public const string Base = "/payments";
}

internal sealed record PaymentResponse(
    Guid Id, Guid InvoiceId, Guid ClientId, decimal Amount, string Currency, DateOnly ReceivedOn, string Reference,
    string Status, string? UnappliedReason);

internal static class PaymentMappings
{
    /// <summary>
    /// The only place the Payment field list is written. Read slices use it in SQL
    /// (<c>.Select(PaymentMappings.Projection)</c>); <c>ToResponse()</c> runs the same expression in memory.
    /// </summary>
    public static readonly Expression<Func<Payment, PaymentResponse>> Projection =
        p => new PaymentResponse(p.Id, p.InvoiceId, p.ClientId, p.Amount, p.Currency, p.ReceivedOn, p.Reference, p.Status.ToString(), p.UnappliedReason);

    private static readonly Func<Payment, PaymentResponse> Map = Projection.Compile();

    public static PaymentResponse ToResponse(this Payment p) => Map(p);
}
