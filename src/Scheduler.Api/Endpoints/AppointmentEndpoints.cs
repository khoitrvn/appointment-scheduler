using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Scheduler.Api.Contracts;
using Scheduler.Api.Security;

namespace Scheduler.Api.Endpoints;

/// <summary>
/// Endpoint skeleton: the contract (routes, headers, status codes) is fixed so the OpenAPI spec
/// can be generated; handlers return 501 until BookAppointmentHandler is implemented.
/// </summary>
internal static class AppointmentEndpoints
{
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

    private static Results<Created<AppointmentResponse>, ProblemHttpResult> BookAppointment(
        Guid dealershipId,
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey,
        BookAppointmentRequest request) => NotImplemented();

    private static Results<Ok<AppointmentResponse>, ProblemHttpResult> GetAppointment(Guid dealershipId, Guid appointmentId) => NotImplemented();

    private static ProblemHttpResult NotImplemented() =>
        TypedResults.Problem(statusCode: StatusCodes.Status501NotImplemented, title: "Not implemented yet");
}
