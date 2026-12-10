# Unified Service Scheduler

Scenario A · backend: REST API + PostgreSQL, .NET 10 · [README](../README.md) · [System Design Document](design/system-design.md)

## 1. The brief and the problem

**Goal:** start from the brief, add what I learned about Keyloop's dealers, and show the assumptions that follow.

**The brief** (Scenario A, verbatim)

> **Task:** Build an Appointment Scheduler application to replace manual booking systems.
> 1. **Resource Constrained Booking:** Allow a user to request a service appointment for a specific vehicle, service type, and dealership at a desired time.
> 2. **Real-Time Availability Check:** Before confirming, check for the availability of both a ServiceBay and a qualified Technician for the entire service duration.
> 3. **Confirmed Appointment Record:** Upon success, create a persistent Appointment record associating the customer, vehicle, technician, and service bay.

**What I learned about Keyloop's dealers**

- **20,000+ retailers** use Keyloop ([Keyloop](https://keyloop.com/about-us)).
- Aftersales ≈ **49% of gross profit from 12% of revenue** ([Keyloop](https://keyloop.com/blog/industry-insights/vehicle-service-and-workshop-scheduling-tools-for-every-dealer)): a broken promise costs real money.
- **45% of online bookings happen outside business hours**; dealers' top complaint is **no live availability** ([Keyloop](https://keyloop.com/blog/industry-insights/how-to-reduce-workshop-no-shows-and-improve-service-scheduling-efficiency-at-your-dealership), [webinar](https://keyloop.com/blog/retailers/keyloop-transforming-aftersales-service-booking-webinar-summary)): self-service, real time, several people on the same slot at once.

> [!IMPORTANT]
> **The key assumption: dealerships multiply, workshops don't grow.** A dealership is a physical building: ~10 bays, maybe 20 one day, never 1,000. So bookings per dealership stay small (a few dozen a day, ~9 an hour at peak). What grows is the **number of dealerships**: 20,000 today, 100,000 as the target.
> → Serialise bookings **inside** one dealership (simple, always correct); scale **across** dealerships (no booking ever touches two).

```mermaid
flowchart LR
  subgraph D1["One dealership: a physical workshop, ~10 bays, grows slowly"]
    direction LR
    A(["Appointment"]) -->|for| V["Vehicle"] -->|owned by| C["Customer"]
    A -->|of| ST["Service type<br/>fixed duration"] -->|requires| SK["Skill"]
    A -->|in| B["Service bay"] -->|supports| ST
    A -->|by| T["Technician"] -->|has| SK
    T -->|works| SH["Shift"]
    B -.->|open within| OH["Opening hours"]
  end
  D1 ~~~ D2["Dealership 2"] ~~~ D3["Dealership 3"] ~~~ DN["… 20,000 today<br/>→ 100,000"]
```

**So I assumed** (full list: [Design §7 Assumptions](design/system-design.md#7-assumptions))

| The brief says | I assumed |
| --- | --- |
| "a user" | An online customer or a service advisor, through the same API |
| "qualified Technician" | Has **every** skill the service type requires |
| "entire service duration" | Fixed duration per service type; the whole window must sit inside opening hours and the technician's shift |
| "customer … vehicle" | Already exist in the DMS, referenced by id; no personal data stored |
| "at a desired time" | Book exactly then, or refuse with a reason; no slot search |

**Promise: every confirmed appointment is one the workshop can keep.**

- [x] **R1** Request: vehicle, service type, dealership, desired time
- [x] **R2** A bay that supports the service and a qualified technician, both free for the **whole** duration
- [x] **R3** Appointment stored with customer, vehicle, technician and bay
- [ ] Considered, left out on purpose: cancel, reschedule, slot search, holds

## 2. Design

**Goal:** the simplest design that is provably correct, and how it grows.

### 2.1 The Scheduler Service

One .NET 10 service that owns the booking. **Stateless:** all state lives in PostgreSQL, so any instance can serve any request and instances can be added or replaced freely. **Layered inside** (Clean Architecture + DDD): every booking rule in one pure domain aggregate, checked by architecture tests. **Safe to call again** (Idempotency-Key), **tells other systems** (`AppointmentBooked` in an outbox, same transaction) and **observable** (OpenTelemetry traces and metrics).

```mermaid
flowchart LR
  C["Booking app / advisor<br/>(mocked: Scalar, .http, cURL)"] -->|"REST + API key<br/>+ Idempotency-Key"| SS
  subgraph SS["Scheduler Service · stateless, N instances"]
    direction TB
    API["Api<br/>validate, auth"] --> APP["Application<br/>lock + idempotency"] --> DOM["Domain<br/>WorkshopSchedule<br/>AllocationPolicy"]
    INF["Infrastructure<br/>SQL, lock"] -.->|ports| APP
  end
  SS --> DB[("PostgreSQL<br/>all state")]
  SS -.->|OpenTelemetry| OBS["Aspire Dashboard"]
  DB -.->|"outbox: AppointmentBooked"| BR["Broker (later)"]
```

**Value:** rules are easy to test and change; the service scales by adding instances.

### 2.2 No double-booking

Two customers, one slot. The dealership lock makes the second one see the first; `EXCLUDE` constraints in PostgreSQL are the safety net.

```mermaid
sequenceDiagram
  participant A as Customer A
  participant B as Customer B
  participant S as Scheduler Service
  participant DB as PostgreSQL
  A->>S: Book 09:00
  B->>S: Book 09:00, same moment
  S->>DB: A locks the dealership
  S->>DB: B asks for the lock
  Note over S,DB: B waits a few ms
  S->>DB: A loads the day, decides, saves, commits
  S-->>A: 201 Bay 2 + Eva
  S->>DB: B gets the lock, loads the day, sees A's booking
  S-->>B: 409 no free bay
```

**Value:** every confirmed appointment is one the workshop can keep, even under a rush.

### 2.3 Scale out across dealerships

Add Scheduler Service instances; one PostgreSQL carries 20,000 dealerships; shard by dealership for 100,000.

```mermaid
flowchart LR
  C["Clients"] --> LB["Load balancer"]
  LB --> I1["Scheduler Service"] & I2["Scheduler Service"] & IN["Scheduler Service × N<br/>stateless"]
  I1 & I2 & IN --> PB["PgBouncer<br/>(later)"]
  PB --> S1[("Shard 1<br/>dealerships 1…k")] & S2[("Shard 2")] & SN[("Shard N<br/>(later)")]
```

Where this design hits its limits, and the fix for each:

```mermaid
%%{init: {"flowchart": {"wrappingWidth": 420}}}%%
flowchart TB
  T["<b>Today</b>: 20,000 dealerships, ~340 bookings/s at peak<br/>stateless Scheduler Service instances + one PostgreSQL"]
  T -->|"more dealerships: the growth we expect"| L1["<b>Limit 1 · tens of Scheduler Service instances</b><br/>each opens its own connection pool, PostgreSQL runs out of connections<br/>→ PgBouncer; run the cleanup job once, not on every instance"]
  L1 --> L2["<b>Limit 2 · ~100,000 dealerships, ~1,700 bookings/s</b><br/>one primary is the ceiling<br/>→ shard by dealership_id; read replicas for GET; monthly partitions"]
  T -.->|"bigger dealership: unlikely, workshops are buildings"| L3["<b>Limit 3 · one very busy dealership</b><br/>bookings queue on its lock; signal: p95 lock wait > 100 ms<br/>→ lock per bay/technician, then optimistic"]
  L3 -.-> L4["<b>Limit 4 · hundreds of bays</b><br/>loading the whole day gets slow<br/>→ filter candidates in SQL"]
```

**Value:** growth in dealerships, the growth we expect, needs no redesign.

### 2.4 Use every workshop hour

A business choice, not just code: a technician hour is what the workshop sells, and a 30-minute gap nobody can book is revenue lost. When several pairs fit, an AllocationPolicy picks one. **Planned from day one as a dealer setting:** `dealership.allocation_policy` (default `BestFit`) is read on every booking, so a new policy is one new class, no schema or API change.

```mermaid
%%{init: {"flowchart": {"wrappingWidth": 420}}}%%
flowchart LR
  WS["WorkshopSchedule<br/>finds every free, qualified<br/>bay + technician pair"] --> P{{"AllocationPolicy<br/>dealer setting<br/>dealership.allocation_policy"}}
  P --> BF["<b>BestFit</b> · built, default<br/>Goal: sell every hour<br/>Picks the pair whose free time<br/>the job fills most exactly<br/>Ties: the less versatile bay,<br/>the less busy technician"]
  P -.-> PS["<b>PreserveScarceSkills</b> · later<br/>Goal: never run out of rare skills<br/>Gives a routine job to the technician<br/>with the fewest skills, keeps EV<br/>technicians free for EV jobs<br/>For: dealers short of EV staff"]
  P -.-> BL["<b>BalanceLoad</b> · later<br/>Goal: fair, sustainable workload<br/>Gives the job to the technician<br/>with the least work that day<br/>For: dealers with overtime or<br/>burnout problems"]
```

```mermaid
gantt
  title S-12 Engine Diagnostics, 60 min at 10.00
  dateFormat HH:mm
  axisFormat %H:%M
  section Yara
  Shift 10.00-11.00 filled exactly, BestFit picks Yara :active, y, 10:00, 11:00
  section Xavier
  Shift 10.00-11.30 kept free, still fits a 90 min Periodic Service :done, x, 10:00, 11:30
```

**Value:** more bookable hours from the same workshop, and room to serve different dealers' priorities.

Why each choice, what was deferred, and the scale limits: [Design at a glance](design/system-design.md#design-at-a-glance) · [Architecture](design/system-design.md#1-architecture) · [Data flow](design/system-design.md#3-data-flow) · [Technologies](design/system-design.md#4-technologies)

## 3. AI collaboration

**Goal:** I directed the AI and verified it; it could not move the goalposts. Full story: [README: AI Collaboration Narrative](../README.md#ai-collaboration-narrative)

```mermaid
flowchart LR
  ME["I define<br/>brief → scope → 35 scenarios<br/>(locked)"] --> AG["Agent implements<br/>one layer per step"]
  AG --> G{"Gates<br/>architecture tests<br/>Stop hook · CI"}
  G -->|red| AG
  G -->|green| R["I review<br/>against the brief"]
  R -->|correct| AG
  R -->|accept| M["main"]
```

- **Strategy:** anchor everything to the brief's three requirements; business analysis before technology; small steps I approve.
- **Verification:** 35 scenarios approved before any code; the agent cannot edit them, the architecture tests or CI; real PostgreSQL for concurrency.
- **Where I corrected it:** over-design · the concurrency mechanism · hidden assumptions · the idempotency table · test gaps.

## 4. Live demo

**Goal:** an overview of all 35 acceptance scenarios, then a few run by hand: one for the core requirements, the others for what makes the design strong.

Build, run and test: [README](../README.md#build-run-and-test). Scalar http://localhost:8080/scalar (API key prefilled) · Aspire http://localhost:18888 · database view: `cat docs/demo.sql | docker compose exec -T postgres psql -U scheduler -d scheduler`

> [!TIP]
> **Why Behaviour-Driven Development (BDD) for acceptance tests.** Workshop booking is business-heavy: skills, bay capabilities, shifts, opening hours, time zones, many ways to refuse. So the acceptance tests are written as **Gherkin scenarios in the business's own words**: a service manager can read and challenge them, and the same text runs as an automated test (Reqnroll) through the real API and PostgreSQL. I approved them **before any code**: they are the shared definition of done for me, the business and the AI agent, which is not allowed to edit them.

```gherkin
Scenario: S-9 A technician whose shift ends during the service cannot take it
  Given the service "Major Service" takes 120 minutes
  And bay "Bay 1" can do "Major Service"
  And technician "Tom" works from 08:00 to 12:00
  When Anna books "Major Service" at 11:00
  Then the booking is refused because no qualified technician is free
  And the dealership has 0 appointments
```

**35 acceptance scenarios**, approved before any code, all automated:

| Feature | Scenarios | Edge cases |
| --- | --- | --- |
| [Book an appointment](../tests/Scheduler.AcceptanceTests/Features/01-book-an-appointment.feature) | 6 | Event emitted; back-to-back bookings may touch; look-up |
| [Refused bookings](../tests/Scheduler.AcceptanceTests/Features/02-refused-bookings.feature) | 10 | Whole duration; a one-minute overlap; shift ends mid-service; every required skill; before opening, after closing |
| [Invalid requests](../tests/Scheduler.AcceptanceTests/Features/03-invalid-requests.feature) | 8 | In the past; unknown service, customer, vehicle; vehicle of another dealership; missing or unknown API key |
| [Best technician](../tests/Scheduler.AcceptanceTests/Features/04-choose-the-best-technician.feature) | 1 | BestFit fills free time exactly |
| [Local time](../tests/Scheduler.AcceptanceTests/Features/05-local-time.feature) | 2 | Clocks go forward (DST) |
| [Safe retries](../tests/Scheduler.AcceptanceTests/Features/06-safe-retries.feature) | 2 | Retry after the slot is full; key reused |
| [Simultaneous bookings](../tests/Scheduler.AcceptanceTests/Features/07-simultaneous-bookings.feature) | 4 | Ten customers race for one slot; same car twice at once; same request at once; other dealerships never block |
| [Opening days](../tests/Scheduler.AcceptanceTests/Features/08-opening-days.feature) | 2 | Closed days come only from configuration |

**Before we book: the seeded workshop** (Riverside Motors, Europe/London)

| Service type | Takes | Needs skill | Bays | Technicians |
| --- | --- | --- | --- | --- |
| Periodic Service | 90 min | GENERAL | Bay 1, Bay 2 (EV) | Tom, Eva |
| EV Battery Check | 60 min | EV_HV | **Bay 2 (EV) only** | **Eva only** |

Open Mon–Fri 08:00–17:00 · Sat 08:00–13:00 · Sun closed. Tom and Eva work 08:00–17:00 daily. One customer (id only, no personal data) with one vehicle, VIN `…000001`. No appointments yet.

```mermaid
flowchart LR
  EV["EV Battery Check<br/>needs EV_HV"] --> B2["Bay 2 (EV)"]
  EV --> E["Eva"]
  EV -.-x|not supported| B1["Bay 1"]
  EV -.-x|no EV_HV| T["Tom"]
```

Use a future Monday within 60 days and a new `Idempotency-Key` per booking unless stated. Ids: Periodic Service `…0001-000000000001`, EV Battery Check `…0001-000000000002`, customer `…0002-000000000001`, vehicle `…0003-000000000001`.

**Case 1 · Core requirements (R1, R2, R3): S-1, S-4**
- Book an EV Battery Check, Monday 09:00, key K1 → **201, Bay 2 (EV) + Eva**: the only pair able to do it.
- `GET` the `Location` URL, run `demo.sql` → one stored row, in names.

**Case 2 · Safe retries: S-7, S-16**
- Send the same request again with K1 → same appointment, `Idempotent-Replayed: true`: a double click never books twice.
- Reuse K1 for a Periodic Service → 422 `IDEMPOTENCY_KEY_REUSED`.

**Case 3 · Edge case, the whole service must fit: S-8**

```mermaid
gantt
  title Saturday: Periodic Service (90 min) requested at 12.00
  dateFormat HH:mm
  axisFormat %H:%M
  section Workshop
  Open until 13.00 :done, o, 08:00, 13:00
  section Request
  12.00 to 13.30 runs past closing so 422 :crit, r, 12:00, 13:30
```

- Periodic Service (90 min), Saturday 12:00, closing at 13:00 → 422 `OUTSIDE_OPENING_HOURS`.
- Run `demo.sql` again → still one row: a refusal saves nothing.

**Case 4 · Concurrency, which no one can click: S-6**
- `dotnet test --project tests/Scheduler.AcceptanceTests --output Detailed` → 35 passed, listed by name; "Ten customers race for the last free slot": exactly one wins. S-12 proves BestFit.
- Aspire: the trace of case 1 and `scheduler.bookings` by refusal `reason`.

## 5. Challenges and learnings

**Goal:** honest challenges, and what I take away.

**Challenges**

1. **Double-booking:** the agent proposed database constraints; the business numbers said "not a ticket sale".

```mermaid
flowchart LR
  AI["Agent: exclusion constraints<br/>as the mechanism"] --> N["Business numbers<br/>~10 bays, ~9 bookings/hour<br/>per dealership"]
  N --> L["Lock per dealership<br/>constraints as safety net"]
  L --> M{"p95 lock wait<br/>> 100 ms?"}
  M -->|no| L
  M -->|yes| F["Finer locks"]
```

2. **Trusting code I did not type:** I defined "correct" first, as scenarios I approved and the agent cannot weaken (loop in part 3).

**Achievement:** a production-shaped core, not a demo: race-safe, idempotent with a bounded key store, observable, 35 scenarios green in CI.

**Learnings**
- With an AI agent, my job is to **define correctness and build the gates**.
- **Business numbers first, then technology.**
- **Working code is not finished code:** ask "what happens in a year?" of every table.

```mermaid
flowchart LR
  subgraph BEFORE["Before: the agent's version, all tests green"]
    direction TB
    R1["idempotency_record<br/>foreign key to appointment<br/>booking only"] --> G1["keys kept forever<br/>table grows without limit"]
  end
  subgraph AFTER["After: my review against Stripe's model"]
    direction TB
    R2["idempotent_request<br/>operation + resource_id<br/>any write API"] --> G2["expires_at = created + 24 h"] --> J["cleanup job<br/>hourly, batches of 1,000"]
  end
  BEFORE -->|"what happens in a year?"| AFTER
```


## 6. Recap

**Goal:** what this submission shows, grouped by the brief's evaluation criteria.

**Problem solving and design**
- [x] Started from the brief, researched Keyloop's dealers, wrote every assumption down (part 1)
- [x] Found where the load really grows: more dealerships, not bigger workshops (part 1)
- [x] Simplest design that is provably correct: a lock per dealership, constraints as a safety net (parts 2, 5)
- [x] Business-driven allocation: BestFit saves workshop hours, planned as a per-dealership setting (part 2)
- [x] Scale path from 5 instances to 100,000 dealerships, with honest limits (part 2)

**Technical execution**
- [x] R1, R2, R3 working end to end (case 1)
- [x] No double-booking under concurrency, proven on real PostgreSQL (case 4)
- [x] Safe retries with Stripe-style idempotency (case 2)
- [x] Edge cases: whole duration, one-minute overlap, DST, shifts, closed days (case 3, 35 scenarios)
- [x] Behaviour-Driven Development: 35 Gherkin scenarios in business language, executable, approved before code (part 4)
- [x] Observable: traces and metrics by refusal reason (case 4)

**AI engineering and verification**
- [x] Correctness defined by me, as 35 scenarios approved before any code (part 3)
- [x] Gates the agent cannot change: locked tests, Stop hook, CI (part 3)
- [x] Owned the output: corrected scope, concurrency, hidden assumptions, idempotency (parts 3, 5)

**Communication**
- [x] One vocabulary across brief, docs, code and tests; plain-language scenarios anyone can read
- [x] Every decision traceable: [README](../README.md) · [System Design Document](design/system-design.md)
