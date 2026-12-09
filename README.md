# Unified Service Scheduler (Keyloop Scenario A)

A backend service that books a dealership service appointment **only when an eligible ServiceBay and a qualified Technician are both free for the whole service window**, and stores the confirmed Appointment. REST API, PostgreSQL, .NET 10.

```bash
docker compose up --build -d          # API, PostgreSQL, telemetry dashboard; migrated and seeded
open http://localhost:8080/scalar     # try the API in the browser (API key: dev-api-key)
```

| Document | What it is |
| --- | --- |
| This README | The submission in one place: problem, design, AI collaboration, demo, learnings and challenges. Setup details in the [Appendix](#appendix-a-setup-run-and-test) |
| [docs/design/system-design.md](docs/design/system-design.md) | Part 1: System Design Document (architecture, data model, data flow, technologies, observability, assumptions) |
| [tests/Scheduler.AcceptanceTests/Features](tests/Scheduler.AcceptanceTests/Features/README.md) | 35 plain-language acceptance scenarios, run against the real API and PostgreSQL |

**Contents:** [1 The problem](#1-the-problem) · [2 Design highlights](#2-design-highlights) · [3 AI Collaboration Narrative](#3-ai-collaboration-narrative) · [4 Demo walkthrough](#4-demo-walkthrough) · [5 What I learned and challenges I faced](#5-what-i-learned-and-challenges-i-faced) · [Appendix A: setup, run and test](#appendix-a-setup-run-and-test) · [Appendix B: repository layout](#appendix-b-repository-layout)

---

## 1. The problem

Aftersales is a dealership's main profit source (about 49% of gross profit from 12% of revenue, [Keyloop](https://keyloop.com/blog/industry-insights/vehicle-service-and-workshop-scheduling-tools-for-every-dealer)). The workshop sells technician hours, so an idle bay hour is revenue lost for good, and an appointment the workshop cannot honour is a customer let down. Booked by phone or spreadsheet, nobody can be sure a slot really has a free bay **and** a technician with the right skill. Customers increasingly book online (45% outside business hours, [Keyloop](https://keyloop.com/blog/industry-insights/how-to-reduce-workshop-no-shows-and-improve-service-scheduling-efficiency-at-your-dealership)), and dealers' top complaint about online booking tools is the lack of live workshop availability ([Keyloop webinar](https://keyloop.com/blog/retailers/keyloop-transforming-aftersales-service-booking-webinar-summary)).

The goal of this service: **every confirmed appointment is a promise the workshop can keep.** Three things make that hard: two resources (a bay and a qualified technician) must be free at once; many people can try to book the same slot at the same moment; and time itself (durations, opening hours, shifts, the dealership's time zone and daylight-saving changes).

The brief's three core requirements, and where each is met:

| Id | Requirement | Where |
| --- | --- | --- |
| R1 | Request an appointment for a vehicle, service type and dealership at a desired time | `POST /api/v1/dealerships/{id}/appointments` |
| R2 | Before confirming, a ServiceBay **and** a qualified Technician must be free for the **entire** service duration | `WorkshopSchedule` domain aggregate, serialised per Dealership |
| R3 | Persist the Appointment with customer, vehicle, technician and service bay | `appointment` table, `GET …/appointments/{id}` to read it back |

**Scope on purpose:** one action, booking, done properly. Cancel, reschedule, slot search and master-data management were considered and left out. Where the brief is ambiguous the assumption is written down with what changes if it is wrong ([design §7](docs/design/system-design.md#7-assumptions)); for example "qualified" means the technician has *all* RequiredSkills, and the system picks the bay and technician itself (BestFit).

## 2. Design highlights

One stateless service with its own database; Clean Architecture with a DDD domain inside. Full detail in the [System Design Document](docs/design/system-design.md).

```mermaid
flowchart LR
  C["Client (mocked)<br/>Scalar UI, .http, cURL"] -- "X-Api-Key + Idempotency-Key" --> API
  subgraph SVC["Scheduler Service (.NET 10, stateless)"]
    direction TB
    API["Api<br/>endpoints, validation, Problem Details"] --> APP["Application<br/>unit of work, lock, idempotency"] --> DOM["Domain (pure C#)<br/>WorkshopSchedule, BestFit"]
    INF["Infrastructure<br/>EF Core, row lock, outbox"] -. implements ports .-> APP
  end
  INF --> DB[("PostgreSQL")]
  SVC -. "traces, metrics, logs" .-> OTEL["OpenTelemetry<br/>Aspire Dashboard"]
```

**How a booking is made** (one transaction):
1. Lock the Dealership row (`SELECT … FOR UPDATE`): bookings of one dealership run one at a time; other dealerships are never blocked.
2. Under the lock, check the `Idempotency-Key`: a retry returns the original appointment (`Idempotent-Replayed: true`); the same key with a different request is refused.
3. Load the day's `WorkshopSchedule` and let the domain decide: in the past → opening hours → vehicle overlap → eligible bay → qualified technician, choosing with BestFit.
4. Save the Appointment, the `AppointmentBooked` outbox message and the idempotency record together.
5. PostgreSQL `EXCLUDE` constraints on bay, technician and vehicle (half-open `[start, end)`) are the last safety net.

**The hard decision: preventing double-booking.** The difficulty is not throughput but two requests taking the last slot. A dealership has about ten bays and a few dozen bookings a day, and bays are never shared across dealerships, so 20,000 dealerships are 20,000 small, independent contention scopes. That favours the simplest mechanism that is always correct: a pessimistic lock on the dealership row, then load and decide. Finer locks, optimistic concurrency, SERIALIZABLE and Redis locks were compared ([design §3](docs/design/system-design.md#3-data-flow)); the metric `scheduler.lock.wait` says when to move to a finer lock.

**Reliability and observability.** Safe retries through the Idempotency-Key; no lost events through the transactional outbox (the relay to a broker is a documented extension). Each booking emits spans (`AcquireScheduleLock`, `LoadSchedulingContext`, `EvaluateAvailability`, `PersistAppointment`), metrics (`scheduler.bookings` by reason, `scheduler.booking.duration`, `scheduler.lock.wait`, `scheduler.idempotency.replays`) and one structured log line without personal data.

**Build for the future.** Sized for the 20,000+ retailers Keyloop publishes (about 340 bookings/second at a burst, within one PostgreSQL). Every row carries `dealership_id` and no transaction crosses dealerships, so the path to 100,000 is sharding by dealership ([design §8](docs/design/system-design.md#8-build-for-the-future)).

**Stack:** .NET 10 Minimal APIs · PostgreSQL 18 · EF Core 10 + Npgsql · NodaTime · OpenTelemetry → Aspire Dashboard · xUnit v3 + Reqnroll + Testcontainers · Docker Compose · GitHub Actions. Reasons in [design §4](docs/design/system-design.md#4-technologies).

## 3. AI Collaboration Narrative

I used Claude Code as the implementing agent for the whole project, from business analysis to the final commit. My role was to set the direction, make every design decision, and decide what counts as "done". The agent's role was to research, draft and write code inside the limits I set. Commits are co-authored with Claude to keep that provenance visible.

**Strategy: anchor, narrow, then decide.**
- **Anchor on the brief.** Every requirement, rule and test had to trace back to one of the three core requirements; anything else had to be labelled as an assumption or an extension.
- **Business before technology.** I asked for the dealership workshop domain and the pain points of manual booking first, and only discussed architecture once that analysis was approved.
- **One vocabulary.** I fixed a ubiquitous language (Appointment, ServiceBay, Technician, ServiceWindow, RequiredSkills, AllocationPolicy, RejectionReason…) and used it in the docs, code, API, tests and prompts, so the agent could not drift to new names between sessions.
- **Small, reviewed steps.** The agent had to plan first and wait for approval, change one layer per commit (Domain → Application → Infrastructure → API → Observability), and report the command it ran with its output instead of "tests pass".

**Verification: the agent is checked by things it cannot change.**
- **Acceptance scenarios before code.** The 35 plain-language Gherkin scenarios were written and reviewed by me before any production code existed. They were red first; a feature was done only when they turned green.
- **Locked tests.** [.claude/settings.json](.claude/settings.json) denies the agent edits to the feature files, the architecture tests and the CI workflow, so it cannot reach green by weakening a test. [CLAUDE.md](CLAUDE.md) holds the rules it works under.
- **Architecture as tests.** `tests/Scheduler.ArchitectureTests` fail the build if a layer references the wrong project, whoever wrote the code.
- **Automatic gate.** A Stop hook runs [scripts/verify-fast.sh](scripts/verify-fast.sh) (build with warnings as errors, architecture and domain tests), so the agent cannot finish a turn on a red build. CI then runs everything, including an OpenAPI drift check.
- **Real database for concurrency.** The double-booking tests run on PostgreSQL through Testcontainers, never an in-memory provider, because the classic AI bug here ("check, then insert") passes on a fake database and fails under a real race.

**Where I corrected the AI.**
- **Over-design.** The first analysis included cancel, reschedule, slot search and bay types. I cut the scope to the booking action and moved the rest to a documented out-of-scope list.
- **Concurrency mechanism.** The agent first proposed database exclusion constraints as the main protection. From the business numbers I chose a pessimistic lock per dealership instead, with one write path and one place that takes the lock; the constraints stayed as a safety net. I also noticed the comparison was anchored to the database picked at the start and asked for it to be re-argued.
- **Hidden assumptions.** I removed a hardcoded "closed on Sunday" rule (closed days come only from each dealership's configuration), dropped a customer–vehicle ownership check that belongs to the DMS, and kept authentication to a simple API key instead of per-dealership authorization the brief does not ask for.
- **Test review.** I reviewed the scenarios as a QA pass and added the edge cases the first version missed: one-minute overlaps, technician overlaps, all RequiredSkills, before opening time, simultaneous bookings for the same vehicle, other dealerships not blocking each other, and nothing saved on a refusal.

**Final quality.** Every scenario traces to the brief, every design decision has a recorded basis, and the result is checked by tests I approved rather than tests the agent wrote to match its own code: all acceptance, domain, architecture and integration tests green locally and in GitHub Actions.

## 4. Demo walkthrough

Start the stack ([A.3](#a3-run-the-application)), open Scalar at http://localhost:8080/scalar and use header `X-Api-Key: dev-api-key`. Pick a **future Monday within 60 days** (technician shifts are seeded for 60 days); times below are dealership local time (Europe/London, `+00:00` in winter). Give every booking a new UUID as `Idempotency-Key`.

Demo data: *Bay 1* does Periodic Service; *Bay 2 (EV)* does Periodic Service and EV Battery Check. *Tom* has skill GENERAL; *Eva* has GENERAL and EV_HV. Periodic Service takes 90 minutes, EV Battery Check 60.

| # | Step | Request | Expected |
| --- | --- | --- | --- |
| 1 | System is up | `GET /health/ready` | 200 |
| 2 | **Book (R1 + R2 + R3)** | `POST …/appointments` EV Battery Check (`…0001-000000000002`), vehicle `…0003-000000000001`, Monday 09:00, key K1 | 201 + `Location`; window 09:00–10:00, **Bay 2 (EV)**, **Eva**: the only pair able to do it |
| 3 | Read it back (R3) | `GET` the `Location` URL | Same appointment |
| 4 | Safe retry | Repeat step 2 with K1 | 201, same id, `Idempotent-Replayed: true` |
| 5 | Key reused for another booking | Change the service type, keep K1 | 422 `IDEMPOTENCY_KEY_REUSED` |
| 6 | Vehicle already booked | Periodic Service, same vehicle, Monday 09:30, new key | 409 `VEHICLE_ALREADY_BOOKED` |
| 7 | Whole duration must fit | Periodic Service, a Saturday 12:00 (closes 13:00), new key | 422 `OUTSIDE_OPENING_HOURS` |
| 8 | Not authenticated | Any request without `X-Api-Key` | 401 |
| 9 | Observability | Aspire Dashboard http://localhost:18888 | Trace of step 2 with lock / load / evaluate / persist spans; `scheduler.bookings` by `reason` |
| 10 | Correct under concurrency | `dotnet test --project tests/Scheduler.AcceptanceTests` | 35 scenarios green, incl. "ten customers race for the last free slot": exactly one wins |

Refusals are RFC 9457 Problem Details with a machine-readable `reason`. **422** = the request can never succeed as sent; **409** = valid, but clashes with the current schedule (try another time).

## 5. What I learned and challenges I faced

**Challenge: preventing double-booking.** The AI's first proposal used database exclusion constraints as the main mechanism. Instead of picking the cleverest option, I went back to the business: a dealership has about ten bays and a few dozen bookings a day, and nothing is shared across dealerships, so 20,000 dealerships are 20,000 small, independent contention scopes. That made a pessimistic lock per dealership the simplest mechanism that is always correct; the constraints stayed as a safety net, and `scheduler.lock.wait` tells me when the lock must become finer.

**Challenge: trusting code I did not type.** The agent wrote most of the code, so the risk was plausible code that is subtly wrong (for example "check, then insert", which passes on a fake database). I made correctness explicit before any code existed (approved acceptance scenarios on a real PostgreSQL) and made it impossible for the agent to weaken those checks (locked files, architecture tests, a Stop hook, CI).

**What I learned**
- Working with an AI agent moves my job from writing code to defining what "correct" means and building gates the agent cannot bypass. Breadth is cheap now; judgement is the scarce part.
- Start from the business numbers, then choose the technology. The same reasoning picked SQL over NoSQL (relational data, one transaction across appointment, idempotency and outbox, a database-level overlap guard, and a load one PostgreSQL handles) and a coarse lock over finer schemes.

**Trade-offs accepted, knowingly** ([design §8](docs/design/system-design.md#trade-offs-accepted)): a coarse lock (bookings of one dealership queue for milliseconds); the day loaded into memory (not suited to hundreds of bays); seeded master data (production needs sync from the DMS); latency figures are estimates, not measurements.

**Next steps:** outbox relay to a real broker; per-dealership API keys (403); a k6 load test to replace the estimates; then cancel/reschedule on the same aggregate and lock.

---

## Appendix A: setup, run and test

### A.1 Prerequisites
| Tool | Needed for | Notes |
|---|---|---|
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) (running) | Running the app; integration and acceptance tests (Testcontainers) | Ports **8080**, **5432** and **18888** must be free |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.100 or later) | Building and testing outside Docker | Pinned in `global.json`. Check with `dotnet --list-sdks` |
| IDE (optional) | Opening `Scheduler.slnx` | Visual Studio 2026, or JetBrains Rider 2025.3+, or VS Code + C# Dev Kit. **Visual Studio 2022 cannot target .NET 10.** |

Running the app needs only Docker: the API image is built inside Docker, so the .NET SDK is not required for A.3.

### A.2 Get the code
```bash
git clone https://github.com/khoitrvn/appointment-scheduler.git
cd appointment-scheduler
```

### A.3 Run the application
Start the API, PostgreSQL and the Aspire Dashboard in the background:
```bash
docker compose up --build -d
```
The first run downloads images and builds the API (a few minutes). On start the API applies database migrations and seeds one demo dealership. Wait until the API is ready:
```bash
docker compose ps                              # all three services "Up", postgres "(healthy)"
curl http://localhost:8080/health/ready        # 200 = API and database are ready
```

| What | URL |
|---|---|
| API reference, try requests in the browser (Scalar) | http://localhost:8080/scalar |
| OpenAPI contract | http://localhost:8080/openapi/v1.json (committed copy: [docs/api/scheduler-api.json](docs/api/scheduler-api.json)) |
| Telemetry: logs, traces, metrics (Aspire Dashboard) | http://localhost:18888 |
| Readiness probe | http://localhost:8080/health/ready |
| PostgreSQL (DBeaver, pgAdmin, `psql`…) | Host `localhost`, port `5432`, database `scheduler`, user `scheduler`, password `scheduler` (local demo only, set in [compose.yaml](compose.yaml)) |

Useful commands:
```bash
docker compose logs -f scheduler-api           # follow API logs (Ctrl+C stops following, not the app)
docker compose down                            # stop everything, keep the data
docker compose down -v                         # stop and delete the database volume (fresh seed next time)
```
> Running `docker compose up --build` without `-d` also works, but it keeps the terminal attached to the logs and **Ctrl+C or closing the terminal stops all containers**.

### A.4 Call the API
Every request needs the header `X-Api-Key: dev-api-key`. A booking also needs a unique `Idempotency-Key` header (a new UUID): repeating the same key with the same body returns the original appointment instead of booking twice.

Demo data seeded by compose ([DemoData.cs](src/Scheduler.Infrastructure/Persistence/DemoData.cs)):
- Dealership `00000000-0000-0000-0000-000000000001` (Europe/London, open Mon–Fri 08:00–17:00, Sat 08:00–13:00, closed Sun)
- Service types: `…0001-000000000001` PERIODIC_SERVICE (90 min), `…0001-000000000002` EV_BATTERY_CHECK (60 min, needs an EV bay and an EV-qualified technician)
- Customer `00000000-0000-0000-0002-000000000001`, vehicle `00000000-0000-0000-0003-000000000001`
- Technician shifts are seeded for the **60 days after the first start**, so pick a future date in that range, within opening hours.

**Option A: REST client file.** Open [http/appointments.http](http/appointments.http) in Visual Studio 2026, Rider, or VS Code with the REST Client extension, change `desiredStartTime` to a future date and click *Send Request*.

**Option B: cURL (bash, macOS, Linux, Git Bash).** Replace the date with a future Monday–Saturday. `Idempotency-Key` must be a UUID: use a new one for each new booking (sending the same one again with the same body replays the first result; with a different body it is refused with 422):
```bash
curl -i -X POST http://localhost:8080/api/v1/dealerships/00000000-0000-0000-0000-000000000001/appointments \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: dev-api-key" \
  -H "Idempotency-Key: 3f2b8c4e-9d1a-4c7e-8b6f-2a5d9e0c1b47" \
  -d '{
    "serviceTypeId": "00000000-0000-0000-0001-000000000001",
    "customerId": "00000000-0000-0000-0002-000000000001",
    "vehicleId": "00000000-0000-0000-0003-000000000001",
    "desiredStartTime": "2026-12-21T10:00:00+00:00"
  }'
```

**Option C: PowerShell (Windows).**
```powershell
$headers = @{ "X-Api-Key" = "dev-api-key"; "Idempotency-Key" = [guid]::NewGuid().ToString() }
$body = '{"serviceTypeId":"00000000-0000-0000-0001-000000000001","customerId":"00000000-0000-0000-0002-000000000001","vehicleId":"00000000-0000-0000-0003-000000000001","desiredStartTime":"2026-12-21T10:00:00+00:00"}'
Invoke-RestMethod -Method Post -Uri http://localhost:8080/api/v1/dealerships/00000000-0000-0000-0000-000000000001/appointments -Headers $headers -ContentType "application/json" -Body $body
```

A successful booking returns **201 Created** with a `Location` header and the appointment, including the allocated bay and technician:
```json
{
  "id": "c83f33a1-…",
  "serviceType": { "code": "PERIODIC_SERVICE" },
  "serviceWindow": { "start": "2026-12-21T10:00:00+00:00", "end": "2026-12-21T11:30:00+00:00" },
  "serviceBay": { "name": "Bay 1" },
  "technician": { "name": "Tom" }
}
```
Read it back with `GET` on the `Location` URL (same `X-Api-Key` header). A rejected booking returns Problem Details with a `reason` (for example no free bay or technician, outside opening hours, in the past). Then open the Aspire Dashboard (http://localhost:18888) → *Traces* to see the request end to end.

### A.5 Build and test
Needs the .NET 10 SDK. Integration and acceptance tests start their own PostgreSQL with Testcontainers, so **Docker Desktop must be running** (the compose stack does not need to be up).
```bash
dotnet build Scheduler.slnx                                  # warnings are treated as errors
dotnet test --solution Scheduler.slnx                        # all suites: architecture, domain, integration, acceptance
dotnet test --project tests/Scheduler.Domain.Tests           # one suite, e.g. domain rules only
./scripts/verify-fast.sh                                     # fast gate without Docker: build + architecture + domain tests (bash / Git Bash)
```
| Suite | What it checks | Needs Docker |
|---|---|---|
| `Scheduler.ArchitectureTests` | Clean Architecture dependency rules | No |
| `Scheduler.Domain.Tests` | Booking rules in the domain model | No |
| `Scheduler.IntegrationTests` | Persistence, locking, constraints on real PostgreSQL | Yes |
| `Scheduler.AcceptanceTests` | Business scenarios end to end through the HTTP API | Yes |

### A.6 Run the API from an IDE (optional, for debugging)
```bash
docker compose up -d postgres
```
Then run `Scheduler.Api` with the `http` launch profile (http://localhost:5056, Scalar at http://localhost:5056/scalar). It connects to the PostgreSQL container on `localhost:5432`. Demo data is seeded only by the compose `scheduler-api` service, so run A.3 once first. Telemetry from an IDE run is not sent to the dashboard, because compose does not publish the dashboard's OTLP port.

### A.7 Troubleshooting
| Symptom | Fix |
|---|---|
| `port is already allocated` | Another copy of the stack, or a local PostgreSQL, is using 8080 / 5432 / 18888. Run `docker compose down`, or stop the other service. |
| `Cannot connect to the Docker daemon` / tests fail creating containers | Start Docker Desktop and wait until it is running. |
| Solution does not load in Visual Studio | Use Visual Studio 2026 (VS 2022 has no .NET 10 support). Delete the `.vs` folder and reopen. |
| `A compatible .NET SDK was not found` | Install the .NET 10 SDK (see `global.json`). |
| Booking rejected for a valid-looking time | The time must be in the future, inside opening hours (Europe/London) and within the 60 seeded shift days. `docker compose down -v` and start again to reseed from today. |


## Appendix B: repository layout
```
src/Scheduler.Domain          pure domain model (no framework dependencies)
src/Scheduler.Application     use-case orchestration
src/Scheduler.Infrastructure  EF Core, PostgreSQL, locking
src/Scheduler.Api             HTTP endpoints, OpenAPI, telemetry
tests/                        architecture, domain, integration and acceptance tests
docs/design/                  system design document (Part 1)
docs/api/                     generated OpenAPI contract
http/                         sample requests (REST client)
CLAUDE.md, .claude/           rules and guardrails for the AI agent
```
