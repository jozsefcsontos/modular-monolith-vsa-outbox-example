namespace Billable.Modules.Clients.Domain;

// Every expected failure of the module, in one place. Each is its own type, so an operation can
// say exactly which ones it returns (see the unions next to the aggregate and in each slice).

public sealed record ClientNotFound(Guid ClientId)
    : Error("Clients.NotFound", $"Client '{ClientId}' was not found.");

public sealed record ClientEmailTaken(string Email)
    : Error("Clients.EmailTaken", $"A client with email '{Email}' already exists.");

public sealed record ClientAlreadyOnHold(Guid ClientId)
    : Error("Clients.AlreadyOnHold", $"Client '{ClientId}' is already on hold.");

public sealed record ClientNotOnHold(Guid ClientId)
    : Error("Clients.NotOnHold", $"Client '{ClientId}' is not on hold.");

public sealed record InvalidClientTerms(string Reason)
    : Error("Clients.InvalidTerms", Reason);
