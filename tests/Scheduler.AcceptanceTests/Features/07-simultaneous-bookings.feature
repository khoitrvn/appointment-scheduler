Feature: No double booking when customers book at the same moment
  Many people may try to take the last free slot at once. Exactly one of them gets it;
  everyone else gets an honest refusal, and the bay and technician are never booked twice.

  @S-06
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
