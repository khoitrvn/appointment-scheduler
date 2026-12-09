# Unified Service Scheduler: video walkthrough

| # | Part | Time |
| --- | --- | --- |
| 1 | Introduction and the problem | 0:00 – 1:15 |
| 2 | Design and implementation highlights | 1:15 – 4:15 |
| 3 | AI collaboration story | 4:15 – 5:45 |
| 4 | Live demo | 5:45 – 8:30 |
| 5 | What I learned and challenges I faced | 8:30 – 9:45 |

Details behind every slide: [README](../README.md) · [System Design Document](design/system-design.md)

---

## 1. Introduction and the problem · 0:00 – 1:15

> **Goal:** who I am, why this problem matters to a dealership, what "done" means (R1–R3). Open: [Design doc](design/system-design.md)

**Me:** Khoi Tran, backend engineer, 6+ years in .NET. **Scenario A: Unified Service Scheduler**, backend (REST API + PostgreSQL).

**Why it matters to a dealership**
- Aftersales is where the profit is: about **49% of gross profit from 12% of revenue** ([Keyloop](https://keyloop.com/blog/industry-insights/vehicle-service-and-workshop-scheduling-tools-for-every-dealer)). A workshop sells technician hours, and an idle bay hour is lost for good.
- Booked by phone or spreadsheet, nobody can be sure a slot really has a free bay **and** a technician with the right skill: double bookings, an EV job given to a technician without EV certification.
- Customers book online, **45% of them outside business hours** ([Keyloop](https://keyloop.com/blog/industry-insights/how-to-reduce-workshop-no-shows-and-improve-service-scheduling-efficiency-at-your-dealership)); dealers' top complaint about online booking is **no live workshop availability** ([Keyloop webinar](https://keyloop.com/blog/retailers/keyloop-transforming-aftersales-service-booking-webinar-summary)).

**The promise: every confirmed appointment is one the workshop can keep.**

| R1 Request | R2 Real-time availability | R3 Confirmed record |
| --- | --- | --- |
| Vehicle, service type, dealership, desired time | A bay that supports the service **and** a technician with every required skill, both free for the **whole** duration | Appointment stored with customer, vehicle, technician and bay |

**What makes it hard:** two resources must be free at once · many people booking the same slot at the same moment · time (durations, opening hours, shifts, the dealership's time zone and DST).
**Scope:** the booking action, done properly. Cancel, reschedule, slot search: considered, left out on purpose.

---

## 2. Design and implementation highlights · 1:15 – 4:15

> **Goal:** show judgement: the architecture, why SQL, how double-booking is prevented and why, how it scales. Open: [Design §1 architecture](design/system-design.md#1-architecture) · [Design §3 data flow](design/system-design.md#3-data-flow)

```mermaid
flowchart LR
  C["Client (mocked)"] --> API["Api"] --> APP["Application<br/>lock + idempotency"] --> DOM["Domain<br/>WorkshopSchedule, BestFit"]
  INF["Infrastructure"] -. ports .-> APP
  INF --> DB[("PostgreSQL")]
```

- **Clean Architecture + DDD:** all booking rules in a pure C# aggregate; only Infrastructure knows SQL; enforced by architecture tests.
- **SQL, not NoSQL:** relational data (skills, bay capabilities) and one transaction for appointment + idempotency + outbox; PostgreSQL `EXCLUDE` on time ranges as a database-level guard. ~340 bookings/s fits one node, so NoSQL's scale-out buys nothing here.
- **Double-booking:** 20,000 dealerships = 20,000 small, independent contention scopes ("not a ticket sale") → **lock the dealership row**, then load and decide. Exclusion constraints are the safety net.
- **Reliability:** Idempotency-Key checked under the same lock, Stripe-style (generic per operation, kept 24 h, purged by a background job); `AppointmentBooked` written to an outbox in the same transaction.
- **Observability:** spans per booking step; metrics by refusal reason and lock wait; no personal data in logs.
- **Future:** sized for 20,000 dealerships on one PostgreSQL; shard by dealership for 100,000.

---

## 3. AI collaboration story · 4:15 – 5:45

> **Goal:** I directed the AI and verified it; correctness was defined by me and enforced by gates it cannot bypass.

| I decided | The agent (Claude Code) did |
| --- | --- |
| Scope, assumptions, vocabulary | Domain research, drafts, options |
| Concurrency design (lock per dealership) | Compared eight mechanisms |
| Acceptance scenarios, approved before code | Implemented layer by layer |

- **Guardrails the agent cannot change:** locked scenarios and architecture tests, a Stop hook that blocks a red build, CI on every push.
- **Corrected:** over-designed scope, exclusion constraints as the main mechanism, a hardcoded "closed on Sunday", an idempotency table tied to booking that kept keys forever.
- Full story: [README: AI Collaboration Narrative](../README.md#ai-collaboration-narrative)

---

## 4. Live demo · 5:45 – 8:30

> **Goal:** R1 + R2 + R3 visible on screen, clear refusals, telemetry, concurrency proven by tests.

```bash
docker compose up --build -d     # API + PostgreSQL + Aspire Dashboard, seeded
```

**Before we book: the demo workshop** (seeded by `docker compose up`, dealership *Riverside Motors*, Europe/London)

| Service type | Takes | Needs skill | Bays that support it | Technicians with the skill |
| --- | --- | --- | --- | --- |
| Periodic Service | 90 min | GENERAL | Bay 1, Bay 2 (EV) | Tom, Eva |
| EV Battery Check | 60 min | EV_HV | **Bay 2 (EV) only** | **Eva only** |

Opening hours: Mon–Fri 08:00–17:00 · Sat 08:00–13:00 · Sun closed. Tom and Eva work 08:00–17:00 every day. One customer with one vehicle (VIN `…000001`). No appointments yet.

```mermaid
flowchart LR
  EV["EV Battery Check<br/>60 min, needs EV_HV"] -->|bay must support it| B2["Bay 2 (EV)"]
  EV -->|technician must have EV_HV| E["Eva"]
  EV -.-x|not supported| B1["Bay 1"]
  EV -.-x|no EV_HV| T["Tom"]
```

The same facts straight from the database: `cat docs/demo.sql | docker compose exec -T postgres psql -U scheduler -d scheduler` (first three result sets).

1. **Book** an EV Battery Check → 201, **Bay 2 (EV) + Eva** (R1, R2, R3); `GET` it back; `docs/demo.sql` shows the one stored row in plain names.
2. **Retry** with the same key → same appointment; reuse the key for another booking → 422.
3. **Refusals with a reason:** vehicle already booked (409), does not fit before closing (422), no API key (401).
4. **Telemetry:** the booking trace and the refusal-reason metric in the Aspire Dashboard.
5. **Concurrency proof:** 35 acceptance scenarios green, incl. ten customers racing for one slot.

Step-by-step requests: see *Demo steps* at the end of this file.

---

## 5. What I learned and challenges I faced · 8:30 – 9:45

> **Goal:** honest challenges, what I learned, what I would do next.

**Challenges**
- **Preventing double-booking.** The AI's first answer was database constraints as the mechanism. The business numbers (≈10 bays per dealership, 20,000 independent scopes) said "not a ticket sale" → a lock per dealership: the simplest mechanism that is always correct, with a metric that says when to change it.
- **Trusting code I did not type.** I defined "correct" first, as scenarios I approved, and made the agent unable to weaken them.

**Achievement:** a production-shaped core, not a demo: race-safe, idempotent with a bounded key store (24 h + cleanup job, migrated without losing data), observable, 35 scenarios green in CI.

**What I learned**
- With an AI agent my job moves from writing code to **defining correctness and building the gates**.
- **Start from the business numbers, then pick the technology:** the simplest design that is provably correct beats a clever one.
- **Working code is not finished code:** the idempotency table passed every test, but reviewing it against a proven model (Stripe) showed unbounded growth and a booking-only design. Ask "what happens in a year?" of every table.

**Next:** outbox relay to a broker · per-dealership API keys · k6 load test · cancel/reschedule on the same aggregate.

Thank you.

---

### Demo steps (requests and expected results)

Start the stack ([README: Run](../README.md#run)), open Scalar at http://localhost:8080/scalar and use header `X-Api-Key: dev-api-key`. Pick a **future Monday within 60 days** (technician shifts are seeded for 60 days); times below are dealership local time (Europe/London, `+00:00` in winter). Give every booking a new UUID as `Idempotency-Key`.

Demo data: *Bay 1* does Periodic Service; *Bay 2 (EV)* does Periodic Service and EV Battery Check. *Tom* has skill GENERAL; *Eva* has GENERAL and EV_HV. Periodic Service takes 90 minutes, EV Battery Check 60.

| # | Step | Request | Expected |
| --- | --- | --- | --- |
| 1 | System is up | `GET /health/ready` | 200 |
| 2 | **Book (R1 + R2 + R3)** | `POST …/appointments` EV Battery Check (`…0001-000000000002`), vehicle `…0003-000000000001`, Monday 09:00, key K1 | 201 + `Location`; window 09:00–10:00, **Bay 2 (EV)**, **Eva**: the only pair able to do it |
| 3 | Read it back (R3) | `GET` the `Location` URL, then run `docs/demo.sql` | Same appointment; last result set: one row, Mon 09:00–10:00, EV_BATTERY_CHECK, Bay 2 (EV), Eva, the vehicle's VIN |
| 4 | Safe retry | Repeat step 2 with K1 | 201, same id, `Idempotent-Replayed: true` |
| 5 | Key reused for another booking | Change the service type, keep K1 | 422 `IDEMPOTENCY_KEY_REUSED` |
| 6 | Vehicle already booked | Periodic Service, same vehicle, Monday 09:30, new key | 409 `VEHICLE_ALREADY_BOOKED` |
| 7 | Whole duration must fit | Periodic Service, a Saturday 12:00 (closes 13:00), new key | 422 `OUTSIDE_OPENING_HOURS` |
| 8 | Not authenticated | Any request without `X-Api-Key` | 401 |
| 9 | Observability | Aspire Dashboard http://localhost:18888 | Trace of step 2 with lock / load / evaluate / persist spans; `scheduler.bookings` by `reason` |
| 9b | Refusals saved nothing | Run `docs/demo.sql` again | Still exactly one appointment |
| 10 | Correct under concurrency | `dotnet test --project tests/Scheduler.AcceptanceTests` | 35 scenarios green, incl. "ten customers race for the last free slot": exactly one wins |

Refusals are RFC 9457 Problem Details with a machine-readable `reason`. **422** = the request can never succeed as sent; **409** = valid, but clashes with the current schedule (try another time).
