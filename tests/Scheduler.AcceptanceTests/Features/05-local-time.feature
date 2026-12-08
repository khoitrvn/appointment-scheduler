Feature: Opening hours follow the dealership's local time
  Opening hours are set in local time. The scheduler must respect them on both sides of a
  daylight-saving change. In London, clocks go forward on Sunday 31 March 2030, so local time
  becomes UTC+1.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the day is Monday 1 April 2030
    And the service "Engine Diagnostics" takes 60 minutes
    And bay "Bay 1" can do "Engine Diagnostics"
    And technician "Tom" works from 07:00 to 19:00
    And customer "Anna" owns a car

  @R2 @S-11
  Scenario: S-11 The first slot of the day after clocks go forward is accepted
    When Anna books "Engine Diagnostics" at 08:00
    Then the booking is confirmed with:
      | time | 08:00 to 09:00 |
    And the appointment is saved as 07:00 to 08:00 UTC

  @R2 @S-11
  Scenario: S-11 Closing time after clocks go forward is still 17:00 local
    When Anna books "Engine Diagnostics" at 16:30
    Then the booking is refused because it is outside opening hours
