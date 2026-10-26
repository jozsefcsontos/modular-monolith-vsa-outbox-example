# Billable: a modular monolith example with Vertical Slice Architecture

A working example to start new .NET projects from. It is deliberately a real (small) business
domain rather than a synthetic template, so the patterns can be seen under realistic pressure:
a rich aggregate, cross-module rules, background jobs and events.

**VSA per module · DDD inside modules · domain + integration events over in-memory SlimMessageBus ·
Minimal APIs · EF Core + PostgreSQL · .NET Aspire.**

| Variant | Runtime | Expected failures as | Docs |
|---|---|---|---|
| [`dotnet10/`](dotnet10) | .NET 10 (LTS) | `Ardalis.Result` | [dotnet10/README.md](dotnet10/README.md) |
| [`dotnet11/`](dotnet11) | .NET 11 / C# 15 | C# 15 **unions** of error records | [dotnet11/README.md](dotnet11/README.md) |

Both variants have the same domain, modules, features, schema and migrations. Only the way results
and errors are represented differs. This README covers everything they share; each variant's README
covers running it, its result style and its package notes.

Changes are listed in the [changelog](CHANGELOG.md). Versions follow [SemVer](https://semver.org/),
applied to the template: a major version changes behaviour a project built on the previous one relies on.

## Contents

- [Quick start](#quick-start)
- [Example domain](#example-domain)
- [Architecture](#architecture)
- [Conventions](#conventions)
- [Design decisions](#design-decisions)
- [Mapping](#mapping)
- [Cross-module flow](#cross-module-flow)
- [Known limits](#known-limits)
- [Migrations](#migrations)
- [Starting a new project from this example](#starting-a-new-project-from-this-example)
- [Further reading](#further-reading)

## Quick start

Requires Docker and the SDK of the chosen variant.

```bash
cd dotnet11   # or dotnet10
dotnet run --project src/Billable.AppHost
```

The Aspire dashboard opens. PostgreSQL and pgAdmin start in containers, the API waits for the
database and applies migrations (Development only). API reference: `https://localhost:7180/scalar`.

## Example domain

Freelance invoicing and time tracking.

| Module | Responsibility |
|---|---|
| **Clients** | Clients, contract hourly rates, payment terms, on-hold status |
| **TimeTracking** | Projects and time entries (billable / non-billable); entries are locked once billed |
| **Invoicing** | Invoices, invoice lines, credit notes, late fees (the rich domain) |
| **Payments** | Recording received payments against invoices |

Business rules:

- A time entry can be edited or deleted only while it is **unbilled**. Once it is on an issued invoice it is **locked**.
- An **issued invoice is immutable**. Corrections are made with a **credit note**.
- An invoice can be issued only if it has a billable amount and the client is not on hold.
- Payment terms (for example net 30) set the due date when the invoice is issued.
- **Overdue** invoices get a late fee once, applied by a background job.
- A payment can't exceed the open balance of its invoice.

Invoice lifecycle:

```mermaid
stateDiagram-v2
    [*] --> Draft: CreateDraftInvoice
    Draft --> Issued: Issue (locks the time)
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
    Invoicing -- "query: GetUnbilledTime<br/>command: LockEntries / ReleaseEntries" --> TimeTracking
    Payments -- "query: GetPaymentInfo" --> Invoicing

    Invoicing -. "event: InvoiceVoided" .-> TimeTracking
    Payments -. "event: PaymentReceived" .-> Invoicing
```

Solid arrows are synchronous calls through the callee's `IXModuleApi`; dashed arrows are integration
events. A module never touches another module's `DbContext` or tables.

### Projects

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
    IssueInvoice/          Endpoint, Handler (locks the time in TimeTracking with a command first)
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
- **Errors**: expected failures are returned, not thrown, and defined per module in `Domain/XErrors.cs`.
  The endpoint maps them to HTTP (how depends on the variant). Unexpected exceptions go to
  `UnhandledExceptionHandler` (ProblemDetails).
- **Invariants live in aggregates.** Handlers load, call one domain method, save.
- **Domain events** are raised by aggregates (`Raise(...)`) and dispatched by
  `PublishDomainEventsInterceptor` after `SaveChanges`. A domain event handler may translate one
  into an **integration event** for other modules (`IEventPublisher`).
- **Modules talk in two ways**, and never touch another module's `DbContext` or tables:
  - **Synchronous calls** through `IXModuleApi`, which may expose both kinds of method:
    - **Queries**, when the caller needs another module's data to decide (`GetBillingProfileAsync`).
    - **Commands**, when the caller needs to know whether another module accepted a change and must
      act on a refusal (`LockEntriesAsync`: Invoicing locks the drafted time before issuing).
      A command returns its expected failures instead of throwing. Inside the owning module it works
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

### Domain events: raised by aggregates, dispatched on save

Aggregates call `Raise(...)` inside domain methods. Handlers never publish domain events themselves.
An EF Core `SaveChanges` interceptor collects the raised events and publishes them through the in-memory
bus after the changes are saved. Domain event handlers live in the module that raised the event, in the
relevant slice. When another module must react, a domain event handler publishes an **integration event**,
defined in the publishing module's `PublicApi`; the consuming module handles it in one of its own slices.

```mermaid
flowchart LR
    Agg["Aggregate<br/>Raise(DomainEvent)"] --> Save["SaveChanges<br/>(interceptor)"]
    Save --> DEH["Domain event handler<br/>(same module)"]
    DEH -- "IEventPublisher" --> IE["Integration event<br/>(publisher's PublicApi)"]
    IE --> IEH["Integration event handler<br/>(other module's slice)"]
```

SlimMessageBus is used **only** for domain and integration events. Use cases are not dispatched through it.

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

The caller needs the answer, so Invoicing calls TimeTracking's command before saving its own change:

```mermaid
sequenceDiagram
    autonumber
    participant C as Client app
    participant I as Invoicing<br/>IssueInvoiceHandler
    participant CL as Clients API
    participant T as TimeTracking API

    C->>I: POST /invoices/{id}/issue
    I->>CL: GetBillingProfileAsync
    CL-->>I: terms, on-hold status
    I->>I: invoice.CanBeIssued(...)
    I->>T: LockEntriesAsync(invoiceId, entryIds)
    alt refused (billed elsewhere, not billable, deleted)
        T-->>I: TimeCannotBeBilled
        I-->>C: 409, nothing issued
    else locked (all or none, committed in TimeTracking)
        T-->>I: Success
        I->>I: invoice.Issue(number, ...) + SaveChanges
        opt issue rejected or save failed
            I->>T: ReleaseEntriesAsync (undo the lock)
        end
        I-->>C: 200 invoice
    end
```

### Events: recording a payment

The publisher only states what happened. Today all of this runs synchronously inside the request,
after Payments has committed:

```mermaid
sequenceDiagram
    autonumber
    participant C as Client app
    participant P as Payments<br/>RecordPaymentHandler
    participant Bus as In-memory bus
    participant I as Invoicing<br/>PaymentReceivedHandler

    C->>P: POST /payments
    P->>P: Payment.Record(...) raises PaymentRecorded
    P->>P: SaveChanges (commit)
    P->>Bus: PaymentRecordedDomainEvent
    Bus->>Bus: domain handler publishes PaymentReceivedIntegrationEvent
    Bus->>I: PaymentReceivedIntegrationEvent
    I->>I: invoice.ApplyPayment(...) + SaveChanges
    P-->>C: 201 payment
```

All events:

```
Invoice.Issue()   → InvoiceIssuedDomainEvent   (nothing handles it yet: the time was locked by the command above)
Invoice.Void()    → InvoiceVoidedDomainEvent   → InvoiceVoidedIntegrationEvent   → TimeTracking releases entries
Payment.Record()  → PaymentRecordedDomainEvent → PaymentReceivedIntegrationEvent → Invoicing applies payment
Invoice (paid)    → InvoicePaidDomainEvent     → handled inside Invoicing (receipt)
```

`PaymentReceived` could be a command too: Invoicing can refuse a payment that exceeds a balance which
changed after Payments checked it. It stays an event so the example shows both styles. Such a payment
is recorded but not applied, and `PaymentReceivedHandler` logs it for follow-up.

## Known limits

Deliberate for now; each is a trade-off of the in-memory bus.

- **No outbox.** Event handlers run synchronously in the caller's DI scope, after the publisher's data is
  committed. If a handler fails, the caller gets a 500 although its own change is saved, and the event is
  not retried. If the process stops between the commit and the dispatch, the event is lost.
  Handlers are written to be idempotent, and to log rather than throw for expected races.
- **Cross-module commands aren't atomic.** A command saves in the callee's `DbContext`, and the caller
  saves in its own. Call the command first and save your own change only if it succeeded, so a refusal
  leaves nothing half-done. If your own save then fails, the callee's change stays: undo it with a
  compensating command. `IssueInvoiceHandler` shows the pattern: lock, issue, undo on failure.
  (Sharing one transaction across both `DbContext`s would also work, because all modules use one
  database, but it ties the modules to that database for good.)
- SlimMessageBus's memory provider throws when publishing a type without a producer.
  `AddEventBus` therefore declares a producer for every event type, including those nobody consumes yet.
- Invoice numbers come from a PostgreSQL sequence: unique, but gaps are possible.

## Migrations

Each module has its own migrations and history table. Run from the variant's folder:

```bash
dotnet tool restore
# a dummy connection string is enough to generate migrations
export ConnectionStrings__billable="Host=localhost;Database=billable;Username=x;Password=x"
dotnet ef migrations add <Name> --project src/Billable.Modules.Invoicing \
  --startup-project src/Billable.Api --context InvoicingDbContext --output-dir Infrastructure/Migrations
```

## Starting a new project from this example

1. Copy the variant folder you want (`dotnet10/` or `dotnet11/`).
2. Rename the `Billable` prefix (solution, projects, namespaces) and the Aspire database resource
   (`DatabaseExtensions.ConnectionName`).
3. Replace the four modules with your own, keeping the module shape: `Domain/`, `Features/`,
   `Infrastructure/`, `PublicApi/`, plus a `.PublicApi` project.
4. Delete the example migrations and create an `Initial` migration per module.
5. Take over the parts of this README that still apply (conventions, design decisions) into your
   project's README, and note the template version you started from (see the [changelog](CHANGELOG.md)).

## Further reading

- Anton Martyniuk: [How to structure production apps with Vertical Slice Architecture in .NET (2026)](https://antondevtips.com/blog/how-to-structure-production-apps-with-vertical-slice-architecture-in-dotnet-in-2026)
- Anton Martyniuk: [New features in .NET 11 and C# 15](https://antondevtips.com/blog/new-features-in-dotnet-11-and-csharp-15)
- Jimmy Bogard on Vertical Slice Architecture: start with simple handlers, push logic into the domain model once it repeats or carries invariants.
