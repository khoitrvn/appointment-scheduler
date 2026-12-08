Feature: Choose the bay and technician that waste the least time
  When several bays or technicians could take a job, the scheduler picks the pair that
  leaves the smallest unusable gaps in their day (BestFit), so later customers can still book.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And customer "Anna" owns a car

  @R2 @S-12
  Scenario: S-12 The technician whose free time is filled exactly is chosen
    Given the service "Engine Diagnostics" takes 60 minutes
    And bay "Bay 1" can do "Engine Diagnostics"
    And technician "Xavier" works from 10:00 to 11:30
    And technician "Yara" works from 10:00 to 11:00
    When Anna books "Engine Diagnostics" at 10:00
    Then the booking is confirmed
    And the appointment is with "Yara"
    # Choosing Xavier would leave him a 30-minute gap, too short for any service.
    # Choosing Yara keeps Xavier's 90 minutes free for a Periodic Service.
