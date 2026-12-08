Feature: Refuse bookings that cannot be honoured
  When no bay or no technician can take the job for the whole service, or the time does not
  work for the dealership or the vehicle, the booking is refused with a clear reason
  and nothing is saved.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And customer "Anna" owns a car

  @R2 @S-02
  Scenario: S-2 No technician has the skills the service needs
    Given the service "EV Battery Check" takes 60 minutes and needs the skill "EV High Voltage"
    And bay "Bay 1" can do "EV Battery Check"
    And technician "Tom" works from 08:00 to 17:00 and has the skill "General"
    When Anna books "EV Battery Check" at 09:00
    Then the booking is refused because no qualified technician is free
    And the dealership has 0 appointments

  @R2 @S-03
  Scenario: S-3 No bay is equipped for the service
    Given the service "Wheel Alignment" takes 60 minutes
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    When Anna books "Wheel Alignment" at 09:00
    Then the booking is refused because no suitable bay is free
    And the dealership has 0 appointments

  @R2 @S-05
  Scenario: S-5 Bay and technician must both be free for the whole service, not just part of it
    Given the service "Major Service" takes 120 minutes and needs the skill "General"
    And bay "Bay A" can do "Major Service"
    And technician "Xavier" works from 10:00 to 17:00 and has the skill "General"
    And technician "Zoe" works from 08:00 to 17:00
    And bay "Bay A" and technician "Zoe" are already booked from 10:00 to 11:00
    When Anna books "Major Service" at 09:00
    Then the booking is refused because no suitable bay is free
    And the dealership has 1 appointment

  @R2 @S-08
  Scenario: S-8 A service cannot run past closing time
    Given the service "Major Service" takes 120 minutes
    And bay "Bay 1" can do "Major Service"
    And technician "Tom" works from 08:00 to 19:00
    When Anna books "Major Service" at 16:00
    Then the booking is refused because it is outside opening hours
    And the dealership has 0 appointments

  @R2
  Scenario: A service cannot start before opening time
    Given the service "Engine Diagnostics" takes 60 minutes
    And bay "Bay 1" can do "Engine Diagnostics"
    And technician "Tom" works from 07:00 to 17:00
    When Anna books "Engine Diagnostics" at 07:30
    Then the booking is refused because it is outside opening hours
    And the dealership has 0 appointments

  @R2 @S-09
  Scenario: S-9 A technician whose shift ends during the service cannot take it
    Given the service "Major Service" takes 120 minutes
    And bay "Bay 1" can do "Major Service"
    And technician "Tom" works from 08:00 to 12:00
    When Anna books "Major Service" at 11:00
    Then the booking is refused because no qualified technician is free
    And the dealership has 0 appointments

  @R2
  Scenario: A technician already working on another appointment cannot take a second one
    Given the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And bay "Bay 2" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And bay "Bay 1" and technician "Tom" are already booked from 09:00 to 10:30
    When Anna books "Periodic Service" at 09:30
    Then the booking is refused because no qualified technician is free
    And the dealership has 1 appointment
    # Bay 2 is free, so only Tom's existing appointment can block this booking.

  @R2
  Scenario: A technician must have every skill the service needs, not just one
    Given the service "Hybrid Service" takes 60 minutes and needs the skills "EV High Voltage" and "General"
    And bay "Bay 1" can do "Hybrid Service"
    And technician "Tom" works from 08:00 to 17:00 and has the skill "General"
    When Anna books "Hybrid Service" at 09:00
    Then the booking is refused because no qualified technician is free
    And the dealership has 0 appointments

  @R2
  Scenario: An overlap of a single minute is still an overlap
    Given the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And bay "Bay 1" and technician "Tom" are already booked from 08:30 to 10:01
    When Anna books "Periodic Service" at 10:00
    Then the booking is refused because no suitable bay is free
    And the dealership has 1 appointment

  @R2 @S-15
  Scenario: S-15 A vehicle cannot be in two appointments at once
    Given the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And bay "Bay 2" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And technician "Tina" works from 08:00 to 17:00
    And Anna's car is already booked from 09:00 to 10:30 in "Bay 1" with "Tom"
    When Anna books "Periodic Service" at 10:00
    Then the booking is refused because the vehicle is already booked at that time
    And the dealership has 1 appointment
