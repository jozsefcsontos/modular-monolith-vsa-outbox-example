# Modular Monolith Example (VSA): Project Brief

## Purpose
Build a modern, realistic **example** project to serve as the reference architecture for my
upcoming projects. A synthetic template would be too abstract to show the patterns, so this
is a working example instead. My existing projects will later be refactored to follow it.
A migration guide is out of scope for now.

## Background

### Current approach
- Based on Milan Jovanović's *Modular Monolith* course.
  Reference source: `c:\Users\JC\sources\misc\evently`
  - Modular monolith, Clean Architecture (CA), use-case driven
  - MediatR for in-process communication between layers and for dispatching domain events
- My existing projects follow Milan's pattern, with these changes:
  - CA layers are **folders**, not separate projects
  - MediatR → **SlimMessageBus** (MediatR is now commercial)
  - MassTransit → **SlimMessageBus**
  - **Ardalis.Result** for the Result pattern
  - Reference project: `c:\Users\JC\sources\repos\hydra-trader`

### Why change
Anton Martyniuk's article
[How to structure production apps with Vertical Slice Architecture in .NET (2026)](https://antondevtips.com/blog/how-to-structure-production-apps-with-vertical-slice-architecture-in-dotnet-in-2026)
suggests that Vertical Slice Architecture (VSA) is friendlier to both developers and AI
tools (fewer tokens and less file-hopping) than my current CA design. This applies
especially to how I handle cross-cutting concerns today, through SlimMessageBus
interceptors (`LoggingInterceptor.cs`, `ValidationInterceptor.cs`).

## Goals
1. **Propose an example domain first** that is realistic enough to show the patterns below.
   Wait for my approval before implementing anything.
2. Build a **modular monolith** that uses:
   - **Vertical Slice Architecture**, following Anton's article
   - **Domain events** and **integration events** over **SlimMessageBus, in-memory only**
     (no external broker)
   - **Minimal APIs**
   - **PostgreSQL** with EF Core, orchestrated with **.NET Aspire**
3. Provide two versions of the **same example** (same domain, modules and features) in
   `c:\Users\JC\sources\ai\project-template-2027\`:
   - `dotnet10/` uses .NET 10 and **Ardalis.Result**
   - `dotnet11/` uses .NET 11 / C# 15, with **union types** replacing the Result pattern
     ([What's new in .NET 11 and C# 15](https://antondevtips.com/blog/new-features-in-dotnet-11-and-csharp-15))

   The only intended difference between the two is how results and errors are represented.

## Example domain: freelance invoicing and time tracking (approved)

### Modules
| Module | Responsibility |
|---|---|
| **Clients** | Clients, contract hourly rates, payment terms, on-hold status |
| **TimeTracking** | Projects and time entries (billable / non-billable) |
| **Invoicing** | Invoices, invoice lines, credit notes, late fees |
| **Payments** | Recording received payments and allocating them to invoices |

### Business rules
- A time entry can be edited or deleted only while it is **unbilled**. Once it is on an
  issued invoice it is **locked**.
- Invoice lifecycle: `Draft → Issued → PartiallyPaid → Paid`, or `Draft/Issued → Void`.
- An **issued invoice is immutable**. Corrections are made with a **credit note**.
- An invoice can be issued only if it has at least one line and the client is not on hold.
- Payment terms (for example net 30) set the due date when the invoice is issued.
- **Overdue** invoices get a late fee once, applied by a background job (hosted service).
- A payment can't exceed the open balance of the invoice it is allocated to.

### Event flow
```
Invoicing     ──LockEntriesAsync (command)───────►  TimeTracking (lock billed entries, or refuse)
Invoicing     ──InvoiceVoided (integration)──────►  TimeTracking (unlock entries)
Payments      ──PaymentReceived (integration)────►  Invoicing    (apply payment, update status)
Invoicing     ──InvoicePaid (domain)─────────────►  Invoicing    (e.g. log / notify)
```
Synchronous cross-module calls go through public APIs, for example Invoicing reads
billable time from `ITimeTrackingModuleApi` and client terms and on-hold status from
`IClientsModuleApi`. Public APIs may also expose commands, for when the caller needs the
answer: Invoicing locks the drafted time with `LockEntriesAsync` before issuing, so a
refusal (time billed elsewhere, no longer billable or deleted) stops the issue. A "client put on hold" event was dropped: Invoicing checks the hold
status at issue time, so no module needs to react to the change itself.

**Status:** `dotnet10/` and `dotnet11/` are both implemented and smoke-tested end to end
(see each folder's `README.md`).

### Union showcase (`dotnet11`)
```csharp
union IssueInvoiceResult(InvoiceResponse, InvoiceNotFound, ClientNotFound,
                         InvoiceNotDraft, ClientOnHold, NothingToBill, TimeCannotBeBilled);
```
The aggregate's own `IssueRejection(InvoiceNotDraft, ClientOnHold, NothingToBill)` is a subset;
the handler adds the failures that come from other modules.

## Constraints
- **Drop the SlimMessageBus interceptors** (`LoggingInterceptor`, `ValidationInterceptor`)
  completely. Handle cross-cutting concerns the way Anton's article does (see the answers below).
- SlimMessageBus is used **only for domain and integration events**. Use cases are plain
  handler classes called directly from endpoints, with no mediator.
- **No tests** for now. This includes architecture tests.

## Design input (from my research)
The notes below are **input to consider**, not binding decisions.

Jimmy Bogard, who popularised VSA, recommends starting with simple handlers and moving logic
into the domain model once it repeats or carries invariants.

**Core idea:** *slices are vertical, but the domain model is shared.*
Slice the use cases, not the aggregates.

```
Shipments/                      ← module
  Domain/
    Shipment.cs                 ← aggregate: invariants, domain events
    ShipmentItem.cs
    Address.cs                  ← value object
  Features/
    CreateShipment/
      CreateShipmentEndpoint.cs
      CreateShipmentHandler.cs
    DispatchShipment/
    CancelShipment/
  Infrastructure/
    ShipmentsDbContext.cs
```

Handlers are thin orchestration code: **load → call domain behaviour → save**.

```csharp
internal sealed class CancelShipmentHandler(ShipmentsDbContext db)
{
    public async Task<Result> HandleAsync(CancelShipmentCommand cmd, CancellationToken ct)
    {
        var shipment = await db.Shipments.FindAsync([cmd.Id], ct);
        if (shipment is null) return Result.NotFound();

        var result = shipment.Cancel(cmd.Reason);   // rule lives in the aggregate
        if (result.IsFailure) return result;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed class Shipment
{
    public Result Cancel(string reason)
    {
        if (Status is ShipmentStatus.Dispatched or ShipmentStatus.Delivered)
            return Result.Failure("Cannot cancel a dispatched shipment.");

        Status = ShipmentStatus.Cancelled;
        Raise(new ShipmentCancelledEvent(Id, reason));
        return Result.Success();
    }
}
```

### Guidelines
- **Invariants belong in aggregates.** Validation, authorisation and response shaping stay in the slice.
- **Reads may bypass the domain.** Query slices project directly from `DbContext` to DTOs
  with `AsNoTracking()`. This is the natural CQRS split that VSA encourages.
- **No shared "Services" folder for cross-slice logic.** A rule needed by two slices belongs
  on the aggregate or in a domain service under `Domain/`.
- **Aggregates raise domain events.** Dispatch them in `SaveChanges` or through an outbox,
  not from the handler.
- **Keep the dependency rule per module.** `Domain/` must not reference EF Core or ASP.NET Core.

In short: **DDD inside each module, VSA for the application layer.** For rich domains this
fits better than either pure CA layering or pure transaction-script slices.

## Questions and answers
These are the proposed answers. Revise them if the implementation shows a better approach.

### 1. How does VSA handle a large domain model?
Slice the **use cases**, not the model. Each module owns its own `Domain/` folder, shared by
all slices in that module. A large domain is split along **module (bounded context)
boundaries** first: each module has its own aggregates, its own `DbContext` and its own
database schema. Modules never reference each other's domain types. They communicate only
through a small public API contract (Anton's `Modules.{Module}.PublicApi`, such as
`IStockModuleApi`) or through integration events.

### 2. How does VSA handle a rich domain model?
Handlers stay thin: load the aggregate, call a domain method, save. Invariants and state
transitions live on the aggregate, which returns a result (Ardalis.Result in `dotnet10`,
a union in `dotnet11`) and raises domain events. Start with simple handlers. Move logic into
the aggregate, or into a domain service under `Domain/`, once it repeats across slices or
protects an invariant.

### 3. How are cross-cutting concerns (logging, validation) handled?
This follows Anton's approach and replaces the SlimMessageBus interceptors:
- **Validation:** each slice has a FluentValidation validator. The endpoint runs it
  **explicitly** before calling the handler and returns a validation problem on failure.
- **Logging:** `ILogger<T>` is injected directly into the handlers and event handlers that
  need it. Request-level logging and tracing come from ASP.NET Core and Aspire
  (OpenTelemetry), not from a pipeline.
- **Errors:** expected failures are returned as results, not thrown. Errors are defined per
  module in static classes (such as `ShipmentErrors`). A `ToProblem()` extension in the
  endpoint maps error types to HTTP status codes. Unexpected exceptions go to the global
  exception handler (`IExceptionHandler` with ProblemDetails).
- **Wiring:** handlers implement a marker interface (`IHandler`) and are registered by
  assembly scanning. Endpoints implement `IApiEndpoint` and are mapped at startup.

### 4. How are domain events raised?
Aggregates raise them by calling `Raise(...)` inside domain methods, which adds them to an
in-memory list on the entity. Handlers never publish domain events themselves. This differs
from Anton's article, which publishes from the handler.

### 5. Where are domain events handled?
An EF Core `SaveChanges` interceptor (or an override of `SaveChangesAsync`) collects the
raised events and publishes them through **in-memory SlimMessageBus** after the changes are
saved. Domain event handlers live in the module that raised the event, in the relevant
slice's `Events/` folder. When another module needs to react, a domain event handler
publishes an **integration event**, defined in the publishing module's public contracts.
The consuming module handles it in its own slice.
