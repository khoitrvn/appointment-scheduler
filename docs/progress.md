# Progress

Definition of done per scenario: an approved test named after the scenario id is green in CI.

## Skeleton
- [x] Solution structure (Domain, Application, Infrastructure, Api) + architecture tests
- [x] Docker Compose (API, PostgreSQL, Aspire Dashboard), health checks
- [x] OpenAPI contract generated at build, endpoints return 501
- [x] CI: build, OpenAPI drift check, all tests (incl. Testcontainers)
- [ ] Schema + migrations + seed data
- [ ] API key auth per Dealership

## Scenarios
| Id | Scenario | Level | Status |
| --- | --- | --- | --- |
| S-1 | Happy path booking | Domain + Integration | ☐ |
| S-2 | No qualified technician | Domain | ☐ |
| S-3 | No eligible bay | Domain | ☐ |
| S-4 | Bay must support service type | Domain | ☐ |
| S-5 | Bay and technician free for the whole window | Domain | ☐ |
| S-6 | Two concurrent requests, one wins | Integration | ☐ |
| S-7 | Idempotent replay | Integration | ☐ |
| S-8 | Outside opening hours | Domain | ☐ |
| S-9 | Technician shift ends | Domain | ☐ |
| S-10 | Touching windows accepted | Domain | ☐ |
| S-11 | DST change (Europe/London) | Domain | ☐ |
| S-12 | BestFit picks the tighter technician | Domain | ☐ |
| S-13 | Unknown ids / in the past | Integration | ☐ |
| S-14 | Get appointment by id | Integration | ☐ |
| S-15 | Vehicle already booked | Domain + Integration | ☐ |
| S-16 | Idempotency key reused with different payload | Integration | ☐ |
