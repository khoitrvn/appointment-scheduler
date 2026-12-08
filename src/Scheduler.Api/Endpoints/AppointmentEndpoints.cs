using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NodaTime;
using Scheduler.Api.Contracts;
using Scheduler.Api.Security;
using Scheduler.Application.Abstractions;
using Scheduler.Application.Booking;
using Scheduler.Domain.Scheduling;

namespace Scheduler.Api.Endpoints;

/// <summary>
/// HTTP adapter only: binds the request, calls the use case, maps the result to a status code.
/// No booking rule lives here (CLAUDE.md, Clean Architecture).
/// </summary>
internal static class AppointmentEndpoints
{
    public const string ReplayedHeader = "Idempotent-Replayed";

    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/dealerships/{dealershipId:guid}/appointments")
            .WithTags("Appointments")
            .RequireApiKey()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/", BookAppointment)
            .WithName("BookAppointment")
            .WithSummary("Book an Appointment: an eligible ServiceBay and a qualified Technician must both be free for the whole ServiceWindow.")
            .Produces<AppointmentResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{appointmentId:guid}", GetAppointment)
            .WithName("GetAppointment")
            .WithSummary("Get one Appointment of the Dealership.")
            .Produces<AppointmentResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Results<Created<AppointmentResponse>, ValidationProblem, ProblemHttpResult>> BookAppointment(
        Guid dealershipId,
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey,
        BookAppointmentRequest request,
        BookAppointmentHandler handler,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var errors = Validate(idempotencyKey, request);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var result = await handler.HandleAsync(
            new BookAppointmentCommand(
                dealershipId, idempotencyKey, request.ServiceTypeId, request.CustomerId, request.VehicleId,
                Instant.FromDateTimeOffset(request.DesiredStartTime)),
            cancellationToken);

        if (result.Appointment is { } appointment)
        {
            if (result.Replayed)
            {
                http.Response.Headers[ReplayedHeader] = "true";
            }

            return TypedResults.Created(
                $"/api/v1/dealerships/{appointment.DealershipId}/appointments/{appointment.Id}",
                ToResponse(appointment));
        }

        return result.Rejection is { } rejection ? Refused(rejection) : Failed(result.Failure!.Value);
    }

    private static async Task<Results<Ok<AppointmentResponse>, ProblemHttpResult>> GetAppointment(
        Guid dealershipId, Guid appointmentId, GetAppointmentHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(dealershipId, appointmentId, cancellationToken) is { } appointment
            ? TypedResults.Ok(ToResponse(appointment))
            : Problem(StatusCodes.Status404NotFound, "Appointment not found", "APPOINTMENT_NOT_FOUND");

    private static Dictionary<string, string[]> Validate(Guid idempotencyKey, BookAppointmentRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (idempotencyKey == Guid.Empty)
        {
            errors["Idempotency-Key"] = ["Must be a non-empty UUID."];
        }

        if (request.ServiceTypeId == Guid.Empty)
        {
            errors[nameof(request.ServiceTypeId)] = ["Required."];
        }

        if (request.CustomerId == Guid.Empty)
        {
            errors[nameof(request.CustomerId)] = ["Required."];
        }

        if (request.VehicleId == Guid.Empty)
        {
            errors[nameof(request.VehicleId)] = ["Required."];
        }

        if (request.DesiredStartTime == default)
        {
            errors[nameof(request.DesiredStartTime)] = ["Required, with a UTC offset."];
        }

        return errors;
    }

    /// <summary>Refused by the schedule: 409 when the time is valid but taken, 422 when it can never work.</summary>
    private static ProblemHttpResult Refused(RejectionReason reason) => reason switch
    {
        RejectionReason.InThePast => Problem(StatusCodes.Status422UnprocessableEntity, "DesiredStartTime is in the past", "IN_THE_PAST"),
        RejectionReason.OutsideOpeningHours => Problem(StatusCodes.Status422UnprocessableEntity, "The ServiceWindow is outside OpeningHours", "OUTSIDE_OPENING_HOURS"),
        RejectionReason.VehicleAlreadyBooked => Problem(StatusCodes.Status409Conflict, "The Vehicle already has an overlapping Appointment", "VEHICLE_ALREADY_BOOKED"),
        RejectionReason.NoEligibleBay => Problem(StatusCodes.Status409Conflict, "No eligible ServiceBay is free for the whole ServiceWindow", "NO_ELIGIBLE_BAY"),
        RejectionReason.NoQualifiedTechnician => Problem(StatusCodes.Status409Conflict, "No qualified Technician is free for the whole ServiceWindow", "NO_QUALIFIED_TECHNICIAN"),
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    private static ProblemHttpResult Failed(BookingFailure failure) => failure switch
    {
        BookingFailure.DealershipNotFound => Problem(StatusCodes.Status404NotFound, "Dealership not found", "DEALERSHIP_NOT_FOUND"),
        BookingFailure.ServiceTypeNotFound => Problem(StatusCodes.Status404NotFound, "ServiceType not found", "SERVICE_TYPE_NOT_FOUND"),
        BookingFailure.CustomerNotFound => Problem(StatusCodes.Status404NotFound, "Customer not found in this Dealership", "CUSTOMER_NOT_FOUND"),
        BookingFailure.VehicleNotFound => Problem(StatusCodes.Status404NotFound, "Vehicle not found in this Dealership", "VEHICLE_NOT_FOUND"),
        BookingFailure.IdempotencyKeyReused => Problem(StatusCodes.Status422UnprocessableEntity, "Idempotency-Key was already used for a different request", "IDEMPOTENCY_KEY_REUSED"),
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
    };

    private static ProblemHttpResult Problem(int status, string title, string reason) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["reason"] = reason });

    private static AppointmentResponse ToResponse(AppointmentDetails a) => new(
        a.Id,
        a.DealershipId,
        a.CustomerId,
        a.VehicleId,
        new ServiceTypeSummary(a.ServiceTypeId, a.ServiceTypeCode),
        new ServiceWindowDto(a.ServiceStart.ToDateTimeOffset(), a.ServiceEnd.ToDateTimeOffset()),
        new ResourceSummary(a.ServiceBayId, a.ServiceBayName),
        new ResourceSummary(a.TechnicianId, a.TechnicianName),
        a.CreatedAt.ToDateTimeOffset());
}
