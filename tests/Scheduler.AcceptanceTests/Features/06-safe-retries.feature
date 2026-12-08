Feature: Sending the same booking twice never creates two appointments
  Booking apps retry after timeouts. Each booking attempt carries a request key; repeating it
  returns the first answer instead of booking again.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And the service "Engine Diagnostics" takes 60 minutes
    And bay "Bay 1" can do "Periodic Service" and "Engine Diagnostics"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car
    # Only one bay and one technician: after the first booking the 09:00 slot is full,
    # so a retry must be recognised by its request key, not re-checked against the schedule.

  @R3 @S-07
  Scenario: S-7 Repeating a booking returns the original appointment, even though the slot is now full
    When Anna books "Periodic Service" at 09:00 with request key "K1"
    And Anna books "Periodic Service" at 09:00 with request key "K1"
    Then both answers show the same appointment
    And the second answer is marked as a repeat
    And the dealership has 1 appointment

  @R3 @S-16
  Scenario: S-16 Reusing a request key for a different booking is refused
    When Anna books "Periodic Service" at 09:00 with request key "K1"
    And Anna books "Engine Diagnostics" at 09:00 with request key "K1"
    Then the first booking is confirmed
    And the second booking is refused because the request key was already used for a different booking
    And the dealership has 1 appointment
