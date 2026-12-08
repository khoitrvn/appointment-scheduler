using Scheduler.Application.Abstractions;

namespace Scheduler.Application.Booking;

/// <summary>Use case "get an appointment by id" (FR-6). Read only, no lock.</summary>
public sealed class GetAppointmentHandler(IAppointmentReader appointments)
{
    public Task<AppointmentDetails?> HandleAsync(Guid dealershipId, Guid appointmentId, CancellationToken cancellationToken) =>
        appointments.FindAsync(dealershipId, appointmentId, cancellationToken);
}
