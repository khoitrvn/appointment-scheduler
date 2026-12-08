namespace Scheduler.AcceptanceTests.Scenarios;

/// <summary>RejectionReason codes from docs/design/system-design.md, section 2.</summary>
internal static class Reasons
{
    public const string InThePast = "IN_THE_PAST";
    public const string OutsideOpeningHours = "OUTSIDE_OPENING_HOURS";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string NoEligibleBay = "NO_ELIGIBLE_BAY";
    public const string NoQualifiedTechnician = "NO_QUALIFIED_TECHNICIAN";
    public const string VehicleAlreadyBooked = "VEHICLE_ALREADY_BOOKED";
}
