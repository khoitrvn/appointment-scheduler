# Unified Service Scheduler

Scenario A · backend: REST API + PostgreSQL, .NET 10 · [README](../README.md) · [System Design Document](design/system-design.md)

## 1. The problem

**Goal:** why it matters to a dealership, and what "done" means.

- Aftersales brings about **49% of gross profit from 12% of revenue** ([Keyloop](https://keyloop.com/blog/industry-insights/vehicle-service-and-workshop-scheduling-tools-for-every-dealer)); an idle bay hour is lost for good.
- Booking by phone or spreadsheet cannot guarantee a free bay **and** a qualified technician: double bookings, EV jobs given to uncertified technicians.
- **45% of online bookings happen outside business hours** ([Keyloop](https://keyloop.com/blog/industry-insights/how-to-reduce-workshop-no-shows-and-improve-service-scheduling-efficiency-at-your-dealership)); dealers' top complaint is **no live availability** ([Keyloop](https://keyloop.com/blog/retailers/keyloop-transforming-aftersales-service-booking-webinar-summary)).

**Promise: every confirmed appointment is one the workshop can keep.**

- [x] **R1** Request: vehicle, service type, dealership, desired time
- [x] **R2** A bay that supports the service and a technician with every required skill, both free for the **whole** duration
- [x] **R3** Appointment stored with customer, vehicle, technician and bay
- [ ] Considered, left out on purpose: cancel, reschedule, slot search, holds

## 2. Design

**Goal:** the simplest design that is provably correct.

```mermaid
flowchart LR
  C["Client (mocked)"] --> API["Api"] --> APP["Application<br/>lock + idempotency"] --> DOM["Domain<br/>WorkshopSchedule, BestFit"]
  INF["Infrastructure"] -. ports .-> APP
  INF --> DB[("PostgreSQL")]
```

- [x] Clean Architecture + DDD: every booking rule in one pure aggregate, layers enforced by tests
- [x] SQL, not NoSQL: relational data, one transaction for appointment + idempotency + outbox
- [x] No double-booking: lock the dealership row, then decide; `EXCLUDE` constraints as the safety net
- [x] Safe retries: Idempotency-Key, Stripe-style (kept 24 h, cleanup job)
- [x] `AppointmentBooked` written to an outbox in the same transaction
- [x] Observability: a trace per booking, metrics by refusal reason and lock wait, no personal data
- [x] Sized for 20,000 dealerships on one PostgreSQL
- [ ] Later: outbox relay to a broker · per-dealership API keys · shard by dealership for 100,000 · k6 load test

## 3. AI collaboration

**Goal:** I directed the AI and verified it; it could not move the goalposts.

| I decided | The agent (Claude Code) did |
| --- | --- |
| Scope, assumptions, vocabulary | Domain research, drafts, options |
| Concurrency design | Compared eight mechanisms |
| Acceptance scenarios, approved before code | Implemented layer by layer |

- [x] Gates it cannot change: locked scenarios and architecture tests, a hook that blocks a red build, CI on every push
- [x] Corrected: over-designed scope · constraints as the main concurrency mechanism · a hardcoded "closed on Sunday" · an idempotency table tied to booking that kept keys forever

Full story: [README: AI Collaboration Narrative](../README.md#ai-collaboration-narrative)

## 4. Live demo

**Goal:** R1–R3 on screen, clear refusals that save nothing, telemetry, concurrency proven by tests.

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

`docker compose up --build -d` · Scalar http://localhost:8080/scalar (API key prefilled) · Aspire http://localhost:18888 · database view: `cat docs/demo.sql | docker compose exec -T postgres psql -U scheduler -d scheduler`

Use a future Monday within 60 days and a new `Idempotency-Key` per booking unless stated. Ids: Periodic Service `…0001-000000000001`, EV Battery Check `…0001-000000000002`, customer `…0002-000000000001`, vehicle `…0003-000000000001`.

| # | Do | Expect | Shows |
| --- | --- | --- | --- |
| 1 | `GET /health/ready` | 200 | One command runs everything |
| 2 | Book EV Battery Check, Mon 09:00, key K1 | 201, **Bay 2 (EV) + Eva** | R1, R2, R3 |
| 3 | `GET` the `Location` URL, run `demo.sql` | One row, in names | R3 stored |
| 4 | Repeat step 2 with K1 | Same id, `Idempotent-Replayed: true` | Safe retry |
| 5 | K1 with Periodic Service | 422 `IDEMPOTENCY_KEY_REUSED` | Key misuse caught |
| 6 | Periodic Service, same vehicle, Mon 09:30 | 409 `VEHICLE_ALREADY_BOOKED` | A vehicle is never double-booked |
| 7 | Periodic Service, Sat 12:00 | 422 `OUTSIDE_OPENING_HOURS` | The whole duration must fit |
| 8 | Any request without `X-Api-Key` | 401 | Authentication |
| 9 | Run `demo.sql` again | Still one row | Refusals save nothing |
| 10 | Aspire Dashboard | Trace of step 2; `scheduler.bookings` by `reason` | Observability |
| 11 | `dotnet test --project tests/Scheduler.AcceptanceTests` | 35 scenarios green | Ten customers race for one slot, exactly one wins |

422 = can never succeed as sent · 409 = valid, but clashes with the schedule.

## 5. Challenges and learnings

**Goal:** honest challenges, and what I take away.

**Challenges**
- **Double-booking:** the AI proposed database constraints. The business numbers (≈10 bays per dealership, 20,000 independent dealerships, "not a ticket sale") led to a lock per dealership, plus a metric that says when to change it.
- **Trusting code I did not type:** I defined "correct" first, as scenarios I approved and the agent cannot weaken.

**Achievement:** a production-shaped core, not a demo: race-safe, idempotent with a bounded key store, observable, 35 scenarios green in CI.

**Learnings**
- With an AI agent, my job is to **define correctness and build the gates**.
- **Business numbers first, then technology.**
- **Working code is not finished code:** the idempotency table passed every test, yet grew forever. Ask "what happens in a year?"

Thank you.
