# System Design: Unified Service Scheduler (Scenario A)

Part 1 deliverable of the Keyloop technical assessment. It describes the service implemented in this repository.
It is kept up to date with the code.

**Scope:** one action, **booking a service appointment**, plus reading back the appointment that was booked. Everything traces to the three core requirements of the brief:

| Id | Brief | Where it is enforced |
| --- | --- | --- |
| R1 | "A user can request an appointment … for a specific vehicle at a desired time" | `POST /api/v1/dealerships/{id}/appointments` |
| R2 | "Check for the availability of both a ServiceBay and a qualified Technician for the entire service duration" | `WorkshopSchedule.Book` (domain), serialised by a per-Dealership lock |
| R3 | "Persist the appointment, associating the customer, vehicle, technician, and service bay" | `appointment` table, written in one transaction with the outbox and the idempotent request |

Items that are not in the brief are marked **[Extension]**. Part 2 is the **backend**: REST API + PostgreSQL; the client is mocked with the OpenAPI document, Scalar UI, an `.http` file and cURL.

Contents: [Design at a glance](#design-at-a-glance) · [1 Architecture](#1-architecture) · [2 Data model and API](#2-data-model-and-api) · [3 Data flow](#3-data-flow) · [4 Technologies](#4-technologies) · [5 Observability](#5-observability) · [6 GenAI in the design phase](#6-genai-in-the-design-phase) · [7 Assumptions](#7-assumptions) · [8 Build for the future](#8-build-for-the-future)

---

## Design at a glance

What was built and why it helps, what was considered and deferred, and how the design scales. Details in the numbered sections.

> **Key assumption, which drives the whole design:** the Dealership is the unit of contention and of scale. A workshop is a building (~10 bays, rarely 20), so bookings per Dealership stay small; what grows is the number of Dealerships (20,000 today, 100,000 as the target). So: serialise bookings **inside** one Dealership, scale **across** Dealerships ([contention analysis](#contention-analysis-this-is-not-a-ticket-sale), assumption T0).

| Built | Why it helps |
| --- | --- |
| Clean Architecture + DDD, layers enforced by tests | Every booking rule sits in one pure aggregate: fast unit tests, rules readable by the business, the database can change without touching them |
| SQL (PostgreSQL), not NoSQL | Skills and bay capabilities are relational; appointment, idempotency and outbox commit in **one** transaction; `EXCLUDE` blocks overlapping time ranges in the database itself |
| Lock the dealership row, then decide | Two people booking the same slot are serialised, so the second sees the first: never "check then insert". Simple and always correct |
| `EXCLUDE` constraints on bay, technician, vehicle | Safety net: even a bug in the code cannot store a double booking |
| Idempotency-Key, Stripe-style (24 h, cleanup job) | A double click or network retry returns the same appointment; the key table stays small |
| `AppointmentBooked` in an outbox, same transaction | No booking without its event, no event without its booking, no distributed transaction |
| AllocationPolicy as a strategy, BestFit by default | A technician hour is what the workshop sells: BestFit fills gaps exactly and keeps long free blocks for long jobs, so fewer hours are lost to gaps nobody can book. Already a per-dealership setting (`dealership.allocation_policy`, read on every booking), ready for dealers to configure |
| Behaviour-Driven Development for acceptance tests (Gherkin + Reqnroll) | Booking rules are business-heavy; scenarios in the business's own words can be read and challenged by a service manager, run as tests through the real API and PostgreSQL, and were approved before any code: one definition of done for the business, me and the AI agent |
| Traces, metrics by refusal reason and lock wait, no personal data | Answers "can customers book, why are they refused, where is it slow" in an incident |

**AllocationPolicy**, a per-dealership setting:

```mermaid
%%{init: {"flowchart": {"wrappingWidth": 420}}}%%
flowchart LR
  WS["WorkshopSchedule<br/>finds every free, qualified<br/>bay + technician pair"] --> P{{"AllocationPolicy<br/>dealer setting<br/>dealership.allocation_policy"}}
  P --> BF["<b>BestFit</b> · built, default<br/>Goal: sell every hour<br/>Picks the pair whose free time<br/>the job fills most exactly<br/>Ties: the less versatile bay,<br/>the less busy technician"]
  P -.-> PS["<b>PreserveScarceSkills</b> · later<br/>Goal: never run out of rare skills<br/>Gives a routine job to the technician<br/>with the fewest skills, keeps EV<br/>technicians free for EV jobs<br/>For: dealers short of EV staff"]
  P -.-> BL["<b>BalanceLoad</b> · later<br/>Goal: fair, sustainable workload<br/>Gives the job to the technician<br/>with the least work that day<br/>For: dealers with overtime or<br/>burnout problems"]
```

| Considered, not built | Why not now |
| --- | --- |
| Exclusion constraints as the only mechanism | They detect overlap but cannot choose a bay and technician or keep idempotency consistent; kept as the safety net |
| Finer locks (per bay/technician) or optimistic retries | ≈10 bays and ~9 bookings/hour per dealership: contention is tiny. Switch when p95 lock wait > 100 ms |
| Outbox relay to a broker | The brief has no consumer yet; the outbox already guarantees nothing is lost when one is added |
| Per-dealership API keys, OAuth2 | Only the booking app calls the API; authentication is enough for the brief, authorization is the next security step |
| More policies: PreserveScarceSkills (keep EV technicians for EV jobs), BalanceLoad (spread work evenly) | BestFit covers the brief; a new policy is one class, no change to the rest. No rule engine: dealers choose a policy, they do not write rules |
| k6 load test | The load numbers are estimates (Little's law, section 8); measure before tuning |

### Scale

Sized for 20,000 dealerships ≈ 340 bookings/s at peak; growth target 100,000 ≈ 1,700/s ([load estimate](#load-estimate-assumptions-the-brief-gives-no-numbers)).

```mermaid
flowchart LR
  C["Clients"] --> LB["Load balancer"]
  LB --> I1["Scheduler Service"] & I2["Scheduler Service"] & IN["Scheduler Service × N<br/>stateless"]
  I1 & I2 & IN --> PB["PgBouncer<br/>(later)"]
  PB --> S1[("Shard 1<br/>dealerships 1…k")] & S2[("Shard 2")] & SN[("Shard N<br/>(later)")]
```

```mermaid
%%{init: {"flowchart": {"wrappingWidth": 420}}}%%
flowchart TB
  T["<b>Today</b>: 20,000 dealerships, ~340 bookings/s at peak<br/>stateless Scheduler Service instances + one PostgreSQL"]
  T -->|"more dealerships: the growth we expect"| L1["<b>Limit 1 · tens of Scheduler Service instances</b><br/>each opens its own connection pool, PostgreSQL runs out of connections<br/>→ PgBouncer; run the cleanup job once, not on every instance"]
  L1 --> L2["<b>Limit 2 · ~100,000 dealerships, ~1,700 bookings/s</b><br/>one primary is the ceiling<br/>→ shard by dealership_id; read replicas for GET; monthly partitions"]
  T -.->|"bigger dealership: unlikely, workshops are buildings"| L3["<b>Limit 3 · one very busy dealership</b><br/>bookings queue on its lock; signal: p95 lock wait > 100 ms<br/>→ lock per bay/technician, then optimistic"]
  L3 -.-> L4["<b>Limit 4 · hundreds of bays</b><br/>loading the whole day gets slow<br/>→ filter candidates in SQL"]
```

| | Ready in this design | Needs work |
| --- | --- | --- |
| **5 Scheduler Service instances** | Stateless; the lock lives in PostgreSQL, not in memory, so correctness holds across instances; ~8 busy DB connections | Nothing |
| **Tens of Scheduler Service instances** | Same correctness; contention depends on one dealership's load, not on the number of instances or dealerships | Each instance opens its own connection pool → PgBouncer. The idempotency cleanup job runs on every instance: safe (deletes are idempotent) but wasteful → one scheduled job |
| **100,000 dealerships** | Every row carries `dealership_id` and no transaction spans two dealerships, so data splits cleanly | One PostgreSQL primary becomes the limit → shard by `dealership_id`; read replicas for `GET`; monthly partitions of `appointment`; cache master data |
| **One very busy dealership** | `scheduler.lock.wait` shows it first | Finer locks, or filter candidates in SQL for hundreds of bays |

---

## 1. Architecture

The Scheduler is **one independently deployable, stateless service** with its own PostgreSQL database. Inside, it follows Clean Architecture with a DDD domain model, so the booking rules do not depend on any framework or database.

```mermaid
flowchart LR
  subgraph Clients["Client (mocked)"]
    C1["Online customer / Service Advisor<br/>(Scalar UI, .http file, cURL)"]
  end

  subgraph SVC["Scheduler Service (.NET 10, stateless, N replicas)"]
    direction TB
    API["Api<br/>Minimal API endpoints, API key check,<br/>validation, Problem Details"]
    APP["Application<br/>BookAppointmentHandler:<br/>unit of work, lock, idempotency"]
    DOM["Domain (pure C#)<br/>WorkshopSchedule aggregate,<br/>Availability Check, AllocationPolicy (BestFit)"]
    INF["Infrastructure<br/>EF Core repositories, unit of work,<br/>Dealership row lock, outbox writer"]
    API --> APP --> DOM
    INF -. implements ports of .-> APP
  end

  DB[("PostgreSQL<br/>seeded master data, appointment,<br/>idempotent_request, outbox_message")]
  RELAY["Outbox relay + message broker<br/>[Extension, not built]"]
  OTEL["OpenTelemetry (OTLP)<br/>Aspire Dashboard locally"]

  C1 -- "HTTPS + X-Api-Key<br/>+ Idempotency-Key" --> API
  INF --> DB
  RELAY -. "reads unpublished<br/>AppointmentBooked" .-> DB
  SVC -. "traces, metrics, logs" .-> OTEL
```

### Component roles

| Component | Role | Does not |
| --- | --- | --- |
| **Client (mocked)** | Sends a booking request, reads an appointment | No real frontend (the brief allows a mock) |
| **Api** | Routes, API key authentication, input validation, maps use-case results to HTTP status codes and RFC 9457 Problem Details with a `reason` field | Contain business rules |
| **Application** | `BookAppointmentHandler` orchestrates the use case: open unit of work → lock the Dealership → check idempotency → load the aggregate → call the domain → save → commit. Depends only on ports (interfaces) it defines | Contain business rules or SQL |
| **Domain** | `WorkshopSchedule` (one Dealership, one local day) holds every booking invariant: past time, OpeningHours, vehicle overlap, eligible bay, qualified technician, half-open `[start, end)` windows, time zones. `IAllocationPolicy` (BestFit) picks the bay and technician. Produces `Appointment` and `AppointmentBooked` | Know about the database, HTTP or the system clock (time comes from NodaTime `IClock`) |
| **Infrastructure** | EF Core + Npgsql implementations of the ports. The **only** place that knows SQL and the Dealership row lock (`SELECT … FOR UPDATE`) | |
| **PostgreSQL** | Source of truth. Transactions and row locks serialise bookings of one Dealership. `EXCLUDE` constraints are a last safety net against overlap | Hold business logic (no stored procedures or triggers) |
| **Outbox relay** [Extension] | Would publish `AppointmentBooked` rows to a broker. Writing the event to `outbox_message` in the booking transaction **is** in scope and built | |
| **OpenTelemetry / Aspire Dashboard** | Receives traces, metrics and logs over OTLP for the demo | Production would export to Keyloop's observability backend |

### Principles

- **The domain decides, the database guarantees.** Rules are C# with unit tests. The database provides the transaction, the row lock and, as a safety net, exclusion constraints.
- **No synchronous call to other systems while booking.** Master data is a seeded copy (A9), so a booking depends only on the service's own database.
- **Stateless:** no in-memory lock or cache affects correctness, so replicas need no coordination.
- **Dealership is the tenant unit:** every table carries `dealership_id`; it is also the future shard key.
- **Enforced in CI:** `tests/Scheduler.ArchitectureTests` fails the build if a layer references a forbidden layer or framework.

---

## 2. Data model and API

All instants are stored in UTC (`timestamptz`). Local time is used only to read OpeningHours, in the Dealership's IANA time zone.

### Entity-relationship diagram

The columns are taken from the EF Core migration `InitialSchema`.

```mermaid
erDiagram
  dealership ||--o{ service_bay : has
  dealership ||--o{ technician : has
  dealership ||--o{ customer : has
  customer ||--o{ vehicle : owns
  service_type ||--o{ service_type_required_skill : "RequiredSkills"
  skill ||--o{ service_type_required_skill : ""
  skill ||--o{ technician_skill : ""
  service_bay ||--o{ service_bay_supported_type : "SupportedServiceTypes"
  service_type ||--o{ service_bay_supported_type : ""
  technician ||--o{ technician_skill : "has Skill"
  technician ||--o{ shift : "works in"
  appointment }o--|| dealership : ""
  appointment }o--|| customer : ""
  appointment }o--|| vehicle : ""
  appointment }o--|| service_type : ""
  appointment }o--|| service_bay : "Allocation"
  appointment }o--|| technician : "Allocation"

  dealership {
    uuid id PK
    text name
    text timezone "IANA, e.g. Europe/London"
    jsonb opening_hours "OpeningHours value object"
    text allocation_policy "default BestFit"
  }
  service_type {
    uuid id PK
    text code UK
    interval standard_duration
  }
  skill {
    text code PK
    text name
  }
  service_type_required_skill {
    uuid service_type_id PK, FK
    text skill_code PK, FK
  }
  service_bay {
    uuid id PK
    uuid dealership_id FK
    text name
  }
  service_bay_supported_type {
    uuid service_bay_id PK, FK
    uuid service_type_id PK, FK
  }
  technician {
    uuid id PK
    uuid dealership_id FK
    text name
  }
  technician_skill {
    uuid technician_id PK, FK
    text skill_code PK, FK
  }
  shift {
    bigint id PK
    uuid technician_id FK
    timestamptz starts_at
    timestamptz ends_at
  }
  customer {
    uuid id PK
    uuid dealership_id FK
  }
  vehicle {
    uuid id PK
    uuid dealership_id FK
    uuid customer_id FK
    varchar17 vin
  }
  appointment {
    uuid id PK
    uuid dealership_id FK
    uuid customer_id FK
    uuid vehicle_id FK
    uuid service_type_id FK
    uuid service_bay_id FK "EXCLUDE no overlap"
    uuid technician_id FK "EXCLUDE no overlap"
    timestamptz service_start "ServiceWindow [start, end)"
    timestamptz service_end
    timestamptz created_at
  }
  idempotent_request {
    uuid dealership_id PK
    uuid idempotency_key PK
    text operation "e.g. BookAppointment"
    text request_hash
    uuid resource_id "id of what was created"
    timestamptz created_at
    timestamptz expires_at "created_at + 24 h"
  }
  outbox_message {
    uuid id PK
    text type "AppointmentBooked"
    jsonb payload
    timestamptz occurred_at
    timestamptz published_at "null until relayed"
  }
```

- **Workshop configuration** (seeded): `dealership` is the root and holds OpeningHours; bays and technicians belong to one Dealership.
- **Capability:** two many-to-many tables. `service_bay_supported_type` links a bay to the ServiceTypes it can do; `technician_skill` and `service_type_required_skill` match a technician to a ServiceType through the `skill` catalogue. The catalogue exists only so a foreign key catches a mistyped skill code, which would otherwise silently refuse every booking with `NO_QUALIFIED_TECHNICIAN`.
- **Availability:** OpeningHours (on `dealership`) bounds the bays, `shift` bounds the technicians.
- **`appointment`** is the only business table the service writes. `idempotent_request` and `outbox_message` are written in the same transaction. Neither has a foreign key: the outbox payload and `resource_id` carry the appointment id, so the idempotency table serves any future write operation, not only booking.
- **Safety net:** three `EXCLUDE USING gist` constraints on `appointment` (bay, technician, vehicle, each with `tstzrange(service_start, service_end, '[)')`), see [section 3](#3-data-flow). Indexes on `(service_bay_id | technician_id | vehicle_id | dealership_id, service_start)` and `shift (technician_id, starts_at)` serve the one-day load of the aggregate.

### Tables

| Table | Key columns | Notes |
| --- | --- | --- |
| `dealership` | `id`, `name`, `timezone`, `opening_hours` (`jsonb`), `allocation_policy` (default `BestFit`) | OpeningHours is a value object: one open–close window per weekday, closed days are `null` and come only from configuration, e.g. `{"Mon": ["08:00","17:00"], …, "Sun": null}` |
| `service_type` | `id`, `code`, `standard_duration` (`interval`) | |
| `skill` | `code`, `name` | Catalogue, so a typo in a skill code fails a foreign key instead of silently refusing every booking |
| `service_type_required_skill` | `service_type_id`, `skill_code` | RequiredSkills |
| `service_bay`, `service_bay_supported_type` | bay `id`, `dealership_id`, `name`; supported service types | SupportedServiceTypes |
| `technician`, `technician_skill`, `shift` | technician, skills, shifts as UTC ranges | |
| `customer`, `vehicle` | ids, `dealership_id`; vehicle also `customer_id`, `vin` | References only, no personal data (A3) |
| `appointment` | `id`, `dealership_id`, `customer_id`, `vehicle_id`, `service_type_id`, `service_bay_id`, `technician_id`, `service_start`, `service_end`, `created_at` | R3. `EXCLUDE USING gist` on bay, technician and vehicle with `tstzrange(start, end, '[)')` |
| `idempotent_request` | PK (`dealership_id`, `idempotency_key`), `operation`, `request_hash`, `resource_id`, `expires_at` | Safe retries. A key is kept 24 h; after that it is forgotten and a request with it is treated as new. A background job deletes expired rows in batches of 1,000 every hour (index on `expires_at`) |
| `outbox_message` | `id`, `type`, `payload` (`jsonb`), `occurred_at`, `published_at` | `AppointmentBooked`, same transaction as the appointment |

### API

Generated from code into [docs/api/scheduler-api.json](../api/scheduler-api.json); CI fails if the committed copy drifts.

`POST /api/v1/dealerships/{dealershipId}/appointments`, headers `X-Api-Key` and `Idempotency-Key` (client-generated UUID, one per booking intent):

```json
{ "serviceTypeId": "…", "customerId": "…", "vehicleId": "…", "desiredStartTime": "2030-01-07T09:00:00+00:00" }
```

`201 Created` with `Location`, body with the appointment, its `serviceWindow`, the chosen `serviceBay` and `technician`. Sending the same key and body again returns the original `201` with header `Idempotent-Replayed: true`.

`GET /api/v1/dealerships/{dealershipId}/appointments/{appointmentId}` returns the same body, or 404.

| HTTP | `reason` | When |
| --- | --- | --- |
| 400 | – | Missing or malformed field, missing `Idempotency-Key` |
| 401 | – | Missing or unknown `X-Api-Key` |
| 404 | `SERVICE_TYPE_NOT_FOUND`, `CUSTOMER_NOT_FOUND`, `VEHICLE_NOT_FOUND`, `DEALERSHIP_NOT_FOUND` | Unknown reference in this Dealership |
| 422 | `IN_THE_PAST` | DesiredStartTime has passed |
| 422 | `OUTSIDE_OPENING_HOURS` | ServiceWindow is not fully inside the day's OpeningHours |
| 422 | `IDEMPOTENCY_KEY_REUSED` | Same key, different request |
| 409 | `VEHICLE_ALREADY_BOOKED` | The vehicle already has an overlapping appointment |
| 409 | `NO_ELIGIBLE_BAY` | No bay supports the service and is free for the whole window |
| 409 | `NO_QUALIFIED_TECHNICIAN` | No technician has all RequiredSkills, is on shift and is free for the whole window |

Convention: 422 = the request can never succeed as sent; 409 = valid, but conflicts with the current schedule.

---

## 3. Data flow

### What "correct" means in the brief

| Phrase in the brief | Commitment | Design consequence |
| --- | --- | --- |
| "Real-Time" | Decide on the schedule as it is now | No availability cache; synchronous answer |
| "Before confirming" | "Booked" means the slot is really held | Check and write are one indivisible step |
| "both a ServiceBay and a qualified Technician" | Missing either means the car cannot be serviced | Both are allocated in the same transaction |
| "for the entire service duration" | Free for the whole window | Half-open overlap test on `[start, end)`; touching windows do not overlap |

### Contention analysis: this is not a ticket sale

- A Dealership has ~10 bays and ~8–15 technicians: a few dozen appointments per day. Promotions do not raise the number of *successful* bookings above physical capacity.
- Bays, technicians and vehicles are never shared between Dealerships, so 20,000 Dealerships are 20,000 independent contention scopes.
- Estimated load per Dealership: ~3 bookings/hour on average, ~9 at peak, ~50 in a burst (see [Load estimate](#load-estimate-assumptions-the-brief-gives-no-numbers)).

So races are real but rare and local to one Dealership. One mistake is expensive (a customer arrives and nothing is free), so it must be impossible, but it does not need queues or distributed locks. Chosen: **the simplest mechanism that is always correct.**

### Race protection: pessimistic lock on the aggregate

The aggregate `WorkshopSchedule` is the consistency boundary. Before loading it, the repository locks the Dealership row in the booking transaction (`SELECT … FROM dealership WHERE id = @id FOR UPDATE`). A second booking for the same Dealership waits a few milliseconds and then reads the updated schedule; other Dealerships run fully in parallel. There is exactly one write path, so there is exactly one place that takes the lock.

Behind the lock, PostgreSQL `EXCLUDE` constraints on bay, technician and vehicle reject any overlap that might ever bypass the code path. They are the safety net, not the mechanism.

### Booking sequence

```mermaid
sequenceDiagram
  autonumber
  participant C as Client
  participant A as Api
  participant H as BookAppointmentHandler
  participant I as Infrastructure
  participant S as WorkshopSchedule
  participant DB as PostgreSQL

  C->>A: POST /appointments (X-Api-Key, Idempotency-Key, body)
  A->>A: authenticate, validate (400/401 without touching the DB)
  A->>H: BookAppointmentCommand
  H->>I: begin unit of work
  H->>I: acquire Dealership lock
  I->>DB: SELECT … FOR UPDATE (waits if another booking holds it)
  H->>I: find idempotent request (expired → forget it)
  alt key already used
    H-->>C: same operation + body → original 201 (Idempotent-Replayed) / different → 422
  end
  H->>I: load service type, customer, vehicle, bays, technicians, shifts, the day's appointments
  H->>S: Book(request, now)
  S-->>H: Appointment + AppointmentBooked, or RejectionReason
  H->>I: save appointment + outbox_message + idempotent_request
  H->>I: commit (releases the lock)
  H-->>C: 201 / 409 / 422
```

**Domain order of checks** in `WorkshopSchedule.Book`: ServiceWindow = `[DesiredStartTime, + StandardDuration)` on UTC instants (correct across DST) → `IN_THE_PAST` → `OUTSIDE_OPENING_HOURS` → `VEHICLE_ALREADY_BOOKED` → `NO_ELIGIBLE_BAY` → `NO_QUALIFIED_TECHNICIAN` → AllocationPolicy picks one bay and one technician.

**BestFit (default AllocationPolicy):** score = idle gap before + after the window on the candidate's own schedule, so the workshop's free time is not fragmented. Ties: the bay that supports fewer service types (keep versatile bays free), then the technician with fewer bookings that day, then id, so the result is deterministic.

**Two requests for the last slot:** the second waits for the lock, then sees the first appointment and receives the real reason (409 `NO_ELIGIBLE_BAY` or `NO_QUALIFIED_TECHNICIAN`). There is no special "race" error because the race cannot happen.

**A retry of a booking that already succeeded** is recognised by its key under the lock, before availability is checked, so it returns the original 201 even though the slot is now full (by its own appointment).

### Alternatives considered

| Option | Pros | Cons | Decision |
| --- | --- | --- | --- |
| **Pessimistic lock per Dealership** | Always correct, simplest, standard SQL, no retry | Bookings of one Dealership queue for a few ms | **Chosen** |
| Finer locks per bay/technician/vehicle | More parallelism in one Dealership | Fixed lock order to avoid deadlocks; retry when two requests pick the same best candidate | Upgrade step 1 |
| Optimistic (version / exclusion constraint as the mechanism) | Nobody waits | Must catch conflicts and retry the allocation | Upgrade step 2 |
| `SERIALIZABLE` isolation | No explicit lock | Generic serialization failures, whole-transaction retries, hard to explain | Rejected |
| Distributed lock (Redis) | Database independent | TTL expiry can still double-book; more infrastructure | Rejected |
| Single writer queue per Dealership | No lock | Asynchronous API contradicts "real-time"; overkill at this load | Rejected |

---

## 4. Technologies

Keyloop is stack-agnostic, so the criteria were: (1) prove the schedule is correct, (2) a stack the author knows deeply enough to verify every line an AI writes, (3) runs locally with one command.

| Area | Choice | Why | Considered |
| --- | --- | --- | --- |
| Language, runtime | **C# / .NET 10 (LTS)** | Author's strongest stack (6+ years); LTS; fast async I/O | Java/Spring, Node.js |
| Web API | **ASP.NET Core Minimal APIs** | Little ceremony for two endpoints; built-in OpenAPI, Problem Details, health checks | MVC controllers |
| Database | **PostgreSQL 18** | ACID transaction around lock + read + write; relational data; `jsonb` for OpeningHours; `EXCLUDE` constraints; light Docker image for compose and Testcontainers; managed on every cloud. One instance carries the design load for 20,000 Dealerships | SQL Server (same design with `UPDLOCK`, but no range `EXCLUDE` constraint). **NoSQL (e.g. MongoDB, which the author has run in production):** a document per Dealership-day matching the `WorkshopSchedule` aggregate, updated with a version check, could also prevent double-booking. Not chosen: the data is relational (skills, bay capabilities, foreign keys catch bad codes), a booking writes appointment, idempotent request and outbox atomically, there is no database-level range-overlap guard, and its main strength, scale-out writes, is not needed at ~340 bookings/s |
| Data access | **EF Core 10 + Npgsql** | Versioned migrations, LINQ, unit of work via `DbContext`; the lock is the one raw SQL line | Dapper |
| Time | **NodaTime** | Local OpeningHours → UTC correctly on DST days; `IClock` makes time testable | `DateTime` + `TimeZoneInfo` |
| API contract | **OpenAPI** generated at build + **Scalar** UI + `.http` file | Mock client allowed by the brief; contract committed and drift-checked | Swashbuckle |
| Observability | **OpenTelemetry .NET** → OTLP; **Aspire Dashboard** locally | Open standard, vendor neutral; one container shows all three signals | Serilog + Seq, Prometheus + Grafana + Jaeger |
| Tests | **xUnit v3**, **Reqnroll** (Gherkin), **Testcontainers** PostgreSQL, `WebApplicationFactory` | Plain-language acceptance scenarios readable by non-developers; concurrency tests need real row locks | EF InMemory / SQLite (no row locks: concurrency tests would pass falsely) |
| Packaging | **Docker Compose** | `docker compose up`: API + PostgreSQL + Aspire Dashboard, migrated and seeded | Kubernetes (overkill for the exercise) |
| CI | **GitHub Actions** | Build, OpenAPI drift check, architecture, domain, integration and acceptance tests on every push | |


### Testing strategy: Behaviour-Driven Development for the business rules

The rules of a workshop booking (skills, bay capabilities, shifts, opening hours, time zones, many refusal reasons) are where the risk is, and they belong to the business. So acceptance tests follow **Behaviour-Driven Development**: every rule is a Gherkin scenario written in the ubiquitous language, e.g. *"Given technician Tom works from 08:00 to 12:00, When Anna books Major Service at 11:00, Then the booking is refused because no qualified technician is free"*.

- **Shared language:** a service manager can read, challenge and extend them; the same words appear in the domain code.
- **Executable specification:** Reqnroll runs each scenario through the real HTTP API and PostgreSQL (Testcontainers), including concurrency.
- **Definition of done:** 35 scenarios, tagged by requirement (`@R1`, `@R2`, `@R3`), approved before any code, red first, locked against edits by the AI agent.
- **Below them:** fast domain unit tests per scenario id, architecture tests for the layer rules, integration tests for telemetry.
---

## 5. Observability

Goal: during an incident, answer three questions. **Can customers book?** **Why are bookings refused?** **Where is it slow?** All signals use OpenTelemetry and are exported over OTLP. Business instruments live in `Scheduler.Application/Telemetry/SchedulerTelemetry.cs` and use only BCL `System.Diagnostics`, so the inner layers do not depend on OpenTelemetry; `Scheduler.Api` subscribes to them.

**Logs** (structured, with `trace_id`/`span_id`): one `Information` line per booking with outcome, reason, dealership id, service type id, appointment id, replay flag and duration; a `Warning` when the Dealership lock wait exceeds 100 ms. Ids only: no customer names, no VIN, no API key.

**Traces:** ASP.NET Core and Npgsql auto-instrumentation, plus spans `BookAppointment` (root, tags `dealership.id`, `booking.outcome`, `booking.reason`), `AcquireScheduleLock`, `LoadSchedulingContext`, `EvaluateAvailability`, `PersistAppointment`.

**Metrics** (meter `Scheduler`):

| Metric | Type | Tags | Question it answers |
| --- | --- | --- | --- |
| `scheduler.bookings` | Counter | `outcome` (booked/rejected/failed), `reason` | Refusal rate by reason: missing bays or missing skills? |
| `scheduler.booking.duration` | Histogram (ms) | `outcome` | p95 against the 300 ms target |
| `scheduler.lock.wait` | Histogram (ms) | – | Contention inside a Dealership; the signal to move to finer locks |
| `scheduler.idempotency.replays` | Counter | `result` (replayed/key_reused) | Are clients retrying, or misusing keys? |
| Built in | | | `http.server.request.duration`, .NET runtime, Npgsql |

`dealership_id` is never a metric tag (20,000+ values); per-Dealership questions go to logs and traces. An integration test asserts these metrics are emitted by a real booking and its retry.

**Health:** `/health/live` (process up), `/health/ready` (PostgreSQL reachable).

**Suggested alerts (assumed SLOs):**

| Alert | Threshold | First action |
| --- | --- | --- |
| p95 `scheduler.booking.duration` | > 300 ms for 10 min | Open the slowest traces: which span grew |
| HTTP 5xx rate | > 1% for 5 min | Error logs by `trace_id` |
| p95 `scheduler.lock.wait` | > 100 ms for 15 min | One Dealership's contention exceeds the assumption; consider finer locks |

No double-booking alert is needed: the lock makes it impossible in the booking path, the exclusion constraints back it up, and the concurrency scenarios prove it in CI.

---

## 6. GenAI in the design phase

**Tool:** Claude Code, used as a research and drafting partner for the business analysis and this design, and later as the implementing agent.

**Strategy: the AI goes fast, I make the decisions.**

| Step | What the AI did | What I decided |
| --- | --- | --- |
| 1. Anchor on the brief | Copied the brief verbatim | Everything must trace to the three core requirements; anything else is marked [Extension] |
| 2. Business before technology | Researched dealership workshops, manual-booking pain points and Keyloop's service products, with sources | Approved the business analysis before any technical discussion |
| 3. Ubiquitous language | Proposed a glossary | Made it the single vocabulary for docs, code, API, tests and prompts |
| 4. Scope | First draft was broad (cancel, reschedule, slot search, bay types) | Cut to the booking action only; the rest is listed as out of scope |
| 5. Correctness | Listed idempotency and duplicate-prevention options | Client-supplied Idempotency-Key instead of a natural key; one vehicle cannot have overlapping appointments; double-booking must be impossible at the database level |
| 6. Architecture | Drafted this design and compared eight race-protection mechanisms | Rejected the first proposal (exclusion constraints as the main mechanism) in favour of a pessimistic lock per Dealership, based on the contention analysis in section 3; required strict DDD and Clean Architecture |

**How the AI output was verified**
- **Traceability:** every requirement, rule and scenario points to a sentence of the brief or a named assumption (A1–A9, T1–T3). What could not be traced was cut or marked [Extension].
- **Sources for company facts:** statements about Keyloop products needed a link; inferences were written as hypotheses to ask about, not as facts.
- **Scenarios before code:** business rules became plain-language acceptance scenarios that I reviewed and approved before implementation, so the code is judged by tests I own.
- **Real database:** concurrency is tested on PostgreSQL, not on a fake, because "check, then insert" looks right and fails under a race.

**Lessons**
- AI is strongest at breadth (options, edge cases, domain research) and tends to over-design by default; keeping the scope is the human's job.
- A shared vocabulary is the cheapest way to keep an agent consistent across many sessions.
- AI comparisons can stay anchored to an early choice; asking it to re-argue from the business numbers changed the concurrency design.

---

## 7. Assumptions

The brief asks to document assumptions where it is unclear.

| # | Assumption | If wrong |
| --- | --- | --- |
| A1 | Timed-job model: an appointment holds a bay and a technician for exactly its ServiceWindow (no drop-off model) | Add drop-off slots and a daily planning step |
| A2 | "A user" is an online customer or a Service Advisor; both use the same API | No change to the logic |
| A3 | Customer and Vehicle already exist and are referenced by id; no personal data stored. Any valid API key is trusted (authentication only); restricting keys per Dealership is a security extension | Add customer lookup/creation; add a 403 check in the Api layer |
| A4 | One ServiceType per appointment; duration = its StandardDuration, independent of the vehicle model | Compute duration from several jobs and the model |
| A5 | "Qualified" = has all RequiredSkills (yes/no skills). Bays declare SupportedServiceTypes directly | Skill levels; a BayType layer when the service catalogue grows |
| A6 | Technician available = inside a Shift and no overlapping appointment; bay available = inside OpeningHours and no overlapping appointment. UTC storage, Dealership time zone for local rules | Add leave and bay maintenance as blocking intervals |
| A7 | When several pairs fit, the system picks one with BestFit; the user does not choose | Change the policy only |
| A8 | Book exactly at DesiredStartTime; no alternative-slot search, no holds, no overbooking | Add a slot search API |
| A9 | Master data (Dealership, bays, technicians, skills, shifts, service types, customers, vehicles) is seeded | Sync from the DMS through events |
| T0 | **The Dealership is the unit of contention and of scale.** A workshop is a building: ~10 bays, rarely more than 20, and bays, technicians and vehicles are never shared between Dealerships. Bookings per Dealership stay small; growth means **more Dealerships**. This is why bookings are serialised per Dealership and the system scales across Dealerships | Finer locks per bay/technician (signal: p95 lock wait > 100 ms) |
| T1 | One PostgreSQL primary carries the load for 20,000 Dealerships | Shard by `dealership_id` |
| T2 | Clients generate one `Idempotency-Key` per booking intent and retry within 24 h | Rely on the vehicle-overlap rule only; longer retention |
| T3 | Events are delivered at least once; consumers de-duplicate by event id | Broker with stronger guarantees |

**Out of scope, considered on purpose:** cancel, reschedule, check-in, no-show handling; slot search and holds; technician leave, bay maintenance, lunch breaks; several services per appointment; customer and master data management; reminders, repair orders, payments; events other than `AppointmentBooked`.

---

## 8. Build for the future

| Quality | In this implementation | When it needs to grow [Extension] |
| --- | --- | --- |
| **Scalability** | Stateless replicas; every row carries `dealership_id` | Shard PostgreSQL by `dealership_id` (no cross-Dealership transaction exists); PgBouncer; monthly partitions of `appointment` |
| **Performance** | One booking ≈ lock + one read of the day + one transaction; allocation in memory on a small set; indexes on resource + start time. Estimated lock hold ~10–20 ms, end-to-end ~20–50 ms | Cache master data per Dealership; push candidate filtering to SQL for very large workshops; measure with k6 first |
| **Reliability** | Per-Dealership lock, exclusion constraints, idempotency keys kept 24 h and purged in batches (the table stays small), transactional outbox, health checks | Multi-AZ PostgreSQL, outbox relay to a real broker, `lock_timeout` → 503 + `Retry-After` |
| **Maintainability** | Clean Architecture enforced by tests; pure domain with 31 unit tests; names from the ubiquitous language; AllocationPolicy is a strategy | More policies (PreserveScarceSkills, BalanceLoad) per Dealership without touching the rest |
| **Observability** | See section 5 | Outbox lag gauge once the relay exists |

### Load estimate (assumptions, the brief gives no numbers)

| | Main assumption | Growth target (×5) |
| --- | --- | --- |
| Dealerships | 20,000 (Keyloop publishes "20,000+ retailers") | 100,000 |
| Design bookings/second (burst × 1.3) | ~340 | ~1,700 |
| Concurrent requests in the service | ~17 | ~85 |
| Busy DB connections | ~8 | ~41 → shard + PgBouncer |
| Bookings per Dealership per hour (peak / burst) | ~9 / ~50 | unchanged |
| Lock wait | near zero | unchanged: contention grows with one Dealership's load, not with the number of Dealerships |

Method: Little's law (concurrent requests = arrival rate × latency), applied per level from bookings per day down to DB connections.

### Trade-offs accepted

| Decision | Gain | Cost |
| --- | --- | --- |
| Load the day into memory, decide in the domain | Fast pure tests, readable rules, easy to change policy | Not suited to hundreds of bays per Dealership; then filter candidates in SQL |
| Coarse lock per Dealership | Always correct, simple, no retries | Bookings of one Dealership queue for milliseconds |
| One service, one database | Local transactions, simple | No separate read model for reporting yet |
| Seeded master data | Booking depends on no other system | Copy can be stale; production needs sync from the DMS |
| OpeningHours as `jsonb` on `dealership` | One table and join fewer; a value object in DDD terms | Format validated in the domain, not the DB; holidays and lunch breaks need a richer structure |
| At-least-once events via outbox | No lost events, no two-phase commit | Consumers must de-duplicate |

### Production direction [Extension]

Bookings happen 24/7 (Keyloop reports 45% of online bookings outside business hours), so: rolling deploys with several replicas, expand → migrate → contract migrations run as a job before rollout, graceful shutdown that never cuts a booking transaction. Container image → Kubernetes (readiness on `/health/ready`, HPA on latency), managed PostgreSQL (e.g. Amazon RDS/Aurora), infrastructure as code (Terraform), OAuth2 client credentials at an API gateway instead of static API keys.
