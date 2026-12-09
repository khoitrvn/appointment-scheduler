# Keyloop Unified Service Scheduler (Scenario A)

Backend service that books a service appointment only when an eligible **ServiceBay** and a qualified **Technician** are both free for the whole service window, and stores the confirmed **Appointment**.

> Status: booking and get-by-id implemented; all 35 acceptance scenarios green. See [docs/progress.md](docs/progress.md).

## Design
System design document (Part 1): [docs/design/system-design.md](docs/design/system-design.md).

## Stack
.NET 10 (Minimal APIs) · PostgreSQL 18 · EF Core 10 + Npgsql · NodaTime · OpenTelemetry → Aspire Dashboard · xUnit v3 + Testcontainers · Docker Compose · GitHub Actions

## Prerequisites
| Tool | Needed for | Notes |
|---|---|---|
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) (running) | Running the app; integration and acceptance tests (Testcontainers) | Ports **8080**, **5432** and **18888** must be free |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.100 or later) | Building and testing outside Docker | Pinned in `global.json`. Check with `dotnet --list-sdks` |
| IDE (optional) | Opening `Scheduler.slnx` | Visual Studio 2026, or JetBrains Rider 2025.3+, or VS Code + C# Dev Kit. **Visual Studio 2022 cannot target .NET 10.** |

Running the app needs only Docker: the API image is built inside Docker, so the .NET SDK is not required for step 2.

## 1. Get the code
```bash
git clone https://github.com/khoitrvn/scheduler.git
cd scheduler
```

## 2. Run the application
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

## 3. Call the API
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

## 4. Build and test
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

## 5. Run the API from an IDE (optional, for debugging)
```bash
docker compose up -d postgres
```
Then run `Scheduler.Api` with the `http` launch profile (http://localhost:5056, Scalar at http://localhost:5056/scalar). It connects to the PostgreSQL container on `localhost:5432`. Demo data is seeded only by the compose `scheduler-api` service, so run step 2 once first. Telemetry from an IDE run is not sent to the dashboard, because compose does not publish the dashboard's OTLP port.

## Troubleshooting
| Symptom | Fix |
|---|---|
| `port is already allocated` | Another copy of the stack, or a local PostgreSQL, is using 8080 / 5432 / 18888. Run `docker compose down`, or stop the other service. |
| `Cannot connect to the Docker daemon` / tests fail creating containers | Start Docker Desktop and wait until it is running. |
| Solution does not load in Visual Studio | Use Visual Studio 2026 (VS 2022 has no .NET 10 support). Delete the `.vs` folder and reopen. |
| `A compatible .NET SDK was not found` | Install the .NET 10 SDK (see `global.json`). |
| Booking rejected for a valid-looking time | The time must be in the future, inside opening hours (Europe/London) and within the 60 seeded shift days. `docker compose down -v` and start again to reseed from today. |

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
