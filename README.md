# Billable: a modular monolith example with Vertical Slice Architecture

A working example to start new .NET projects from. It is deliberately a real (small) business
domain rather than a synthetic template, so the patterns can be seen under realistic pressure:
a rich aggregate, cross-module rules, background jobs and events.

**.NET 10 (LTS) · VSA per module · DDD inside modules · domain events in the transaction, integration
events through a transactional outbox · Ardalis.Result · Minimal APIs · EF Core + PostgreSQL · .NET Aspire.**

C# 15 unions are a documented alternative to Ardalis.Result: see [Results and errors](#results-and-errors).

**New to modular monoliths, vertical slices or the outbox?** Start with [Concepts](docs/concepts.md): a short
introduction with diagrams.

Changes are listed in the [changelog](CHANGELOG.md). Versions follow [SemVer](https://semver.org/),
applied to the template: a major version changes behaviour a project built on the previous one relies on.

## Contents

- [Quick start](#quick-start)
- [Example domain](#example-domain)
- [Architecture](#architecture)
- [Conventions](#conventions)
- [Design decisions](#design-decisions)
- [Results and errors](#results-and-errors) (Ardalis.Result, and C# 15 unions as the alternative)
- [Mapping](#mapping)
- [Cross-module flow](#cross-module-flow)
- [Delivery guarantees](#delivery-guarantees)
- [Known limits](#known-limits)
- [Tests](#tests)
- [Migrations](#migrations)
- [Starting a new project from this example](#starting-a-new-project-from-this-example)
- [Further reading](#further-reading)
- [License](#license)

## Quick start

Requires the .NET 10 SDK and Docker.

```bash
dotnet run --project src/Billable.AppHost
```

The Aspire dashboard opens. PostgreSQL and pgAdmin start in containers, the API waits for the
database and applies migrations (Development only). API reference: `https://localhost:7180/scalar`.

```bash
dotnet test   # architecture tests, and integration tests on a PostgreSQL container (Docker)
```

## Example domain

Freelance invoicing and time tracking.

| Module | Responsibility |
|---|---|
| **Clients** | Clients, contract hourly rates, payment terms, on-hold status |
| **TimeTracking** | Projects and time entries (billable / non-billable); entries are locked once reserved or billed |
| **Invoicing** | Invoices, invoice lines, credit notes, late fees (the rich domain) |
| **Payments** | Recording received payments against invoices |

Business rules:

- A time entry can be edited or deleted only while it is **unbilled**. Issuing an invoice **reserves** its time and
  the issue confirms it as **billed**; either way it is **locked**. Voiding the invoice releases it.
- An **issued invoice is immutable**. Corrections are made with a **credit note**.
- An invoice can be issued only if it has a billable amount and the client is not on hold.
- Payment terms (for example net 30) set the due date when the invoice is issued.
- **Overdue** invoices get a late fee once, applied by a background job after a **grace period**
  (`Invoicing:LateFees:GraceDays`, 3 days by default).
- A payment can't exceed the open balance of its invoice. If the balance drops after Payments checked it (a credit
  note in between), Invoicing refuses the payment and Payments marks it **Unapplied** for follow-up.

Invoice lifecycle:

```mermaid
stateDiagram-v2
    [*] --> Draft: CreateDraftInvoice
    Draft --> Issued: Issue (reserves, then bills the time)
    Issued --> PartiallyPaid: payment / credit note
    PartiallyPaid --> Paid: remaining balance settled
    Issued --> Paid: full payment / credit note
    Draft --> Void: Void
    Issued --> Void: Void (no settlements yet, releases the time)
    Paid --> [*]
    Void --> [*]
```

## Architecture

### Modules and how they talk

```mermaid
flowchart LR
    Clients["Clients"]
    TimeTracking["TimeTracking"]
    Invoicing["Invoicing"]
    Payments["Payments"]

    Invoicing -- "query: GetBillingProfile" --> Clients
    TimeTracking -- "query: Exists" --> Clients
    Invoicing -- "query: GetUnbilledTime<br/>command: ReserveEntries" --> TimeTracking
    TimeTracking -- "query: GetBillingState" --> Invoicing
    Payments -- "query: GetPaymentInfo" --> Invoicing

    Invoicing -. "event: InvoiceIssued, InvoiceVoided" .-> TimeTracking
    Payments -. "event: PaymentReceived" .-> Invoicing
    Invoicing -. "event: PaymentNotApplied" .-> Payments
```

Solid arrows are synchronous calls through the callee's `IXModuleApi`; dashed arrows are integration
events. A module never touches another module's `DbContext` or tables.

### Projects

```
src/
  Billable.AppHost/            Aspire: postgres + api
  Billable.ServiceDefaults/    OpenTelemetry, health checks, resilience
  Billable.Api/                Host: composes modules, exception handler
  Billable.Common/             Tiny shared kernel (Entity, events, outbox, IHandler, IApiEndpoint, DB wiring)
  Billable.Modules.Clients/                Clients, rates, payment terms, on-hold
  Billable.Modules.Clients.PublicApi/
  Billable.Modules.TimeTracking/           Projects and time entries (reserved, then billed)
  Billable.Modules.TimeTracking.PublicApi/
  Billable.Modules.Invoicing/              Invoice aggregate, credit notes, late fees (rich domain)
  Billable.Modules.Invoicing.PublicApi/
  Billable.Modules.Payments/               Recorded payments
  Billable.Modules.Payments.PublicApi/
tests/
  Billable.ArchitectureTests/  Module boundaries and layering rules
  Billable.IntegrationTests/   The API on PostgreSQL (Testcontainers); every message delivered twice
```

Each module has two projects:

| Project | Contents | Who may reference it |
|---|---|---|
| `Billable.Modules.X` | `Domain/`, `Features/`, `Infrastructure/`, `PublicApi/` (implementation). Everything `internal` | Only the API host |
| `Billable.Modules.X.PublicApi` | `IXModuleApi` + DTOs + **integration events** | Other modules |

```mermaid
flowchart TB
    AppHost["Billable.AppHost"] -. runs .-> Api["Billable.Api"]
    Api --> SD["Billable.ServiceDefaults"]
    Api --> X["Billable.Modules.X"]
    X --> XP["Billable.Modules.X.PublicApi"]
    X --> YP["Billable.Modules.Y.PublicApi<br/>(only other modules' contracts)"]
    X --> Common["Billable.Common"]
    XP --> Common
    YP --> Common
```

All projects sit side by side under `src/`; the module projects are grouped only by the `Modules`
solution folder in `Billable.slnx`. Settings shared by every `Billable.Modules.*` project (reference to
Common, global usings) live in `Directory.Modules.props`, which `Directory.Build.props` imports by
project name. Package versions are central (`Directory.Packages.props`), and the SDK is pinned in `global.json`.

### Inside a module

```
Invoicing/
  Domain/                  Invoice aggregate (+ lines, credit notes, payment allocations), errors, domain events
  Features/
    CreateDraftInvoice/    Endpoint + request + validator, Handler
    IssueInvoice/          Endpoint, Handler (reserves the time in TimeTracking with a command first)
    ApplyPayment/          Integration event handler (no endpoint: triggered by Payments)
    ApplyLateFees/         Background job + handler (triggered by time)
    ListInvoices/          Read slice: SQL projection, no aggregate
    Shared/                Routes, response DTOs, mappings
  Infrastructure/          DbContext, EF configuration, migrations
  PublicApi/               IInvoicingModuleApi implementation
```

A slice is triggered by something: an HTTP endpoint, an integration event, a module API command or a
timer. The trigger is the slice's "endpoint"; the handler behind it looks the same in every case.

## Conventions

- **A slice = one folder per use case.** Small slices keep the endpoint, request, validator and handler
  in one file; bigger ones split them. Reads may skip the handler entirely.
- **Handlers are plain classes** marked `IHandler`, registered by scanning, injected into the endpoint and
  called directly. No mediator, no pipeline.
- **Validation** runs explicitly in the endpoint (`validator.ValidateRequestAsync`) before the handler.
- **Logging**: `ILogger<T>` where it matters; request logging and tracing come from Aspire / OpenTelemetry.
- **Errors**: expected failures are `Result`s, returned rather than thrown, and defined per module in
  `Domain/XErrors.cs`. The endpoint maps them to HTTP with `ToMinimalApiResult()` (see
  [Results and errors](#results-and-errors)). Unexpected exceptions go to `UnhandledExceptionHandler` (ProblemDetails).
- **Invariants live in aggregates.** Handlers load, call one domain method, save.
- **Domain events** are raised by aggregates (`Raise(...)`) and dispatched by
  `DispatchDomainEventsInterceptor` inside `SaveChanges`, **before the commit**. A domain event handler may
  translate one into an **integration event** for other modules (`IEventPublisher`), which goes to the
  module's **outbox** in the same transaction (see [Domain and integration events](#domain-and-integration-events)).
- **Modules talk in two ways**, and never touch another module's `DbContext` or tables:
  - **Synchronous calls** through `IXModuleApi`, which may expose both kinds of method:
    - **Queries**, when the caller needs another module's data to decide (`GetBillingProfileAsync`).
    - **Commands**, when the caller needs to know whether another module accepted a change and must
      act on a refusal (`ReserveEntriesAsync`: Invoicing reserves the drafted time before issuing).
      A command returns a `Result` for expected failures instead of throwing. Inside the owning module it works
      like a handler: load the aggregate, call one domain method, save. The owner's invariants still apply.
  - **Integration events**, when the publisher only states what happened and doesn't need an answer
    (`InvoiceVoided` → TimeTracking releases entries). The publisher doesn't know who reacts.

  Use an event by default. Choose a command only when the caller needs the outcome, and keep
  command calls one-way between two modules: if A calls B's commands, B learns about A through events.
  A command commits in its own `DbContext`, separately from the caller's change (see [Known limits](#known-limits)).
- **One database, one schema per module**, each with its own migrations history.

## Design decisions

**DDD inside each module, VSA for the application layer.** For rich domains this fits better than
either Clean Architecture layering or pure transaction-script slices.

### Large domain models: slice the use cases, not the model

A large domain is split along **module (bounded context) boundaries** first. Each module has its own
aggregates, `DbContext` and database schema, and modules never reference each other's domain types:
they share only a small `PublicApi` contract. Inside a module, all slices share one `Domain/` folder.
Slices are vertical; the domain model is not sliced.

### Rich domain models: thin handlers, logic in aggregates

Handlers are orchestration: **load → call one domain method → save**. Invariants and state transitions
live on the aggregate, which returns its expected failures and raises domain events. Start with simple
handlers, and move logic into the aggregate (or a domain service under `Domain/`) once it repeats across
slices or protects an invariant. `Invoice` is the example of a rich aggregate.

- **Invariants belong in aggregates.** Validation of the request, authorisation and response shaping stay in the slice.
- **Reads may bypass the domain.** Query slices project straight from the `DbContext` into DTOs with
  `AsNoTracking()`. This is the CQRS split VSA encourages naturally.
- **No shared "Services" folder** for cross-slice logic. A rule two slices need belongs on the aggregate
  or in a domain service under `Domain/`.
- **The dependency rule holds per module.** `Domain/` references neither EF Core nor ASP.NET Core.

### Cross-cutting concerns: explicit, not a pipeline

There is no mediator and no behaviour pipeline. Each concern is handled where it is visible:

| Concern | Where |
|---|---|
| Validation | FluentValidation validator per slice, called by the endpoint before the handler |
| Logging, tracing, metrics | `ILogger<T>` where it adds information; requests, HTTP and SQL are traced by OpenTelemetry (Aspire) |
| Expected errors | Returned from aggregates and handlers, mapped to HTTP by the endpoint |
| Unexpected errors | Global `IExceptionHandler` → ProblemDetails |
| Wiring | `IHandler` and `IApiEndpoint` marker interfaces, registered by assembly scanning |

The cost is a few explicit lines per endpoint; the gain is that a slice can be read top to bottom
without knowing what runs around it.

### Domain and integration events

Aggregates call `Raise(...)` inside domain methods; handlers never publish domain events themselves.
The line between the two kinds of event is the **transaction boundary**:

| | Handled by | Runs | Interface |
|---|---|---|---|
| **Domain event** | The module that raised it, same `DbContext` | Inside `SaveChanges`, **before the commit** | `IDomainEventHandler<T>` |
| **Integration event** | Other modules, each with its own `DbContext` | **After the commit**, through the publisher's outbox | `IIntegrationEventHandler<T>` |
| Domain event, side effect | The module that raised it | **After the commit**, through the outbox | `IAfterCommitDomainEventHandler<T>` |

```mermaid
flowchart LR
    subgraph tx["One transaction (publishing module)"]
        Agg["Aggregate<br/>Raise(DomainEvent)"] --> Save["SaveChanges<br/>(interceptor)"]
        Save --> DEH["IDomainEventHandler<br/>(same module)"]
        DEH -- "IEventPublisher" --> OB[("outbox_messages<br/>one row per consumer")]
        Save -- "after-commit handlers" --> OB
    end
    OB --> Proc["Outbox processor<br/>(per module)"]
    Proc --> IEH["IIntegrationEventHandler<br/>(other module)"]
    Proc --> ACH["IAfterCommitDomainEventHandler<br/>(same module)"]
```

Rules:

- **A domain event handler changes only this module's data, or publishes.** It runs in the transaction, so if it
  throws, nothing is saved. Anything outside the database (an e-mail, an HTTP call, another module's API) could
  happen for a change that then rolls back: that belongs in an after-commit handler (`InvoicePaidHandler` sends
  the receipt this way).
- **Integration events are published only from domain event handlers.** `IEventPublisher` writes to the outbox of
  the `DbContext` being saved; called anywhere else, it throws.
- **Outbox consumers are idempotent.** They are delivered at least once (see [Delivery guarantees](#delivery-guarantees)).
  They **throw** when a retry can help (a timeout, a concurrency conflict) and **return** when it can't (the
  business rules refused).

Each module has an `outbox_messages` table in its own schema, and one row per **consumer**: an event with two
consumers is two rows, retried independently, so one failing consumer never replays the other. Writing a row per
consumer works because every consumer is known in-process; this is also why no inbox is needed (see *Extracting
a module* under [Delivery guarantees](#delivery-guarantees)). A background processor per module delivers the rows.

There is no message bus. Domain events are a method call inside `SaveChanges`, and the outbox calls its consumers
directly. A broker (RabbitMQ, Azure Service Bus) becomes useful only when a module runs in its own process.

## Results and errors

Expected failures (not found, a rule refused the change) are returned, never thrown. Exceptions are for bugs
and infrastructure failures. The example uses **Ardalis.Result**. **C# 15 unions** are the alternative once a
project targets .NET 11; they are documented below from a full implementation of this example (tag `v1.0.0`,
folder `dotnet11/`) that was dropped because keeping two codebases in step only for a language feature cost
more than it showed.

### Ardalis.Result (used here)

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
- Module API commands return `Result` as well (`ReserveEntriesAsync` → `Result.Conflict` with the
  `TimeTracking.TimeCannotBeBilled` code).

### Alternative: C# 15 unions

Every expected failure becomes its own record, and operations return a **union** of their possible outcomes.
The signature then lists every way an operation can end, and the compiler checks that each one is handled.

| Where | Shape | Example |
|---|---|---|
| Aggregate **factory** | union of the entity and its failures | `union LogTimeOutcome(TimeEntry, ProjectArchived, InvalidHours)` |
| Aggregate **state change** | `null` on success, otherwise a rejection (record or union) | `IssueRejection? Issue(...)`, `ProjectArchived? Archive()` |
| **Handler** (the use case) | union of the response and *every* failure, named `XResult` | `union IssueInvoiceResult(InvoiceResponse, InvoiceNotFound, ClientNotFound, InvoiceNotDraft, ClientOnHold, NothingToBill, TimeCannotBeBilled)` |
| **Module API command** | like a handler, but the union and its failure records are public, in the `PublicApi` project | `union ReserveEntriesResult(Success, TimeCannotBeBilled)` |

```csharp
// Errors: one record per failure, deriving from Error(Code, Message)
public sealed record InvoiceNotDraft(Guid InvoiceId)
    : Error("Invoicing.NotDraft", $"Invoice '{InvoiceId}' is not a draft; issued invoices are immutable, use a credit note.");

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

Rules that made it work:

- Errors derive from `Error(Code, Message)` only so a small `ApiProblems` helper can build a ProblemDetails
  (`detail` = message, `code` extension). Don't switch on `Error` as a catch-all; list the cases.
- Commands with nothing to return use a `Success` case (→ `204 No Content`).
- `Directory.Build.props` turns **CS8509** (non-exhaustive switch) and **nullable** warnings into errors.
  Add a case to a union and every switch that doesn't handle it stops compiling.
- An "impossible" domain failure is not added to the handler's union. It is thrown as a bug. The union
  makes you decide which failures are expected.
- The aggregate's `IssueRejection(InvoiceNotDraft, ClientOnHold, NothingToBill)` is a subset of
  `IssueInvoiceResult`; the handler adds the failures that come from other modules.

Pitfalls found while building it:

- **Unions don't convert into each other.** `IssueRejection` is not assignable to `IssueInvoiceResult`
  even though every case fits. Hence the explicit pass-on switches above.
- **Only switch *expressions* are checked for exhaustiveness.** A `switch` statement over a union is not, and
  the compiler then also complains that not all code paths return. Use expressions, with `await` inside an
  arm when needed (`Payment payment => await SaveAsync(payment, ct)`).
- **`null` can end up *inside* a union.** For `IssueRejection? X()`, `return null;` is "no rejection", but
  `return a ? new InvoiceNotDraft(Id) : b ? new NothingToBill(Id) : null;` is not. The inner conditional is
  typed `NothingToBill`, so its null becomes a union holding null, *with no warning*. `is { } rejected` then
  matches and the switch throws at runtime. Write such checks as `if`/`return`. Returning a nullable record
  (`InvalidHours?`) as a nullable union does give a nullable warning, which the build treats as an error.

### Choosing between them

| | Ardalis.Result | C# 15 unions |
|---|---|---|
| Runtime | .NET 10 (LTS) or later | .NET 11 or later |
| Failures visible in the signature | No (`Result<T>` can fail in any way) | Yes, every case is listed |
| Compiler checks every failure is handled | No | Yes (with CS8509 as error) |
| HTTP mapping | Generic (`ToMinimalApiResult()` from the status) | Explicit, one switch arm per case |
| Code volume | Less | More: pass-on switches between domain, handler and endpoint |
| Dependency | NuGet package | Language only |

Prefer unions when the failure cases drive behaviour (callers branch on them, as Invoicing does on
`TimeCannotBeBilled`) and the project can target .NET 11. Stay with Ardalis.Result for LTS projects, or when
most failures are simply passed through to HTTP. The choice affects every aggregate, handler and endpoint,
so make it at the start of a project.

**On .NET 11** (as of `v1.0.0`): EF Core stayed on 10.x, which runs on .NET 11, because the Npgsql provider and
EFCore.NamingConventions had no stable 11.x release yet. Visual Studio needs a version that supports SDK 11.0.100
(verified with 18.11.4); older ones such as 18.8.2 fail with "Unable to create the Hot Reload browser tools key pair".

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
- **No request → aggregate mappers.** Aggregates are created and changed only through their own factories
  and methods (`Client.Create(...)`, `invoice.Issue(...)`), which enforce the invariants. The handler passes
  the request's values to them; a mapper that sets properties would bypass those rules.

## Cross-module flow

### Command: issuing an invoice

The caller needs the answer, so Invoicing calls TimeTracking's command before saving its own change. The command
and the issue commit in two `DbContext`s, so they can't be one transaction. The command therefore only **reserves**
the time; the reservation becomes final through an event that commits *with* the issue:

```mermaid
sequenceDiagram
    autonumber
    participant C as Client app
    participant I as Invoicing<br/>IssueInvoiceHandler
    participant CL as Clients API
    participant T as TimeTracking

    C->>I: POST /invoices/{id}/issue
    I->>CL: GetBillingProfileAsync
    CL-->>I: terms, on-hold status
    I->>I: invoice.CanBeIssued(...)
    I->>T: ReserveEntriesAsync(invoiceId, entryIds)
    alt refused (billed elsewhere, not billable, deleted)
        T-->>I: TimeCannotBeBilled
        I-->>C: 409, nothing issued
    else reserved (all or none, until now + Duration)
        T-->>I: Success
        I->>I: invoice.Issue(...) + SaveChanges<br/>(+ InvoiceIssued in the outbox, same transaction)
        I-->>C: 200 invoice
        I--)T: InvoiceIssued (outbox, after the commit)
        T->>T: confirm: reserved → billed
    end
    note over T: Expiry job (backstop): an expired reservation is confirmed<br/>if Invoicing says the invoice is issued, released otherwise
```

Every outcome is covered without a compensating call:

| What happens | Result |
|---|---|
| Issue commits | `InvoiceIssued` is in the outbox: the reservation is confirmed, even after a crash |
| Issue fails or the process stops before the commit | No event; the reservation expires and the time is released |
| The event is late (processor down longer than the reservation) | The expiry job asks Invoicing (`GetBillingStateAsync`): issued, so it confirms |
| The invoice is voided before `InvoiceIssued` arrives | The void released the time; the late confirmation finds nothing reserved and takes nothing |
| The user issues again after a failure | Reserving is idempotent per invoice: the same reservation is extended |

### Events: recording a payment

The publisher only states what happened. The payment and its integration event commit together; Invoicing
applies the payment after the commit, so the invoice's balance follows a moment later:

```mermaid
sequenceDiagram
    autonumber
    participant C as Client app
    participant P as Payments<br/>RecordPaymentHandler
    participant O as payments.outbox_messages
    participant W as Payments<br/>outbox processor
    participant I as Invoicing<br/>PaymentReceivedHandler

    C->>P: POST /payments
    P->>P: Payment.Record(...) raises PaymentRecorded
    rect rgba(127, 127, 127, 0.1)
        note over P,O: SaveChanges: one transaction
        P->>P: domain handler publishes PaymentReceivedIntegrationEvent
        P->>O: payment + one outbox row per consumer
    end
    P-->>C: 201 payment
    P--)W: wake up (same process)
    W->>O: claim the row (FOR UPDATE SKIP LOCKED)
    W->>I: PaymentReceivedIntegrationEvent
    I->>I: invoice.ApplyPayment(...) + SaveChanges
    W->>O: mark handled (or schedule a retry)
```

All events:

```
Invoice.Issue()   → InvoiceIssuedDomainEvent   → InvoiceIssuedIntegrationEvent   → outbox → TimeTracking confirms the reserved time
Invoice.Void()    → InvoiceVoidedDomainEvent   → InvoiceVoidedIntegrationEvent   → outbox → TimeTracking releases entries
Payment.Record()  → PaymentRecordedDomainEvent → PaymentReceivedIntegrationEvent → outbox → Invoicing applies payment
Invoice (paid)    → InvoicePaidDomainEvent     → outbox → Invoicing sends the receipt (after-commit handler)
Invoice (refused) → PaymentRefusedDomainEvent  → PaymentNotAppliedIntegrationEvent → outbox → Payments marks the payment Unapplied
```

`PaymentReceived` could be a command too: Invoicing can refuse a payment that exceeds a balance which
changed after Payments checked it. It stays an event so the example shows both styles, and how an event
consumer reports a refusal: **a rejection is an event too, never only a log line**. `PaymentReceivedHandler`
doesn't throw (a retry would be refused the same way); it calls `invoice.RefusePayment(...)`, whose domain event
becomes `PaymentNotApplied`, and Payments marks the payment `Unapplied` with the reason.

## Delivery guarantees

What the outbox guarantees:

- **No lost events.** An integration event (or after-commit work) is saved in the same transaction as the change
  that caused it. If the process stops after the commit, the processor delivers it after the restart.
- **The caller's result is the truth.** A request returns once its own module has committed; another module's
  failure no longer turns a saved change into a 500.
- **Retries.** A consumer that throws is retried with exponential backoff (2 s, 4 s, … up to `MaxRetryDelay`).
  After `MaxAttempts` the row is **dead-lettered**: kept with `failed_at` and the error, no longer retried.
- **Several instances.** A row is claimed with `FOR UPDATE SKIP LOCKED`, so instances share the work without
  handling the same row at the same time.

What it does not guarantee, and what follows from that:

- **At least once, not exactly once.** The consumer commits in its own module, the row is marked in the
  publisher's: a crash in between delivers the message again. Consumers must be idempotent
  (`Invoice.ApplyPayment` ignores a payment it already applied; releasing released time changes nothing).
- **Eventual consistency.** Another module sees the effect a moment after the request returned (milliseconds when
  the processor is woken in-process, at most `PollingInterval` otherwise). Don't read your own write across modules,
  and give decisions that depend on another module's events a margin: the late-fee job waits `GraceDays` past the
  due date, so a payment that is recorded but not yet applied never triggers a fee.
- **No ordering between consumers or events.** Rows are retried independently. Handlers check state rather than
  rely on arrival order.
- **Retries don't fix business refusals.** A consumer that returns after a refusal (a payment the invoice can no
  longer take) has handled the message; the refusal itself needs a flow of its own. Publish it back as an event
  (`PaymentNotApplied`), so the publisher can show it and act on it.

Operations: the `Outbox` configuration section holds the settings (`OutboxOptions`). Each module's outbox has a
health check (`outbox-<schema>`) that reports **Degraded** for dead-lettered rows or rows pending longer than
`MaxPendingAge`. Traces continue from the publishing request into the consumer, and the
`billable.outbox.processed` / `retried` / `dead_lettered` counters are exported with the other OpenTelemetry metrics.
Handled rows are deleted after `Retention`; dead-lettered rows stay until someone looks at them.

**Extracting a module** into its own process changes one thing here: the publisher no longer knows its consumers,
so the processor publishes each event once to a broker, and each consumer deduplicates on arrival with an
**inbox** (event id + consumer, stored in the consumer's schema in the same transaction as its change).

## Known limits

- **Cross-module commands aren't atomic.** A command saves in the callee's `DbContext`, and the caller
  saves in its own. Call the command first and save your own change only if it succeeded, so a refusal
  leaves nothing half-done. For the rest, prefer a **reservation** to a compensating command: the command
  makes a provisional change that expires, and the caller's own transaction confirms it through an event
  (`ReserveEntriesAsync` + `InvoiceIssued`, see [Command: issuing an invoice](#command-issuing-an-invoice)). A compensating call
  is itself a remote call that can fail or never run; an expiry can't. (Sharing one transaction across both
  `DbContext`s would also work, because all modules use one database, but it ties the modules to that database for good.)
- **A request slower than the reservation.** If issuing takes longer than `TimeTracking:Reservations:Duration`
  and the expiry job asks Invoicing before the issue commits, the time is released while the invoice gets issued.
  The confirmation then logs a warning instead of billing the time twice. Keep the duration well above the request timeout.
- **Outbox rows refer to types by name.** Renaming or moving an event or consumer type orphans its pending rows
  (they are dead-lettered with "no consumer"). Drain the outbox before such a rename.
- **After-commit side effects run at least once.** `InvoicePaidHandler` (the receipt) can run twice when a message
  is redelivered. Make such a side effect idempotent where it lands, for example with the event id as the
  idempotency key at the e-mail or payment provider.
- Invoice numbers come from a PostgreSQL sequence: unique, but gaps are possible.

## Tests

```bash
dotnet test                                       # everything; the integration tests need Docker
dotnet test --project tests/Billable.ArchitectureTests
```

The solution runs tests with Microsoft.Testing.Platform (`global.json`) and xUnit v3.

**Architecture tests** (`Billable.ArchitectureTests`) check the rules that keep modules separable:

- a module references other modules only through their `.PublicApi` project
- a `.PublicApi` project references no module implementation, EF Core or ASP.NET Core
- `Domain/` depends on neither EF Core, ASP.NET Core, nor the module's `Features/` or `Infrastructure/`
- integration events are declared in a `.PublicApi` project, domain events in `Domain/`, and domain events are
  handled only in the module that raises them.

A new module joins every rule by adding one line to `Module.All`.

**Integration tests** (`Billable.IntegrationTests`) run the real API (`WebApplicationFactory`) on PostgreSQL in a
container (Testcontainers), one database for the run. Each test creates its own client, so tests don't see each
other's data. `BillableApi` gives them:

| Helper | What it does |
|---|---|
| `DeliverOutboxAsync()` | Waits until every module's outbox is delivered, then **delivers every message again** and waits again. Assertions after it see the state after a duplicate delivery, so every scenario also tests that its consumers are idempotent. Fails on a dead-lettered message. |
| `HoldOutboxAsync(schema)` | Holds back the messages a module writes until disposed: "the outbox is behind", without timing tricks (used for the refused payment). |
| `RunAsync<T>(...)` | Runs a service in its own scope, such as a job's handler, instead of waiting for its timer. |
| `ScalarAsync`, `ExecuteAsync` | SQL for the setup the API can't reach, such as a due date in the past. |

The scenarios: issue and confirm, payment, refused payment, void and late `InvoiceIssued`, reservations that
expire (released or confirmed), the late-fee grace period, dead-lettering with the health check, trace context,
and two API instances sharing one outbox.

## Migrations

Each module has its own migrations and history table. Run from the repository root:

```bash
dotnet tool restore
# a dummy connection string is enough to generate migrations
export ConnectionStrings__billable="Host=localhost;Database=billable;Username=x;Password=x"
dotnet ef migrations add <Name> --project src/Billable.Modules.Invoicing \
  --startup-project src/Billable.Api --context InvoicingDbContext --output-dir Infrastructure/Migrations
```

## Starting a new project from this example

1. Copy the repository (without `.git`), or start a new repository from a tag.
2. Rename the `Billable` prefix (solution, projects, namespaces) and the Aspire database resource
   (`DatabaseExtensions.ConnectionName`).
3. Replace the four modules with your own, keeping the module shape: `Domain/`, `Features/`,
   `Infrastructure/`, `PublicApi/`, plus a `.PublicApi` project.
4. Delete the example migrations and create an `Initial` migration per module.
   List your modules in `Module.All` (architecture tests) and replace the example integration tests.
5. Decide on [Ardalis.Result or unions](#results-and-errors) before writing the first module: switching
   later touches every aggregate, handler and endpoint.
6. Keep the parts of this README that still apply (conventions, design decisions) in your
   project's README, and note the template version you started from (see the [changelog](CHANGELOG.md)).

## Further reading

- Anton Martyniuk: [How to structure production apps with Vertical Slice Architecture in .NET (2026)](https://antondevtips.com/blog/how-to-structure-production-apps-with-vertical-slice-architecture-in-dotnet-in-2026)
- Anton Martyniuk: [New features in .NET 11 and C# 15](https://antondevtips.com/blog/new-features-in-dotnet-11-and-csharp-15)
- Jimmy Bogard on Vertical Slice Architecture: start with simple handlers, push logic into the domain model once it repeats or carries invariants.

## License

[MIT](LICENSE): use it freely as the starting point for your own projects.
