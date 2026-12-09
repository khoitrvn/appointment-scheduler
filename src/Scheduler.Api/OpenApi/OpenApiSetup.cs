using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NodaTime;
using Scalar.AspNetCore;
using Scheduler.Api.Security;
using Scheduler.Infrastructure.Persistence;

namespace Scheduler.Api.OpenApi;

/// <summary>
/// OpenAPI contract details (API key scheme) and, in Development only, demo values so the Scalar UI
/// is ready to send: the seeded dealership, ids and a booking time on the next Monday.
/// </summary>
internal static class OpenApiSetup
{
    private const string ApiKeyScheme = "ApiKey";
    private const string DevApiKey = "dev-api-key";

    public static IServiceCollection AddSchedulerOpenApi(this IServiceCollection services, IHostEnvironment environment) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = ApiKeyAuthentication.HeaderName,
                    Description = "API key of the calling application.",
                };
                return Task.CompletedTask;
            });

            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.RelativePath?.StartsWith("api/", StringComparison.Ordinal) == true)
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(ApiKeyScheme, context.Document)] = [],
                    });
                }

                return Task.CompletedTask;
            });

            if (environment.IsDevelopment())
            {
                options.AddOperationTransformer((operation, _, _) =>
                {
                    AddDemoExamples(operation);
                    return Task.CompletedTask;
                });
            }
        });

    public static WebApplication MapSchedulerApiReference(this WebApplication app)
    {
        app.MapScalarApiReference(options => options
            .AddPreferredSecuritySchemes(ApiKeyScheme)
            .AddApiKeyAuthentication(ApiKeyScheme, key => key.WithValue(DevApiKey)));
        return app;
    }

    private static void AddDemoExamples(OpenApiOperation operation)
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            parameter.Example = parameter.Name switch
            {
                "dealershipId" => JsonValue.Create(DemoData.DealershipId.ToString()),
                "Idempotency-Key" => JsonValue.Create(Guid.NewGuid().ToString()),
                _ => parameter.Example,
            };
        }

        if (operation.RequestBody?.Content?.TryGetValue("application/json", out var body) == true)
        {
            body.Example = new JsonObject
            {
                ["serviceTypeId"] = DemoData.EvBatteryCheckId.ToString(),
                ["customerId"] = DemoData.CustomerId.ToString(),
                ["vehicleId"] = DemoData.VehicleId.ToString(),
                ["desiredStartTime"] = NextMondayAtNine(),
            };
        }
    }

    // Demo dealership is in Europe/London; technician shifts are seeded for the next 60 days.
    private static string NextMondayAtNine()
    {
        var zone = DateTimeZoneProviders.Tzdb["Europe/London"];
        var today = SystemClock.Instance.GetCurrentInstant().InZone(zone).Date;
        var monday = today.With(DateAdjusters.Next(IsoDayOfWeek.Monday));
        return monday.At(new LocalTime(9, 0)).InZoneStrictly(zone).ToDateTimeOffset().ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
    }
}
