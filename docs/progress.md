# Progress

Definition of done per scenario: its acceptance test in `tests/Scheduler.AcceptanceTests/Scenarios` (black-box HTTP, real PostgreSQL) is green.

## Skeleton
- [x] Solution structure (Domain, Application, Infrastructure, Api) + architecture tests
- [x] Docker Compose (API, PostgreSQL, Aspire Dashboard), health checks
- [x] OpenAPI contract generated at build, endpoints return 501
- [x] CI: build, OpenAPI drift check, all tests (incl. Testcontainers)
- [x] Acceptance tests S-1..S-16 written (red until implemented)
- [ ] Schema + migrations + seed data
- [ ] API key auth per Dealership

## Scenarios
| Id | Scenario | Acceptance test | Status |
| --- | --- | --- | --- |
| S-1 | Happy path booking | `BookingTests.S01_*` | ☐ |
| S-2 | No qualified technician | `RejectionTests.S02_*` | ☐ |
| S-3 | No eligible bay | `RejectionTests.S03_*` | ☐ |
| S-4 | Bay must support service type | `BookingTests.S04_*` | ☐ |
| S-5 | Bay and technician free for the whole window | `RejectionTests.S05_*` | ☐ |
| S-6 | Two concurrent requests, one wins | `ConcurrencyTests.S06_*` | ☐ |
| S-7 | Idempotent replay | `IdempotencyTests.S07_*` | ☐ |
| S-8 | Outside opening hours | `RejectionTests.S08_*` | ☐ |
| S-9 | Technician shift ends | `RejectionTests.S09_*` | ☐ |
| S-10 | Touching windows accepted | `BookingTests.S10_*` | ☐ |
| S-11 | DST change (Europe/London) | `TimeZoneTests.S11_*` | ☐ |
| S-12 | BestFit picks the tighter technician | `AllocationPolicyTests.S12_*` | ☐ |
| S-13 | Unknown ids / in the past | `InvalidRequestTests.S13_*` | ☐ |
| S-14 | Get appointment by id | `BookingTests.S14_*` | ☐ |
| S-15 | Vehicle already booked | `RejectionTests.S15_*` | ☐ |
| S-16 | Idempotency key reused with different payload | `IdempotencyTests.S16_*` | ☐ |
