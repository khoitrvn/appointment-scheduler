# Keyloop Unified Service Scheduler (Scenario A)

Backend service that books a service appointment only when an eligible **ServiceBay** and a qualified **Technician** are both free for the whole service window, and stores the confirmed **Appointment**.

> Status: booking and get-by-id implemented; all 35 acceptance scenarios green. See [docs/progress.md](docs/progress.md).

## Design
System design document (Part 1): [docs/design/system-design.md](docs/design/system-design.md).

## Stack
.NET 10 (Minimal APIs) · PostgreSQL 18 · EF Core 10 + Npgsql · NodaTime · OpenTelemetry → Aspire Dashboard · xUnit v3 + Testcontainers · Docker Compose · GitHub Actions

## Run
```bash
docker compose up --build
```
- API reference (Scalar): http://localhost:8080/scalar
- OpenAPI: http://localhost:8080/openapi/v1.json (committed copy: [docs/api/scheduler-api.json](docs/api/scheduler-api.json))
- Telemetry (logs, traces, metrics): http://localhost:18888
- Sample requests: [http/appointments.http](http/appointments.http) (API key `dev-api-key`; compose migrates the database and seeds one demo dealership)

## Build and test
Requires .NET 10 SDK; integration tests also need Docker.
```bash
dotnet build Scheduler.slnx
dotnet test --solution Scheduler.slnx          # architecture + domain + integration + acceptance
./scripts/verify-fast.sh                        # fast gate without Docker
```

## Acceptance scenarios
The behaviour is specified in plain language, readable by non-developers, in [tests/Scheduler.AcceptanceTests/Features](tests/Scheduler.AcceptanceTests/Features/README.md). Each scenario runs as an automated test against the real API and PostgreSQL.

## How a booking is made
1. Open a transaction and lock the Dealership row (`SELECT … FOR UPDATE`): bookings of one dealership run one at a time, other dealerships are not blocked.
2. Under the lock, check the `Idempotency-Key`: same key + same request returns the original appointment (`Idempotent-Replayed: true`); same key + different request is refused.
3. Load the day's `WorkshopSchedule` (bays, technicians, shifts, appointments) and let the domain decide: in the past → opening hours → vehicle overlap → eligible bay → qualified technician, choosing with `BestFit`.
4. Save the Appointment, the `AppointmentBooked` outbox message and the idempotency record in the same transaction.
5. PostgreSQL `EXCLUDE` constraints (bay, technician, vehicle; half-open `[start, end)`) are the last safety net if the code path is ever bypassed.

## Repository layout
```
src/Scheduler.Domain          pure domain model (no framework dependencies)
src/Scheduler.Application     use-case orchestration
src/Scheduler.Infrastructure  EF Core, PostgreSQL, locking
src/Scheduler.Api             HTTP endpoints, OpenAPI, telemetry
tests/                        architecture, domain, integration and acceptance (S-1..S-16) tests
docs/design/                  system design document (Part 1)
docs/api/                     generated OpenAPI contract
```

## AI Collaboration Narrative
_To be written from [docs/ai-log.md](docs/ai-log.md)._
