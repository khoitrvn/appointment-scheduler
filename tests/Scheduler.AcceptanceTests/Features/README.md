# Acceptance scenarios

Plain-language scenarios for the Unified Service Scheduler. Each scenario is an automated test that calls the real API and database, so these files are both the spec and the proof.

- One scenario per business case S-1…S-16, tagged `@S-01` … `@S-16`.
- Unless a scenario says otherwise, bookings are for **Monday 7 January 2030** and every time is **the dealership's local time**.
- `@extension` marks behaviour not required by the brief.

## Why a booking can be refused

| Wording in the scenarios | API answer |
| --- | --- |
| no suitable bay is free | 409 `NO_ELIGIBLE_BAY` |
| no qualified technician is free | 409 `NO_QUALIFIED_TECHNICIAN` |
| the vehicle is already booked at that time | 409 `VEHICLE_ALREADY_BOOKED` |
| it is outside opening hours | 422 `OUTSIDE_OPENING_HOURS` |
| the time is in the past | 422 `IN_THE_PAST` |
| the request key was already used for a different booking | 422 `IDEMPOTENCY_KEY_REUSED` |

A **request key** (`Idempotency-Key` header) is a unique id the booking app attaches to each booking attempt, so that sending the same attempt twice (for example after a network timeout) never creates two appointments.
