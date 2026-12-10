# Unified Service Scheduler (Keyloop Scenario A)

Backend service that books a dealership service appointment **only if a ServiceBay that supports the service and a Technician with every required skill are both free for the whole service window**, then stores the confirmed Appointment. REST API on PostgreSQL, .NET 10. Design: [System Design Document](docs/design/system-design.md). Video walkthrough: [docs/presentation.md](docs/presentation.md).

## Build, run and test

**Prerequisites:** Docker Desktop (running; ports 8080, 5432, 18888 free). For building and tests outside Docker: .NET 10 SDK (`global.json`).

### Run
```bash
git clone https://github.com/khoitrvn/appointment-scheduler.git
cd appointment-scheduler
docker compose up --build -d        # API + PostgreSQL + Aspire Dashboard; migrates and seeds a demo dealership
curl http://localhost:8080/health/ready   # 200 when ready
```
| | |
| --- | --- |
| API reference, try requests (Scalar, prefilled with the demo dealership, ids and API key) | http://localhost:8080/scalar |
| Telemetry: traces, metrics, logs | http://localhost:18888 |
| Sample requests | [http/appointments.http](http/appointments.http) |

Stop with `docker compose down` (add `-v` to reset the data).

### Book an appointment
Every request needs `X-Api-Key: dev-api-key`; a booking also needs a new UUID as `Idempotency-Key` (resending it returns the same appointment). Use a future Monday–Saturday within 60 days, inside opening hours (Europe/London).
```bash
curl -i -X POST http://localhost:8080/api/v1/dealerships/00000000-0000-0000-0000-000000000001/appointments \
  -H "Content-Type: application/json" -H "X-Api-Key: dev-api-key" \
  -H "Idempotency-Key: 3f2b8c4e-9d1a-4c7e-8b6f-2a5d9e0c1b47" \
  -d '{"serviceTypeId":"00000000-0000-0000-0001-000000000001","customerId":"00000000-0000-0000-0002-000000000001","vehicleId":"00000000-0000-0000-0003-000000000001","desiredStartTime":"2026-12-21T10:00:00+00:00"}'
```
**201 Created** returns the appointment with the allocated bay and technician and a `Location` to read it back. A refusal returns Problem Details with a `reason`: `NO_ELIGIBLE_BAY`, `NO_QUALIFIED_TECHNICIAN`, `VEHICLE_ALREADY_BOOKED` (409); `OUTSIDE_OPENING_HOURS`, `IN_THE_PAST`, `IDEMPOTENCY_KEY_REUSED` (422).

### Build and test
```bash
dotnet build Scheduler.slnx              # warnings are errors; regenerates docs/api/scheduler-api.json
dotnet test --solution Scheduler.slnx    # all suites (Docker must be running for Testcontainers)
./scripts/verify-fast.sh                 # fast gate without Docker: build + architecture + domain tests
```
| Suite | Validates | Docker |
| --- | --- | --- |
| `Scheduler.Domain.Tests` | Booking rules: opening hours, shifts, half-open windows, skills, bay support, BestFit, time zones | No |
| `Scheduler.AcceptanceTests` | 35 plain-language [scenarios](tests/Scheduler.AcceptanceTests/Features/README.md) through the real API and PostgreSQL, incl. concurrent bookings and safe retries | Yes |
| `Scheduler.IntegrationTests` | Health checks and booking telemetry (metrics) on real PostgreSQL | Yes |
| `Scheduler.ArchitectureTests` | Clean Architecture dependency rules | No |

**Acceptance tests use Behaviour-Driven Development.** Booking rules are business-heavy (skills, bay capabilities, shifts, opening hours, time zones), so each rule is a Gherkin scenario in the workshop's own words, readable by a service manager and executed by Reqnroll against the real API and PostgreSQL. The scenarios were approved before any code and are locked: they are the definition of done, for me and for the AI agent. Example: [refused bookings](tests/Scheduler.AcceptanceTests/Features/02-refused-bookings.feature).

CI (GitHub Actions) runs all of them plus an OpenAPI drift check on every push.

**Troubleshooting:** `port is already allocated` → `docker compose down` or free 8080/5432/18888 · tests cannot create containers → start Docker Desktop · booking refused for a valid-looking time → must be future, within opening hours and the 60 seeded days; `docker compose down -v` reseeds from today · Visual Studio 2022 cannot open .NET 10, use VS 2026, Rider or VS Code.

## AI Collaboration Narrative

I used **Claude Code** as the implementing agent, from business analysis to the last commit. I set the direction, made every design decision and defined "done"; the agent researched, drafted and wrote code inside those limits. Commits are co-authored with Claude to keep that visible.

**Strategy: anchor, narrow, decide.**
- Everything traces to the brief's three core requirements; anything else is labelled an assumption or extension.
- Business analysis before technology; one ubiquitous language for docs, code, tests and prompts, so the agent cannot drift between sessions.
- Small steps: plan, wait for approval, one layer per commit, report the command and its output, never just "tests pass".

**Verification: checks the agent cannot change.**
- The 35 acceptance scenarios were approved by me **before** any code existed; red first, done only when green.
- [.claude/settings.json](.claude/settings.json) blocks the agent from editing those scenarios, the architecture tests and CI; [CLAUDE.md](CLAUDE.md) holds its rules.
- A Stop hook ([verify-fast.sh](scripts/verify-fast.sh)) stops it finishing on a red build; CI runs everything on every push.
- Concurrency is tested on real PostgreSQL (Testcontainers), because the classic AI bug, "check then insert", passes on a fake database.

**Where I corrected it.**
- Over-design: cut cancel, reschedule, slot search and bay types to a documented out-of-scope list.
- Concurrency: the agent proposed exclusion constraints as the main mechanism. I made the dealership the unit of contention and of scale (a workshop is a building, ≈10 bays, nothing shared across dealerships; growth means more dealerships, not bigger ones), so I chose a lock per dealership and kept the constraints as a safety net.
- Hidden assumptions: removed a hardcoded "closed on Sunday", a customer–vehicle ownership check that belongs to the DMS, and authorization the brief does not ask for.
- Idempotency: the agent's table was tied to booking (foreign key to `appointment`) and kept keys forever. Reviewing it against Stripe's model, I made it generic (`operation`, `resource_id`), gave keys a 24 h expiry and added a batched cleanup job; the migration renames the table and keeps existing rows.
- Test gaps: added one-minute overlaps, all required skills, same-vehicle races, cross-dealership independence and "nothing saved on refusal".

**Final quality:** tests I approved, not tests the agent wrote to fit its code; every decision traceable to the brief; all suites green locally and in CI.
