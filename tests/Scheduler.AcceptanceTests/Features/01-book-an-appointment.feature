Feature: Book a service appointment
  A customer or service advisor books a service for a vehicle at a chosen time.
  The booking is confirmed only if a bay that can do the service and a technician
  with the right skills are both free for the whole service, and the appointment is saved.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And customer "Anna" owns a car

  @S-01
  Scenario: S-1 A free bay and a free technician give a confirmed appointment
    Given bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    When Anna books "Periodic Service" at 09:00
    Then the booking is confirmed with:
      | customer   | Anna             |
      | vehicle    | Anna's car       |
      | service    | Periodic Service |
      | time       | 09:00 to 10:30   |
      | bay        | Bay 1            |
      | technician | Tom              |
    And the dealership has 1 appointment

  @S-01 @extension
  Scenario: S-1 Other systems are told about the new appointment
    Given bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    When Anna books "Periodic Service" at 09:00
    Then the booking is confirmed
    And an "AppointmentBooked" event is recorded for other systems

  @S-04
  Scenario: S-4 Only a bay equipped for the service is used
    Given the service "Wheel Alignment" takes 60 minutes
    And bay "Bay A" can do "Periodic Service"
    And bay "Bay B" can do "Wheel Alignment"
    And technician "Tom" works from 08:00 to 17:00
    When Anna books "Wheel Alignment" at 09:00
    Then the booking is confirmed
    And the appointment is in "Bay B"

  @S-10
  Scenario: S-10 A booking may start exactly when the previous one ends
    Given bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And bay "Bay 1" and technician "Tom" are already booked from 08:30 to 10:00
    When Anna books "Periodic Service" at 10:00
    Then the booking is confirmed with:
      | time       | 10:00 to 11:30 |
      | bay        | Bay 1          |
      | technician | Tom            |

  @S-14
  Scenario: S-14 A confirmed appointment can be looked up later
    Given bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And Anna has booked "Periodic Service" at 09:00
    When the appointment is looked up
    Then the appointment shows:
      | customer   | Anna             |
      | vehicle    | Anna's car       |
      | service    | Periodic Service |
      | time       | 09:00 to 10:30   |
      | bay        | Bay 1            |
      | technician | Tom              |

  @S-14
  Scenario: S-14 An appointment that does not exist is not found
    When an appointment that does not exist is looked up
    Then the answer is "not found"

  @S-14
  Scenario: S-14 A dealership cannot see another dealership's appointments
    Given the dealership "Hilltop Cars" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And Anna has booked "Periodic Service" at 09:00
    When "Hilltop Cars" looks up the appointment
    Then the answer is "not found"
