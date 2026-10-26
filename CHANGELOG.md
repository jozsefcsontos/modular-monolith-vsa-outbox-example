# Changelog

All notable changes to this example are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/), applied to the template: a **major** version changes
behaviour or contracts that a project built on the previous version relies on.

Both variants share one version. An entry that applies to only one of them says so.

## Unreleased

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
