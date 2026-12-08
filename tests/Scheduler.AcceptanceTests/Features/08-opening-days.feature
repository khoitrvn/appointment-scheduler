Feature: Opening days come from each dealership's configuration
  No day is closed by default. A dealership is closed on a day only if its opening hours
  say so, so a dealership that opens on Sundays can take Sunday bookings.

  @R2
  Scenario: A day the dealership has configured as closed cannot be booked
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the day is Sunday 13 January 2030
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car
    When Anna books "Periodic Service" at 09:00
    Then the booking is refused because it is outside opening hours
    And the dealership has 0 appointments

  @R2
  Scenario: A dealership configured to open on Sundays takes Sunday bookings
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, every day
    And the day is Sunday 13 January 2030
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car
    When Anna books "Periodic Service" at 09:00
    Then the booking is confirmed
