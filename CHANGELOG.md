# Changelog

All notable changes to this example are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/), applied to the template: a **major** version changes
behaviour or contracts that a project built on the previous version relies on.

## Unreleased

### Added

- `docs/concepts.md`: a short introduction for readers new to the ideas behind this example (modular monolith,
  module boundaries, Vertical Slice Architecture, domain model, domain and integration events, the transactional
  outbox, idempotency and eventual consistency), in simple words with diagrams. It includes benefits, costs and when
  to use each idea, how saving triggers domain events, and a glossary. The README links to it at the top.

## 2.0.0 - 2026-10-30

A transactional outbox per module, reservations instead of lock + undo, refusals reported as events, and a test
suite. Breaking, because event delivery changes from synchronous to eventually consistent and the event handler
and module API contracts change.

### Upgrading a project built on 1.x

1. Remove SlimMessageBus (package, `AddEventBus`). Change handlers to `HandleAsync(event, ct)` and pick the contract
   by when they must run: `IDomainEventHandler<T>` (in the transaction), `IAfterCommitDomainEventHandler<T>` (side
   effects after the commit) or `IIntegrationEventHandler<T>` (another module's event).
2. Replace `await publisher.PublishAsync(e)` with `publisher.Publish(e)` inside a domain event handler.
3. Add `.AddOutbox()` to each module's `OnModelCreating` and create a migration per module.
4. Make every integration event consumer idempotent (a unique key per event or per business id), and handle a
   refusal by publishing an event back instead of throwing.
5. Anything that read another module's change right after publishing now sees it a moment later: give such
   decisions a margin (see the late-fee grace period) or a reservation.

### Added

- Transactional outbox per module: an `outbox_messages` table in each module's schema (migration `AddOutbox`),
  one row per consumer, written in the same transaction as the change that caused it.
- An outbox processor per module (background service): claims rows with `FOR UPDATE SKIP LOCKED`, retries with
  exponential backoff, dead-letters after `MaxAttempts`, deletes handled rows after `Retention`, and is woken
  in-process right after a save. Settings in the `Outbox` configuration section.
- `IAfterCommitDomainEventHandler<T>` for side effects of a domain event after the commit (`InvoicePaidHandler`).
- Outbox health check per module (`outbox-<schema>`, Degraded on dead-lettered or stuck rows), traces that
  continue from the publishing request into the consumer, and `billable.outbox.*` counters.
- README: *Domain and integration events* and *Delivery guarantees* sections, updated diagrams.
- Refused payments are reported back: `Invoice.RefusePayment(...)` raises `PaymentRefusedDomainEvent`, published as
  `PaymentNotAppliedIntegrationEvent`, and Payments marks the payment `Unapplied` with the reason. Payments get a
  `Status` (`Recorded` / `Unapplied`) and `UnappliedReason`, also in the API response (migration `PaymentStatus`).
- Time reservations: issuing an invoice reserves its time (`TimeEntry.ReservedUntil`), and `InvoiceIssuedIntegrationEvent`
  (in the outbox, with the issue) confirms it. `ExpireReservations` job settles expired reservations: confirmed if
  Invoicing reports the invoice issued (`IInvoicingModuleApi.GetBillingStateAsync`), released otherwise. Settings in
  `TimeTracking:Reservations`. Time entries get an `xmin` concurrency token and `reservedUntil` in the API response
  (migration `TimeEntryReservations`).
- `appsettings.json` lists the `Outbox` and `TimeTracking:Reservations` settings with their defaults.
- Late-fee grace period: `Invoicing:LateFees:GraceDays` (default 3). The fee applies only to invoices overdue by more
  than that, so a payment still on its way through the outbox never triggers one. `Invoice.ApplyLateFee` takes
  `graceDays`.
- Tests (`tests/`, xUnit v3 on Microsoft.Testing.Platform):
  - `Billable.ArchitectureTests`: module boundaries, `PublicApi` contents, domain layering, where events live.
  - `Billable.IntegrationTests`: the API on PostgreSQL (Testcontainers). `DeliverOutboxAsync` delivers every
    message twice, `HoldOutboxAsync` holds a module's outbox back. Covers the cross-module flows, reservations,
    late fees, dead-lettering, trace context and two instances sharing an outbox.
  - README section *Tests*.

### Changed

- **Domain events are dispatched inside `SaveChanges`, before the commit** (`DispatchDomainEventsInterceptor`,
  was `PublishDomainEventsInterceptor` after the commit). A failing domain event handler now rolls the change back.
- **Integration events are delivered through the outbox after the commit**, at least once, instead of synchronously
  inside the publishing request. Another module sees the effect a moment later.
- Event handler contracts: `HandleAsync(event, ct)` instead of SlimMessageBus's `OnHandle`;
  `IIntegrationEventHandler<T>` is now an outbox consumer.
- `IEventPublisher.Publish(...)` (synchronous; it writes to the outbox) replaces `PublishAsync(...)`, and throws
  outside a domain event handler.
- **`ITimeTrackingModuleApi.LockEntriesAsync` is replaced by `ReserveEntriesAsync`**, and `ReleaseEntriesAsync` is
  removed: `IssueInvoiceHandler` no longer undoes anything (no try/catch, no `IsSaved()`); an unconfirmed reservation
  expires instead. The `LockBilledEntries` slice is now `ReserveEntries`.
- Event handlers are registered by `AddModuleFeatures` with the rest of the module; `AddEventBus` is gone.
- `global.json` selects Microsoft.Testing.Platform for `dotnet test`. `Program` is `public partial` for
  `WebApplicationFactory`, and module internals are visible to `Billable.IntegrationTests` (`Directory.Modules.props`).

### Removed

- SlimMessageBus. Nothing is left for a bus to do in-process; a broker comes back when a module is extracted.

## 1.1.0 - 2026-10-26

One codebase instead of two. A project started from `dotnet10/` in 1.0.0 is unaffected: its code is unchanged.

### Changed

- The .NET 10 codebase moved from `dotnet10/` to the repository root. It still uses Ardalis.Result.
- The Ardalis.Result notes from `dotnet10/README.md` moved into the main README (*Results and errors*).
- The API's user-secrets ID is now `billable-api` (was `billable-api-dotnet10`).

### Removed

- The `dotnet11/` variant (.NET 11 / C# 15, results as unions). Keeping two codebases in step for one
  language feature cost more than it showed. Its approach (result shapes, compiler settings, pitfalls,
  when to choose it) is documented in the main README, and the full implementation stays available at
  tag `v1.0.0`.

## 1.0.0 - 2026-10-26

The first version: a modular monolith with Vertical Slice Architecture, in two variants with the
same domain, modules, features, schema and migrations.

### Added

- Example domain: freelance invoicing and time tracking, in four modules (Clients, TimeTracking,
  Invoicing, Payments), each with its own PostgreSQL schema and migrations history.
- Module shape: `Domain/`, `Features/` (one folder per use case), `Infrastructure/`, `PublicApi/`,
  plus a `.PublicApi` project with the module's API, DTOs and integration events.
- Plain handlers (`IHandler`) called directly from Minimal API endpoints (`IApiEndpoint`), registered by
  scanning. No mediator and no pipeline; validation (FluentValidation) runs explicitly in the endpoint.
- Rich `Invoice` aggregate: draft lines, issuing, voiding, credit notes, payment allocation, late fees.
- Domain events raised by aggregates and dispatched after `SaveChanges`; integration events between
  modules; both over in-memory SlimMessageBus.
- Cross-module queries and commands through `IXModuleApi`. Issuing an invoice locks its time with the
  `LockEntriesAsync` command and undoes the lock with `ReleaseEntriesAsync` if issuing fails.
- A background job (`ApplyLateFees`) as a slice triggered by time.
- .NET Aspire AppHost (PostgreSQL, pgAdmin), service defaults (OpenTelemetry, health checks, resilience),
  Scalar API reference, ProblemDetails for unexpected errors.
- `dotnet10`: .NET 10, expected failures as `Ardalis.Result`.
- `dotnet11`: .NET 11 / C# 15, expected failures as unions of error records, with non-exhaustive
  switches and nullable warnings treated as errors.
- Documentation: a main README for everything both variants share (with diagrams), and a short README per variant.
