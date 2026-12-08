Feature: No double booking when customers book at the same moment
  Many people may try to take the last free slot at once. Exactly one of them gets it;
  everyone else gets an honest refusal, and the bay and technician are never booked twice.

  @R2 @S-06
  Scenario: S-6 Ten customers race for the last free slot
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And 10 customers each own a car
    When all 10 customers book "Periodic Service" at 14:00 at the same moment
    Then exactly 1 booking is confirmed
    And the other 9 are refused because no suitable bay or technician is free
    And the dealership has 1 appointment

  @R2
  Scenario: The same car booked twice at the same moment gets only one appointment
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And bay "Bay 2" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And technician "Tina" works from 08:00 to 17:00
    And customer "Anna" owns a car
    When Anna's car is booked for "Periodic Service" at 09:00 twice at the same moment, as two separate bookings
    Then exactly 1 booking is confirmed
    And the other booking is refused because the vehicle is already booked at that time
    And the dealership has 1 appointment
    # For example, Anna books online while an advisor books for her by phone.

  @R3
  Scenario: The same booking sent several times at once creates one appointment
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And bay "Bay 2" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And technician "Tina" works from 08:00 to 17:00
    And customer "Anna" owns a car
    When Anna's booking for "Periodic Service" at 09:00 is sent 5 times at the same moment with request key "K1"
    Then all 5 answers show the same confirmed appointment
    And the dealership has 1 appointment

  @R2
  Scenario: Another dealership's appointments never block this dealership
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the dealership "Hilltop Cars" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car
    And "Hilltop Cars" already has an appointment for "Periodic Service" from 09:00 to 10:30
    When Anna books "Periodic Service" at 09:00
    Then the booking is confirmed
    And the dealership has 1 appointment
