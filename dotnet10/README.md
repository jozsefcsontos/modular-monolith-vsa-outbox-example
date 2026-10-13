# Billable (.NET 10): modular monolith with Vertical Slice Architecture

Freelance invoicing and time tracking. A reference example for:
**VSA per module · DDD inside modules · domain + integration events over in-memory SlimMessageBus ·
Ardalis.Result · Minimal APIs · EF Core + PostgreSQL · .NET Aspire.**

The project brief, and the answers to the design questions, are in [`../instructions-formatted.md`](../instructions-formatted.md).

## Run

Requires the .NET 10 SDK and Docker.

```bash
dotnet run --project src/Billable.AppHost
```

The Aspire dashboard opens. PostgreSQL and pgAdmin start in containers, the API waits for the
database and applies migrations (Development only). API reference: `https://localhost:7180/scalar`.

## Layout

```
src/
  Billable.AppHost/            Aspire: postgres + api
  Billable.ServiceDefaults/    OpenTelemetry, health checks, resilience
  Billable.Api/                Host: composes modules, event bus, exception handler
  Billable.Common/             Tiny shared kernel (Entity, events, IHandler, IApiEndpoint, DB wiring)
  Billable.Modules.Clients/                Clients, rates, payment terms, on-hold
  Billable.Modules.Clients.PublicApi/
  Billable.Modules.TimeTracking/           Projects and time entries (locked once billed)
  Billable.Modules.TimeTracking.PublicApi/
  Billable.Modules.Invoicing/              Invoice aggregate, credit notes, late fees (rich domain)
  Billable.Modules.Invoicing.PublicApi/
  Billable.Modules.Payments/               Recorded payments
  Billable.Modules.Payments.PublicApi/
```

All projects sit side by side under `src/`; the module projects are grouped only by the
`Modules` solution folder in `Billable.slnx`. Settings shared by every `Billable.Modules.*` project
(reference to Common, global usings) live in `Directory.Modules.props`, which `Directory.Build.props`
imports by project name. The SDK is pinned in `global.json`.

Each module has two projects:

| Project | Contents | Who may reference it |
|---|---|---|
| `Billable.Modules.X` | `Domain/`, `Features/`, `Infrastructure/`, `PublicApi/` (implementation). Everything `internal` | Only the API host |
| `Billable.Modules.X.PublicApi` | `IXModuleApi` + DTOs + **integration events** | Other modules |

Inside a module:

```
Invoicing/
  Domain/                  Invoice aggregate (+ lines, credit notes, payment allocations), errors, domain events
  Features/
    CreateDraftInvoice/    Endpoint + request + validator, Handler
    IssueInvoice/          Endpoint, Handler (locks the time in TimeTracking with a command first)
    ApplyPayment/          Integration event handler (no endpoint: triggered by Payments)
    ApplyLateFees/         Background job + handler (triggered by time)
    ListInvoices/          Read slice: SQL projection, no aggregate
    Shared/                Routes, response DTOs, mappings
  Infrastructure/          DbContext, EF configuration, migrations
  PublicApi/               IInvoicingModuleApi implementation
```

## Conventions

- **A slice = one folder per use case.** Small slices keep the endpoint, request, validator and handler
  in one file; bigger ones split them. Reads may skip the handler entirely.
- **Handlers are plain classes** marked `IHandler`, registered by scanning, injected into the endpoint and
  called directly. No mediator, no pipeline.
- **Validation** runs explicitly in the endpoint (`validator.ValidateRequestAsync`) before the handler.
- **Logging**: `ILogger<T>` where it matters; request logging and tracing come from Aspire / OpenTelemetry.
- **Errors**: expected failures are `Result`s defined in `Domain/XErrors.cs`, mapped to HTTP with
  `ToMinimalApiResult()`. Unexpected exceptions go to `UnhandledExceptionHandler` (ProblemDetails).
- **Invariants live in aggregates.** Handlers load, call one domain method, save.
- **Domain events** are raised by aggregates (`Raise(...)`) and dispatched by
  `PublishDomainEventsInterceptor` after `SaveChanges`. A domain event handler may translate one
  into an **integration event** for other modules (`IEventPublisher`).
- **Modules talk in two ways**, and never touch another module's `DbContext` or tables:
  - **Synchronous calls** through `IXModuleApi`, which may expose both kinds of method:
    - **Queries**, when the caller needs another module's data to decide (`GetBillingProfileAsync`).
    - **Commands**, when the caller needs to know whether another module accepted a change and must
      act on a refusal (`LockEntriesAsync`: Invoicing locks the drafted time before issuing).
      A command returns a `Result` for expected failures instead of throwing. Inside the owning module
      it works like a handler: load the aggregate, call one domain method, save. The owner's invariants
      still apply.
  - **Integration events**, when the publisher only states what happened and doesn't need an answer
    (`InvoiceVoided` → TimeTracking releases entries). The publisher doesn't know who reacts.

  Use an event by default. Choose a command only when the caller needs the outcome, and keep
  command calls one-way between two modules: if A calls B's commands, B learns about A through events.
  A command commits in its own `DbContext`, separately from the caller's change (see *Known limits*).
- **One database, one schema per module**, each with its own migrations history.

## Mapping

Manual, with no mapping library. Where a mapping lives depends on who uses the response:

- **A response shared by several slices** has one mapping in `Features/Shared/`. When read slices also
  project it in SQL, the field list is written once as an expression and used both ways:

  ```csharp
  public static readonly Expression<Func<Client, ClientResponse>> Projection =
      c => new ClientResponse(c.Id, c.Name, c.Email, ...);

  private static readonly Func<Client, ClientResponse> Map = Projection.Compile();

  public static ClientResponse ToResponse(this Client c) => Map(c);   // commands, after SaveChanges
  // read slices: db.Clients.AsNoTracking().Select(ClientMappings.Projection)
  ```

  Client, Project, TimeEntry and Payment work this way. `InvoiceMappings.ToResponse()` (returned by 7 slices)
  stays a plain method: no read slice projects it in SQL. `GetInvoice` loads the invoice with its owned
  lines, credit notes and payments and maps it in memory, and `OpenBalance` is a computed property.
- **A response owned by one slice** gets its mapping in that slice: inline while trivial (e.g. `ListInvoices`'
  summary projection), or in a `<Slice>.Mapping.cs` file next to the endpoint once it is not.
- **No request → aggregate mappers.** Aggregates are created and changed only through their own methods
  (`Client.Create(...)`, `invoice.Issue(...)`), which enforce the invariants. The handler passes the
  request's values to them; a mapper that sets properties would bypass those rules.

## Cross-module flow

Commands (the caller needs the answer):

```
IssueInvoiceHandler → ITimeTrackingModuleApi.LockEntriesAsync(invoiceId, entryIds)   all or none
                        refused → 409 TimeTracking.TimeCannotBeBilled, nothing issued
                        locked  → issue + save; if that fails → ReleaseEntriesAsync (undo)
```

Events (the publisher only states what happened):

```
Invoice.Issue()   → InvoiceIssuedDomainEvent   (nothing handles it yet: the time was locked by the command above)
Invoice.Void()    → InvoiceVoidedDomainEvent   → InvoiceVoidedIntegrationEvent   → TimeTracking releases entries
Payment.Record()  → PaymentRecordedDomainEvent → PaymentReceivedIntegrationEvent → Invoicing applies payment
Invoice (paid)    → InvoicePaidDomainEvent     → handled inside Invoicing (receipt)
```

`PaymentReceived` could be a command too: Invoicing can refuse a payment that exceeds a balance which
changed after Payments checked it. It stays an event so the example shows both styles. Such a payment
is recorded but not applied, and `PaymentReceivedHandler` logs it for follow-up.

### Known limits (deliberate, in-memory bus)

- Event handlers run **synchronously in the caller's DI scope**, after the publisher's data is committed.
  There is no outbox: if a handler fails, the caller gets a 500 although its own change is saved.
  Handlers are written to be idempotent, and to log rather than throw for expected races.
- **Cross-module commands aren't atomic either.** A command saves in the callee's `DbContext`, and the caller
  saves in its own. Call the command first and save your own change only if it succeeded, so a refusal
  leaves nothing half-done. If your own save then fails, the callee's change stays: undo it with a
  compensating command, or share one transaction across both `DbContext`s (possible here because all
  modules use one database). `IssueInvoiceHandler` shows the pattern: lock, issue, undo on failure.
- SlimMessageBus's memory provider throws when publishing a type without a producer.
  `AddEventBus` therefore declares a producer for every event type, including those nobody consumes yet.
- Invoice numbers come from a PostgreSQL sequence: unique, but gaps are possible.

## Migrations

```bash
dotnet tool restore
# a dummy connection string is enough to generate migrations
export ConnectionStrings__billable="Host=localhost;Database=billable;Username=x;Password=x"
dotnet ef migrations add <Name> --project src/Billable.Modules.Invoicing \
  --startup-project src/Billable.Api --context InvoicingDbContext --output-dir Infrastructure/Migrations
```
