# Progress

Definition of done per scenario: its plain-language scenario in `tests/Scheduler.AcceptanceTests/Features` (Gherkin run by Reqnroll, real HTTP API and PostgreSQL) is green.

## Skeleton
- [x] Solution structure (Domain, Application, Infrastructure, Api) + architecture tests
- [x] Docker Compose (API, PostgreSQL, Aspire Dashboard), health checks
- [x] OpenAPI contract generated at build
- [x] CI: build, OpenAPI drift check, all tests (incl. Testcontainers)
- [x] Acceptance scenarios S-1..S-16 in plain-language Gherkin
- [x] Schema + EF Core migration (EXCLUDE constraints on bay / technician / vehicle as DB safety net) + demo seed (Development, `Database:MigrateAndSeedDemoData`)
- [x] Domain, Application, Infrastructure, API implemented; all 35 acceptance scenarios green
- [x] Observability: spans BookAppointment / AcquireScheduleLock / LoadSchedulingContext / EvaluateAvailability / PersistAppointment; metrics scheduler.bookings, scheduler.booking.duration, scheduler.lock.wait, scheduler.idempotency.replays; one structured log per booking, warning on lock wait > 100 ms
- [x] API key authentication (X-Api-Key, keys from config, 401). Any valid key is trusted; restricting keys per Dealership is a security extension

## Scenarios
All scenarios are tagged `@R1`/`@R2`/`@R3` (core requirement of the brief). Scenarios below are the business cases; extra edge cases from QA review live in the same feature files.

| Id | Scenario | Feature file | Status |
| --- | --- | --- | --- |
| S-1 | Happy path booking | `01-book-an-appointment.feature` | ✅ |
| S-2 | No qualified technician | `02-refused-bookings.feature` | ✅ |
| S-3 | No eligible bay | `02-refused-bookings.feature` | ✅ |
| S-4 | Bay must support service type | `01-book-an-appointment.feature` | ✅ |
| S-5 | Bay and technician free for the whole window | `02-refused-bookings.feature` | ✅ |
| S-6 | Two concurrent requests, one wins | `07-simultaneous-bookings.feature` | ✅ |
| S-7 | Idempotent replay | `06-safe-retries.feature` | ✅ |
| S-8 | Outside opening hours | `02-refused-bookings.feature` | ✅ |
| S-9 | Technician shift ends | `02-refused-bookings.feature` | ✅ |
| S-10 | Touching windows accepted | `01-book-an-appointment.feature` | ✅ |
| S-11 | DST change (Europe/London) | `05-local-time.feature` | ✅ |
| S-12 | BestFit picks the tighter technician | `04-choose-the-best-technician.feature` | ✅ |
| S-13 | Unknown ids / in the past | `03-invalid-requests.feature` | ✅ |
| S-14 | Get appointment by id | `01-book-an-appointment.feature` | ✅ |
| S-15 | Vehicle already booked | `02-refused-bookings.feature` | ✅ |
| S-16 | Idempotency key reused with different payload | `06-safe-retries.feature` | ✅ |
