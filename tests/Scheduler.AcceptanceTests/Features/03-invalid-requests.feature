Feature: Reject requests that can never succeed
  Requests from unknown callers, requests in the past, or requests that point to a service,
  customer or vehicle the dealership does not know, are rejected with a clear answer.
  Callers only need a valid API key (authentication). Which dealerships a key may use
  (authorization) is not specified yet.

  Background:
    Given the dealership "Riverside Motors" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And the service "Periodic Service" takes 90 minutes
    And bay "Bay 1" can do "Periodic Service"
    And technician "Tom" works from 08:00 to 17:00
    And customer "Anna" owns a car

  @R1 @S-13
  Scenario: S-13 A booking in the past is refused
    When Anna books "Periodic Service" at 09:00 on Monday 6 January 2020
    Then the booking is refused because the time is in the past

  @R1 @S-13
  Scenario: S-13 A service that does not exist is not found
    When Anna books a service that does not exist at 09:00
    Then the answer is "not found"

  @R1 @S-13
  Scenario: S-13 A vehicle the dealership does not know is not found
    When Anna books "Periodic Service" at 09:00 for a vehicle the dealership does not know
    Then the answer is "not found"

  @R1 @S-13
  Scenario: S-13 A customer the dealership does not know is not found
    When an unknown customer books "Periodic Service" at 09:00 for Anna's car
    Then the answer is "not found"

  @R1 @S-13
  Scenario: S-13 A vehicle registered at another dealership is not found
    Given the dealership "Hilltop Cars" in "Europe/London" is open from 08:00 to 17:00, Monday to Saturday
    And customer "Ben" of "Hilltop Cars" owns a car
    When Ben books "Periodic Service" at 09:00
    Then the answer is "not found"

  @R1
  Scenario: A booking without a request key is rejected as invalid
    When Anna books "Periodic Service" at 09:00 without a request key
    Then the answer is "invalid request"

  @R1
  Scenario: A caller without an API key is not let in
    When Anna books "Periodic Service" at 09:00 without an API key
    Then the answer is "not authenticated"
    And the dealership has 0 appointments

  @R1
  Scenario: A caller with an unknown API key is not let in
    When Anna books "Periodic Service" at 09:00 with an unknown API key
    Then the answer is "not authenticated"
    And the dealership has 0 appointments
