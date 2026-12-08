Feature: Reject requests that can never succeed
  Requests in the past, or that point to a service, customer or vehicle the dealership
  does not know, are rejected with a clear answer.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car

  @S-13
  Scenario: S-13 A booking in the past is refused
    When Anna books "Periodic Service" at 09:00 on Monday 6 January 2020
    Then the booking is refused because the time is in the past

  @S-13
  Scenario: S-13 A service that does not exist is not found
    When Anna books a service that does not exist at 09:00
    Then the answer is "not found"

  @S-13
  Scenario: S-13 A vehicle the dealership does not know is not found
    When Anna books "Periodic Service" at 09:00 for a vehicle the dealership does not know
    Then the answer is "not found"

  @S-13
  Scenario: S-13 A customer the dealership does not know is not found
    When an unknown customer books "Periodic Service" at 09:00 for Anna's car
    Then the answer is "not found"

  @S-13
  Scenario: S-13 A vehicle registered at another dealership is not found
    Given the dealership "Hilltop Cars" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And customer "Ben" of "Hilltop Cars" owns a car
    When Ben books "Periodic Service" at 09:00
    Then the answer is "not found"

  Scenario: A booking without a request key is rejected as invalid
    When Anna books "Periodic Service" at 09:00 without a request key
    Then the answer is "invalid request"
