# Concepts: a short introduction

This page explains the ideas behind this project in simple words. Read it before the [README](../README.md).
The README is the reference: it says *how* this project does things. This page says *what* the ideas are and *why*
they are useful.

Each concept has the same parts:

- **What it is**: one or two sentences.
- **A picture**: a small diagram.
- **In this project**: where to look in the code.
- **Benefits** and **costs**: what you get, and what you pay for it.
- **When to use it**: only for the ideas where you have a real choice.

Reading time: about 15 minutes.

## Contents

1. [The example](#1-the-example)
2. [Modular monolith](#2-modular-monolith)
3. [Module boundaries](#3-module-boundaries)
4. [Vertical Slice Architecture (VSA)](#4-vertical-slice-architecture-vsa)
5. [Domain model](#5-domain-model)
6. [How modules talk](#6-how-modules-talk)
7. [Domain events and integration events](#7-domain-events-and-integration-events)
8. [The transactional outbox](#8-the-transactional-outbox)
9. [What the outbox means for your code](#9-what-the-outbox-means-for-your-code)
10. [The whole picture](#10-the-whole-picture)
11. [Glossary](#11-glossary)

---

## 1. The example

The project is **Billable**, a small invoicing application for freelancers. It has four parts:

| Module | What it does |
|---|---|
| **Clients** | The people you work for, their hourly rate and payment terms |
| **TimeTracking** | Projects and the hours you worked |
| **Invoicing** | Invoices built from the hours, credit notes, late fees |
| **Payments** | Money you received for an invoice |

Every example below uses these four modules.

---

## 2. Modular monolith

### What it is

A **monolith** is one application: one codebase, one deployment, one process.
A **modular monolith** is still one application, but its code is split into **modules**. Each module owns one
business area and its own data. Modules are separated by clear rules, almost like separate services, but they run
in the same process.

### A picture

```mermaid
flowchart LR
    subgraph A["Classic monolith"]
        direction TB
        A1["All code mixed together<br/>Any part can use any other part"]
        A2[("One database<br/>shared tables")]
        A1 --> A2
    end

    subgraph B["Modular monolith"]
        direction TB
        B1["Clients"] ~~~ B2["Invoicing"]
        B3["TimeTracking"] ~~~ B4["Payments"]
        B5[("One database<br/>one schema per module")]
    end

    subgraph C["Microservices"]
        direction TB
        C1["Service A"] --- C1db[("DB A")]
        C2["Service B"] --- C2db[("DB B")]
    end

    A -- "add rules" --> B
    B -- "split the process<br/>(only if needed)" --> C
```

| | Classic monolith | Modular monolith | Microservices |
|---|---|---|---|
| Deployments | 1 | 1 | Many |
| Code separation | Weak | Strong (enforced by rules) | Strong (by the network) |
| Calls between parts | Method call | Method call | Network call |
| Data | Shared tables | Each module owns its tables | Each service owns its database |
| Operations effort | Low | Low | High |

### In this project

One host, `src/Billable.Api`, loads the four modules. Each module is in `src/Billable.Modules.<Name>/`.
All modules use one PostgreSQL database, but each module has its own **schema** (`clients`, `invoicing`, ...).

### Benefits

- **Simple to run.** One deployment, one process, one database. No network between modules.
- **Clear ownership.** Each module has one job. A developer can understand one module without the others.
- **Easy to change your mind.** Moving code between modules is a normal refactoring, not a migration between services.
- **A path to microservices.** If one module later needs its own process (for scale, or for a separate team),
  its boundaries already exist. You cut along a line that is already there.

### Costs

- **Discipline.** The compiler alone does not stop a developer from crossing a boundary. You need rules and tests
  (see [Module boundaries](#3-module-boundaries)).
- **One deployment for everything.** You cannot deploy or scale one module alone.
- **Shared failure.** If the process crashes, all modules are down.

### When to use it

- **Use it** as the default for a new business application, especially with one team or a few teams.
- **Use it** when the business areas are not fully clear yet. Modules are cheap to move; services are not.
- **Consider microservices instead** when parts need very different scaling, must deploy independently,
  or are owned by many teams that must not wait for each other.
- **A classic monolith is fine** for a small application with one simple business area.

---

## 3. Module boundaries

### What it is

A **boundary** is the line around a module. Inside the line, the module is private. To use a module from outside,
you must use its **public contract**: a small, stable set of methods and messages.

The rules in this project:

- A module never reads or writes another module's tables or `DbContext`.
- A module never uses another module's internal classes.
- A module may use only the **PublicApi** of another module.

### A picture

```mermaid
flowchart LR
    subgraph Inv["Invoicing module"]
        direction TB
        InvPub["PublicApi<br/>(contract)"]
        InvIn["Domain, Features,<br/>Infrastructure<br/>(private)"]
    end

    subgraph Cli["Clients module"]
        direction TB
        CliPub["PublicApi<br/>(contract)"]
        CliIn["Domain, Features,<br/>Infrastructure<br/>(private)"]
    end

    InvIn -- "allowed" --> CliPub
    InvIn -. "NOT allowed" .-> CliIn
```

### In this project

Each module is two projects:

| Project | Contains | Who may use it |
|---|---|---|
| `Billable.Modules.Clients` | All the real code. Everything is `internal`. | Only the host (`Billable.Api`) |
| `Billable.Modules.Clients.PublicApi` | `IClientsModuleApi`, its DTOs, and the module's integration events | Other modules |

The rules are checked by tests: see `tests/Billable.ArchitectureTests/ModuleBoundaryTests.cs`.
If someone breaks a boundary, the build fails.

### Benefits

- **Safe changes inside a module.** If you change private code, no other module breaks.
- **Small surface.** Other teams only need to know the contract, not the whole module.
- **Real separation.** Because no module touches another's tables, a module can later move to its own database
  or process.

### Costs

- **More code at the edges.** You write DTOs and contract methods instead of sharing entities.
- **Some data is copied.** A module sometimes keeps its own copy of data it got from another module
  (for example, Invoicing copies the hourly rate onto the invoice line).

---

## 4. Vertical Slice Architecture (VSA)

### What it is

**Vertical Slice Architecture** organizes code **by use case**, not by technical layer.
A **slice** is one use case, for example "Issue an invoice". Everything that this use case needs (endpoint,
request, validation, handler) is in one folder.

In a classic **layered architecture**, one use case is spread over many folders: `Controllers/`, `Services/`,
`Repositories/`, `DTOs/`. To change one feature, you open files in every layer.

### A picture

```mermaid
flowchart LR
    subgraph L["Layered: one feature touches every layer"]
        direction TB
        L1["Controllers"] --> L2["Services"] --> L3["Repositories"] --> L4[("Database")]
    end

    subgraph V["Vertical slices: one feature, one folder"]
        direction LR
        V1["CreateDraftInvoice<br/>endpoint + handler"]
        V2["IssueInvoice<br/>endpoint + handler"]
        V3["ListInvoices<br/>endpoint + SQL query"]
    end
```

Layers cut the code **horizontally**. Slices cut it **vertically**: each slice goes from the request down to the
database for one use case.

### In this project

Slices live in `src/Billable.Modules.<Name>/Features/`. For example:

```
Invoicing/Features/
  CreateDraftInvoice/   endpoint, validator, handler
  IssueInvoice/         endpoint, handler
  ListInvoices/         endpoint with a direct SQL query (no handler needed)
  ApplyPayment/         no endpoint: started by an event from Payments
  ApplyLateFees/        no endpoint: started by a timer (background job)
```

A slice does not always start with HTTP. It can start with an HTTP request, an event, a call from another module,
or a timer. The handler behind it looks the same.

Important: VSA is used **inside each module**. Modules split the application by business area; slices split a
module by use case.

### Benefits

- **Easy to find code.** One feature is in one folder.
- **Small, safe changes.** A new feature is a new folder. You rarely change code that other features use.
- **Each slice can be different.** A simple read can be one SQL query. A complex write can use the rich domain model.
  You don't force the same layers on every use case.
- **Good for parallel work.** Two developers on two features rarely edit the same files.

### Costs

- **Some repeated code.** Two slices may contain similar code. This is often acceptable; extract shared code only
  when the duplication is real and stable.
- **Business rules can scatter.** If every slice holds its own rules, the same rule may appear in many places.
  This project avoids that by keeping rules in the domain model (next section).
- **Needs agreed conventions.** Without a team agreement on what goes in a slice, slices start to look all different.

### When to use it

- **Use it** when the application has many use cases that change independently, which is most business applications.
- **Use it** together with a domain model when the business rules are complex.
- **Layers may be enough** for a very small application or a simple CRUD API with few rules.

---

## 5. Domain model

This section is short. You need it to understand domain events.

### What it is

The **domain** is the business area that the software is about: here, invoicing for freelancers.
The **domain model** is the code that holds the business rules.

An **aggregate** is a group of objects that are always changed together, through one main object.
`Invoice` is an aggregate: it contains its lines, credit notes and payments. You never change an invoice line
directly; you ask the `Invoice`.

An **invariant** is a rule that must always be true. The aggregate protects it. Examples:

- An issued invoice cannot be changed.
- A payment cannot be more than the open balance.

### A picture

```mermaid
flowchart LR
    H["Handler<br/>(in a slice)"] -- "1 load" --> DB[("Database")]
    H -- "2 call one method<br/>invoice.Issue(...)" --> Agg["Invoice aggregate<br/>checks the rules"]
    H -- "3 save" --> DB
```

### In this project

- Aggregates: `src/Billable.Modules.Invoicing/Domain/Invoice.cs`, `Client.cs`, `TimeEntry.cs`, `Payment.cs`.
- Handlers stay thin: load, call one domain method, save. The rules are in the aggregate, not in the handler.

---

## 6. How modules talk

Modules must work together. For example, when an invoice is issued, TimeTracking must mark the hours as billed.
There are two ways for modules to talk.

### Synchronous call

One module calls a method on another module's public API and **waits for the answer**.

- A **query** asks for data: "What are the payment terms of this client?"
- A **command** asks for a change and gets an answer: "Reserve these hours for this invoice. Yes or no?"

### Event

A module says **"this happened"** and does not wait. It does not know who listens.
For example: "Payment received." Other modules react to it later, in their own time.

### A picture

```mermaid
flowchart LR
    Inv["Invoicing"] -- "sync query:<br/>GetBillingProfile" --> Cli["Clients"]
    Pay["Payments"] -. "event:<br/>PaymentReceived" .-> Inv
```

Solid arrow: a call that waits for an answer. Dashed arrow: an event; nobody waits.

### Benefits of events

- **Loose coupling.** The sender does not know who reacts. You can add a new listener without changing the sender.
- **Independent failure.** If the listener fails, the sender's work is still saved. The listener retries later.

### Costs of events

- **Delay.** The other module sees the change a moment later, not at once (see
  [eventual consistency](#eventual-consistency)).
- **Harder to follow.** You cannot read the whole flow in one method. You must look for who listens.

### When to use which

- **Use an event by default**, when the sender only needs to say what happened.
- **Use a sync query** when you need another module's data **to make a decision now**.
- **Use a sync command** only when you need to know **if the other module accepted** the change, and you must act
  on a "no". Keep these rare: they couple modules more tightly.

---

## 7. Domain events and integration events

Both are events: messages that say "something happened" (always in the past tense: `InvoiceIssued`,
`PaymentReceived`). The difference is **who listens** and **when**.

### What they are

A **domain event** is raised by an aggregate **inside a module**. Only the same module listens.
It is handled **in the same database transaction** as the change that raised it.
Example: `InvoiceIssuedDomainEvent`.

An **integration event** is a message **for other modules**. It is part of the module's public contract.
It is handled **after the transaction is committed**, in the other module's own transaction.
Example: `PaymentReceivedIntegrationEvent`.

The line between them is the **transaction boundary**.

### A picture

```mermaid
flowchart LR
    subgraph tx["Payments module: one transaction"]
        direction TB
        A["Payment.Record()<br/>raises PaymentRecorded<br/>(domain event)"]
        B["Domain event handler<br/>publishes PaymentReceived<br/>(integration event)"]
        A --> B
    end

    tx -- "after commit" --> C["Invoicing module<br/>handles PaymentReceived<br/>in its own transaction"]
```

| | Domain event | Integration event |
|---|---|---|
| Who listens | The same module | Other modules |
| When it runs | Before the commit, same transaction | After the commit, separate transaction |
| If the handler fails | The whole change is rolled back | The sender's change stays; the handler is retried |
| Where it is defined | `Domain/` (private) | `PublicApi` project (contract) |
| Can it change? | Freely, it is private | Carefully, other modules depend on it |

### In this project

- Domain events: `src/Billable.Modules.Invoicing/Domain/InvoiceDomainEvents.cs`.
- An integration event: `src/Billable.Modules.Payments.PublicApi/PaymentReceivedIntegrationEvent.cs`.
- The translation from one to the other:
  `src/Billable.Modules.Payments/Features/RecordPayment/PaymentRecordedDomainEventHandler.cs`.

### What triggers a domain event?

There is **no message bus** and no `Publish(...)` call. **Saving triggers it.**

1. A domain method calls `Raise(...)`. This only **adds the event to a list** on the aggregate. Nothing runs yet.
2. The handler of the slice calls `SaveChangesAsync()`, as usual.
3. Before EF Core writes to the database, an **interceptor** takes the events from all changed aggregates and calls
   every `IDomainEventHandler<TEvent>` that is registered for them (a normal method call, through dependency injection).
4. If those handlers raise new events, they are handled too, in the same way.
5. EF Core commits **everything in one transaction**: the aggregate, the handlers' changes, and the outbox rows.
   If a handler throws an exception, nothing is saved.
6. After the commit, the interceptor wakes the outbox processor, which delivers the integration events.

```mermaid
sequenceDiagram
    participant H as Slice handler
    participant A as Payment aggregate
    participant EF as SaveChangesAsync<br/>(interceptor)
    participant DH as Domain event handler
    participant DB as Database

    H->>A: Payment.Record(...)
    A->>A: Raise(PaymentRecorded)<br/>only added to a list
    H->>EF: SaveChangesAsync()
    rect rgba(127, 127, 127, 0.12)
        Note over EF,DB: One transaction
        EF->>A: collect and clear the events
        EF->>DH: HandleAsync(PaymentRecorded)
        DH->>EF: publish PaymentReceived<br/>(becomes an outbox row)
        EF->>DB: INSERT payment + outbox row, COMMIT
    end
    EF-->>EF: after commit: wake the outbox processor
```

Why not publish with a bus (for example `bus.Publish(event)`)?

- **You cannot forget it.** If the aggregate changed and raised an event, the event goes out with the save.
- **The timing is always the same.** The event is handled before the commit, never for a change that was not saved.
- **No extra infrastructure.** Inside one module, a method call is enough.

A message broker becomes useful only for integration events, and only when a module runs in its own process.

In this project: `src/Billable.Common/Domain/Entity.cs` (`Raise`) and
`src/Billable.Common/Persistence/DispatchDomainEventsInterceptor.cs` (the dispatch).

### Benefits

- **Domain events** keep side effects out of the aggregate. The aggregate says what happened; separate handlers
  decide what to do about it. And because they run in the same transaction, everything is saved together or
  nothing is.
- **Integration events** keep modules independent. The private domain event can change at any time; only the
  integration event is a promise to other modules.

### Costs

- **Two event types for one fact.** You write a domain event and an integration event, plus the code that
  translates one into the other.
- **Integration events are a public contract.** Changing them needs the same care as changing a public API.

---

## 8. The transactional outbox

### The problem

When a payment is recorded, Payments must do **two** things:

1. Save the payment in its database.
2. Send `PaymentReceived` to Invoicing.

These are two separate actions. One of them can fail while the other succeeds:

```mermaid
sequenceDiagram
    participant P as Payments
    participant DB as Database
    participant I as Invoicing

    P->>DB: save payment
    DB-->>P: committed
    P-xI: send PaymentReceived
    Note over P,I: The app crashes here.<br/>The payment is saved, but Invoicing never hears about it.<br/>The invoice stays unpaid forever.
```

If you send first and save second, the opposite can happen: Invoicing applies a payment that was never saved.
This is called the **dual-write problem**: you write to two places, and you cannot make both writes one atomic action.

### What it is

The **transactional outbox** solves this. Instead of sending the event directly, the module **saves the event
as a row in an `outbox` table, in the same transaction as the business data**. Either both are saved, or neither.

Later, a background worker (the **outbox processor**) reads the rows and delivers them to the listeners.
When a delivery succeeds, the row is marked as done. If it fails, the row is retried later.

### A picture

```mermaid
sequenceDiagram
    participant P as Payments
    participant DB as Payments schema
    participant W as Outbox processor
    participant I as Invoicing

    rect rgba(127, 127, 127, 0.12)
        Note over P,DB: One transaction
        P->>DB: INSERT payment
        P->>DB: INSERT outbox row (PaymentReceived)
    end
    P-->>P: return 201 to the user

    W->>DB: read pending rows
    W->>I: deliver PaymentReceived
    I->>I: apply payment to invoice, save
    W->>DB: mark row as done
    Note over W,I: If delivery fails, the row stays pending<br/>and the processor tries again later.
```

### In this project

- Each module has its own `outbox_messages` table in its own schema.
- Writing: `src/Billable.Common/Outbox/OutboxWriter.cs`.
- Delivering and retrying: `src/Billable.Common/Outbox/OutboxProcessor.cs`.
- There is **no message broker** (like RabbitMQ). All modules run in one process, so the processor calls the
  listeners directly. A broker becomes useful only when a module runs in its own process.

### Benefits

- **No lost events.** If the data is saved, the event is saved too. A crash after the commit is fine: the processor
  delivers the event after the restart.
- **No events for data that was never saved.** If the transaction rolls back, the outbox row is rolled back too.
- **The user gets the true result.** The request returns when its own module has saved. A failure in another module
  does not turn a successful request into an error.
- **Automatic retries.** A temporary failure (timeout, database busy) is retried with growing delays.

### Costs

- **Delay.** The listener runs a moment after the request returned.
- **Messages can arrive twice.** See the next section.
- **More moving parts.** An extra table, a background worker, and something to monitor (failed rows).

### When to use it

- **Use it** whenever a change in your database must reliably cause something somewhere else: another module,
  an e-mail, another system.
- **Use it** when losing that message would leave the data wrong (an unpaid invoice that was actually paid).
- **You may skip it** when losing the message is acceptable (for example, a "nice to have" notification),
  or when both changes can be in one transaction anyway.

---

## 9. What the outbox means for your code

The outbox gives strong guarantees, but not perfect ones. Every developer on this project needs these three ideas.

### At least once

The outbox delivers every message **at least once**, but sometimes **more than once**.

Why? The listener saves its change in its own transaction. Then the processor marks the row as done in a second
transaction. If the app crashes between the two, the row is still "pending", so the message is delivered again.

```mermaid
sequenceDiagram
    participant W as Outbox processor
    participant I as Invoicing

    W->>I: deliver PaymentReceived
    I->>I: apply payment, commit
    Note over W: crash before "mark as done"
    W->>I: deliver PaymentReceived again
    I->>I: payment already applied: do nothing
```

### Idempotent

So every listener must be **idempotent**: handling the same message twice must have the same effect as handling it
once.

In this project: `Invoice.ApplyPayment` first checks if this payment ID is already applied. If yes, it does nothing.
See `src/Billable.Modules.Invoicing/Domain/Invoice.cs` and
`src/Billable.Modules.Invoicing/Features/ApplyPayment/PaymentReceivedHandler.cs`.

The integration tests deliver **every message twice** on purpose, to prove that all listeners are idempotent.

### Eventual consistency

After a request returns, other modules are **not updated yet**. They will be updated **soon** (usually within
milliseconds). This is called **eventual consistency**: the data becomes consistent, but not at the same instant.

What this means in practice:

- Don't save in one module and then read the result from another module in the same request.
- Give time-based decisions a margin. Example: the late-fee job waits a few **grace days** after the due date, so
  a payment that was recorded but not yet applied never causes a late fee by mistake.
- Don't rely on the order of messages. Check the current state instead.

---

## 10. The whole picture

Recording a payment, from the HTTP request to the updated invoice:

```mermaid
flowchart TB
    U(["User: POST /payments"]) --> EP

    subgraph PM["Payments module"]
        EP["RecordPayment slice<br/>endpoint + handler"] --> AG["Payment aggregate<br/>checks the rules<br/>raises PaymentRecorded"]
        AG --> DEH["Domain event handler<br/>publishes PaymentReceived"]
        subgraph TX["One transaction"]
            DB1[("payment row")]
            OB[("outbox row")]
        end
        DEH --> TX
        TX --> PROC["Outbox processor"]
    end

    PROC -- "integration event<br/>(at least once)" --> IEH

    subgraph IM["Invoicing module"]
        IEH["ApplyPayment slice<br/>idempotent handler"] --> INV["Invoice aggregate<br/>ApplyPayment"]
        INV --> DB2[("invoice row")]
    end
```

All the concepts in one flow:

- **Modular monolith**: Payments and Invoicing are two modules in one application.
- **Boundaries**: Payments does not touch Invoicing's tables. It only publishes an event from its PublicApi.
- **VSA**: `RecordPayment` and `ApplyPayment` are two slices, each in its own folder.
- **Domain model**: the aggregates check the rules (`Payment.Record`, `Invoice.ApplyPayment`).
- **Domain event**: `PaymentRecorded`, handled inside Payments, in the same transaction.
- **Integration event**: `PaymentReceived`, for Invoicing, after the commit.
- **Outbox**: the event is saved with the payment, so it cannot be lost.
- **Idempotency**: Invoicing can safely receive the event twice.

### Next steps

Now read the [README](../README.md). These sections build on this page:

- [Architecture](../README.md#architecture): projects and folders in detail.
- [Conventions](../README.md#conventions): the rules for writing slices and handlers.
- [Domain and integration events](../README.md#domain-and-integration-events): all event types, including
  after-commit handlers.
- [Cross-module flow](../README.md#cross-module-flow): the full sequence for issuing an invoice (with a
  reservation) and for recording a payment.
- [Delivery guarantees](../README.md#delivery-guarantees) and [Known limits](../README.md#known-limits): retries,
  failed messages, and what the outbox does not solve.

---

## 11. Glossary

| Term | Meaning |
|---|---|
| **Aggregate** | A group of objects changed together through one main object, which protects the business rules. |
| **At least once** | Every message is delivered, but some may be delivered more than once. |
| **Boundary** | The line around a module. Outside code may only use the module's public contract. |
| **Command** | A request to change something. A sync command returns whether the change was accepted. |
| **Domain** | The business area the software is about. |
| **Domain event** | "Something happened" inside a module. Handled by the same module, in the same transaction. |
| **Dual-write problem** | Writing to two places (database and messaging) that cannot be one atomic action. One can fail. |
| **Eventual consistency** | Other parts of the system see a change a short time later, not at the same instant. |
| **Idempotent** | Doing it twice has the same effect as doing it once. |
| **Integration event** | "Something happened" in one module, for other modules. Handled after the commit. |
| **Interceptor** | Code that EF Core runs at fixed moments, for example just before `SaveChangesAsync` writes to the database. |
| **Invariant** | A business rule that must always be true. |
| **Modular monolith** | One application, split into modules with strict boundaries. |
| **Module** | One business area with its own code and its own data. |
| **Outbox** | A table where events are saved in the same transaction as the data, and delivered later. |
| **PublicApi** | The project with a module's contract: its API interface, DTOs and integration events. |
| **Query** | A request for data. It changes nothing. |
| **Slice** | One use case and all the code it needs, in one folder. |
| **Transaction** | A group of database changes that are saved together or not at all. |
| **Vertical Slice Architecture** | Organizing code by use case (slices) instead of by technical layer. |
