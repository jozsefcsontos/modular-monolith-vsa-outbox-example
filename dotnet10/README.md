# Billable (.NET 10)

The .NET 10 (LTS) variant of the example: expected failures are **`Ardalis.Result`**s. Domain,
architecture, conventions and design decisions are shared with [`../dotnet11`](../dotnet11) and
described in the [main README](../README.md).

## Run

Requires the .NET 10 SDK and Docker.

```bash
dotnet run --project src/Billable.AppHost
```

The Aspire dashboard opens. PostgreSQL and pgAdmin start in containers, the API waits for the
database and applies migrations (Development only). API reference: `https://localhost:7180/scalar`.
Creating migrations: see [Migrations](../README.md#migrations).

## Results with Ardalis.Result

- Expected failures are factory methods in `Domain/XErrors.cs` that return a `Result` with a status
  (`NotFound`, `Conflict`, `Invalid`) and a message prefixed with a code:

  ```csharp
  public static Result NotDraft(Guid invoiceId) =>
      Result.Conflict($"Invoicing.NotDraft: invoice '{invoiceId}' is not a draft; issued invoices are immutable, use a credit note.");
  ```

- Aggregates and handlers return `Result` / `Result<T>`; a handler passes a failed domain result on
  unchanged (`if (!result.IsSuccess) return result;`).
- Endpoints map results to HTTP with `ToMinimalApiResult()`, so the status code comes from the result's
  status. Validation uses the same path: `validator.ValidateRequestAsync(...)` returns a `Result`.
- Module API commands return `Result` as well (`LockEntriesAsync` → `Result.Conflict` with the
  `TimeTracking.TimeCannotBeBilled` code).

Compared with the unions of `dotnet11`, the possible failures of an operation are not visible in its
signature, and the compiler does not check that every failure is handled. In exchange the code is shorter
and needs no pass-on switches between domain and handler.

## Packages

`net10.0` throughout, with ASP.NET Core / EF Core 10, Npgsql via Aspire, and `Ardalis.Result`
(+ `.AspNetCore`, `.FluentValidation`). The SDK is pinned to 10.0.100 (`rollForward: latestFeature`) in `global.json`.
