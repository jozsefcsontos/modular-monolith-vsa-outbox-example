namespace Billable.Modules.Clients.Domain;

/// <summary>All expected failures of the module, in one place. Endpoints map them to HTTP via ToMinimalApiResult().</summary>
internal static class ClientErrors
{
    public static Result NotFound(Guid clientId) =>
        Result.NotFound($"Clients.NotFound: client '{clientId}' was not found.");

    public static Result EmailTaken(string email) =>
        Result.Conflict($"Clients.EmailTaken: a client with email '{email}' already exists.");

    public static Result AlreadyOnHold(Guid clientId) =>
        Result.Conflict($"Clients.AlreadyOnHold: client '{clientId}' is already on hold.");

    public static Result NotOnHold(Guid clientId) =>
        Result.Conflict($"Clients.NotOnHold: client '{clientId}' is not on hold.");

    public static Result InvalidHourlyRate =>
        Result.Invalid(new ValidationError(nameof(Client.HourlyRate), "Hourly rate must be positive.", "Clients.InvalidHourlyRate", ValidationSeverity.Error));

    public static Result InvalidPaymentTerms =>
        Result.Invalid(new ValidationError(nameof(Client.PaymentTermDays), "Payment terms must be between 0 and 120 days.", "Clients.InvalidPaymentTerms", ValidationSeverity.Error));
}
