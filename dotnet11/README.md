# Billable (.NET 11)

The .NET 11 / C# 15 variant of the example: expected failures are **C# 15 unions** of error records
instead of a Result library. Domain, architecture, conventions and design decisions are shared with
[`../dotnet10`](../dotnet10) and described in the [main README](../README.md).

## Run

Requires the .NET 11 SDK and Docker.

```bash
dotnet run --project src/Billable.AppHost
```

The Aspire dashboard opens. PostgreSQL and pgAdmin start in containers, the API waits for the
database and applies migrations (Development only). API reference: `https://localhost:7180/scalar`.
Creating migrations: see [Migrations](../README.md#migrations).

## Results as unions

Every expected failure is its own record in `Domain/XErrors.cs`; operations return **unions** of them.
Endpoints map each case to HTTP with an exhaustive `switch`.

| Where | Shape | Example |
|---|---|---|
| Aggregate **factory** | union of the entity and its failures | `union LogTimeOutcome(TimeEntry, ProjectArchived, InvalidHours)` |
| Aggregate **state change** | `null` on success, otherwise a rejection (record or union) | `IssueRejection? Issue(...)`, `ProjectArchived? Archive()` |
| **Handler** (the use case) | union of the response and *every* failure, named `XResult` | `union IssueInvoiceResult(InvoiceResponse, InvoiceNotFound, ClientNotFound, InvoiceNotDraft, ClientOnHold, NothingToBill, TimeCannotBeBilled)` |
| **Module API command** | like a handler, but the union and its failure records are public, in the `PublicApi` project | `union LockEntriesResult(Success, TimeCannotBeBilled)` |

```csharp
// Handler: pass the domain's narrower union on, case by case
if (invoice.Void(reason) is { } rejected)
{
    return rejected switch
    {
        InvoiceAlreadyVoid alreadyVoid => alreadyVoid,
        InvoiceHasSettlements settled => settled,
    };
}

// Endpoint: one arm per case, no default; HTTP status is decided here, not in the domain
return result switch
{
    InvoiceResponse invoice => TypedResults.Ok(invoice),
    InvoiceNotFound error => ApiProblems.NotFound(error),
    InvoiceAlreadyVoid error => ApiProblems.Conflict(error),
    InvoiceHasSettlements error => ApiProblems.Conflict(error),
};
```

- Errors derive from `Error(Code, Message)` only so `ApiProblems` can build a ProblemDetails
  (`detail` = message, `code` extension). Don't switch on `Error` as a catch-all; list the cases.
- Commands with nothing to return use the `Success` case (→ `204 No Content`).
- `Directory.Build.props` turns **CS8509** (non-exhaustive switch) and **nullable** warnings into errors.
  Add a case to a union and every switch that doesn't handle it stops compiling.
- An "impossible" domain failure is not added to the handler's union. It is thrown as a bug
  (see `CreateDraftInvoiceHandler`). The union makes you decide which failures are expected.
- The aggregate's `IssueRejection(InvoiceNotDraft, ClientOnHold, NothingToBill)` is a subset of
  `IssueInvoiceResult`; the handler adds the failures that come from other modules.

### Pitfalls (found while building this)

- **Unions don't convert into each other.** `IssueRejection` is not assignable to `IssueInvoiceResult`
  even though every case fits. Hence the explicit pass-on switches above.
- **Only switch *expressions* are checked for exhaustiveness.** A `switch` statement over a union is not, and
  the compiler then also complains that not all code paths return. Use expressions, with `await` inside an
  arm when needed (`Payment payment => await SaveAsync(payment, ct)`).
- **`null` can end up *inside* a union.** For `IssueRejection? X()`, `return null;` is "no rejection", but
  `return a ? new InvoiceNotDraft(Id) : b ? new NothingToBill(Id) : null;` is not. The inner conditional is
  typed `NothingToBill`, so its null becomes a union holding null, *with no warning*. `is { } rejected` then
  matches and the switch throws at runtime. Write such checks as `if`/`return` (see `Invoice.CanBeIssued`).
  Returning a nullable record (`InvalidHours?`) as a nullable union does give a nullable warning,
  which the build treats as an error.

## Packages on .NET 11

The app targets `net11.0` and uses ASP.NET Core / Microsoft.Extensions 11. **EF Core stays on 10.x**
(it runs on .NET 11): the Npgsql provider and EFCore.NamingConventions had no stable 11.x release yet.
Move to EF Core 11 together with those packages. The schema and migrations are identical to `dotnet10`.

**Visual Studio:** use a version that supports SDK 11.0.100 (verified with 18.11.4). Older versions such as 18.8.2
fail with "Unable to create the Hot Reload browser tools key pair", because their MSBuild cannot load the
`Microsoft.Bcl.AsyncInterfaces` 10.0.0.10 that the SDK's Static Web Assets tasks need.
