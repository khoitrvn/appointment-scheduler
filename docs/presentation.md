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

**Goal:** the simplest design that is provably correct, and how it grows.

- [Design at a glance](design/system-design.md#design-at-a-glance): what was built and why it helps, what was considered and deferred, how it scales from 5 instances to 100,000 dealerships
- [Architecture](design/system-design.md#1-architecture) · [Data flow, with the lock](design/system-design.md#3-data-flow) · [Technology choices](design/system-design.md#4-technologies)

## 3. AI collaboration

**Goal:** I directed the AI and verified it; it could not move the goalposts. Full story: [README: AI Collaboration Narrative](../README.md#ai-collaboration-narrative)

- **Strategy:** anchor everything to the brief's three requirements; business analysis before technology; small steps I approve.
- **Verification:** 35 scenarios approved before any code; the agent cannot edit them, the architecture tests or CI; real PostgreSQL for concurrency.
- **Where I corrected it:** over-design · the concurrency mechanism · hidden assumptions · the idempotency table · test gaps.

## 4. Live demo

**Goal:** show that every confirmed appointment is one the workshop can keep. Each step below is one approved acceptance scenario, run by hand; at the end all 35 run automatically, including the edge cases nobody can click.

Build, run and test: [README](../README.md#build-run-and-test). Scalar http://localhost:8080/scalar (API key prefilled) · Aspire http://localhost:18888 · database view: `cat docs/demo.sql | docker compose exec -T postgres psql -U scheduler -d scheduler`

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

| # | What you should see | Do | Expect | Scenario |
| --- | --- | --- | --- | --- |
| 1 | The system finds the only pair able to do the job (R1, R2) | Book EV Battery Check, Mon 09:00, key K1 | 201, **Bay 2 (EV) + Eva** | S-1, S-4 |
| 2 | It is really stored, with names (R3) | `GET` the `Location` URL, run `demo.sql` | One row | S-14 |
| 3 | A retry never creates a second appointment | Repeat step 1 with K1 | Same id, `Idempotent-Replayed: true` | S-7 |
| 4 | A misused key is caught | K1 with Periodic Service | 422 `IDEMPOTENCY_KEY_REUSED` | S-16 |
| 5 | A car cannot be in two appointments at once | Periodic Service, same vehicle, Mon 09:30 | 409 `VEHICLE_ALREADY_BOOKED` | S-15 |
| 6 | The whole service must fit, not just its start | Periodic Service (90 min), Sat 12:00, closes 13:00 | 422 `OUTSIDE_OPENING_HOURS` | S-8 |
| 7 | Unknown callers are kept out | Any request without `X-Api-Key` | 401 | No API key |
| 8 | A refusal leaves nothing behind | Run `demo.sql` again | Still one row | Refused bookings: "nothing is saved" |
| 9 | We can see what happened | Aspire Dashboard | Trace of step 1; `scheduler.bookings` by `reason` | Telemetry integration test |
| 10 | **All 35 scenarios, automated** | `dotnet test --project tests/Scheduler.AcceptanceTests --output Detailed` | 35 passed, listed by name | All |

422 = can never succeed as sent · 409 = valid, but clashes with the schedule.

**What the 35 scenarios cover** (plain-language Gherkin, approved before any code):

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
