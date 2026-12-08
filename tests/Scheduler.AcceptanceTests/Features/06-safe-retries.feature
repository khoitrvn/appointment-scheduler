Feature: Sending the same booking twice never creates two appointments
  Booking apps retry after timeouts. Each booking attempt carries a request key; repeating it
  returns the first answer instead of booking again.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And the service "Engine Diagnostics" takes 60 minutes
    And bay "Bay 1" can do "Periodic Service" and "Engine Diagnostics"
    And bay "Bay 2" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And technician "Tina" works from 08:00 to 17:00
    And customer "Anna" owns a car

  @R3 @S-07
  Scenario: S-7 Repeating a booking returns the original appointment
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
