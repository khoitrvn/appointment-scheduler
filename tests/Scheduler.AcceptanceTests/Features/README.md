# Acceptance scenarios

Plain-language scenarios for the Unified Service Scheduler. Each scenario is an automated test that calls the real API and database, so these files are both the spec and the proof.

- Every scenario is tagged with the core requirement of the brief it proves: `@R1` booking request, `@R2` availability check (bay and qualified technician for the whole service), `@R3` confirmed, persisted appointment.
- Business cases also carry their id, `@S-01` … `@S-16` (listed in `docs/progress.md`).
- Unless a scenario says otherwise, bookings are for **Monday 7 January 2030** and every time is **the dealership's local time**.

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

Other answers: "not found" = 404, "invalid request" = 400, "not authenticated" = 401 (missing or unknown API key).

## Not specified yet (enhancements)

- **Authorization:** an API key is not yet tied to a dealership, so a caller can reach any dealership's appointments. Planned: key per dealership, 403 when the dealership in the URL is not the key's, and "a dealership cannot see another dealership's appointments".
