namespace Scheduler.IntegrationTests;

/// <summary>
/// The booking meter is process-wide, so a test that counts its measurements must not run in parallel
/// with another test that books. Classes in this collection run one after the other.
/// </summary>
internal static class MeterSensitive
{
    public const string Name = "Meter-sensitive (serial)";
}
