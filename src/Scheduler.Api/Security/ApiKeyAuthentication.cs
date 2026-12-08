using Microsoft.AspNetCore.Http.HttpResults;

namespace Scheduler.Api.Security;

/// <summary>
/// Simplest possible authentication: the caller must send a known key in the X-Api-Key header.
/// Authentication only, no authorization yet (a key is not tied to a Dealership).
/// Keys come from configuration (Auth:ApiKeys). Production would sit behind an API gateway with OAuth2.
/// </summary>
internal static class ApiKeyAuthentication
{
    public const string HeaderName = "X-Api-Key";

    public static RouteGroupBuilder RequireApiKey(this RouteGroupBuilder group) =>
        group.AddEndpointFilter(async (context, next) =>
        {
            var keys = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()
                .GetSection("Auth:ApiKeys").Get<string[]>() ?? [];
            var sent = context.HttpContext.Request.Headers[HeaderName].ToString();

            if (string.IsNullOrEmpty(sent) || !keys.Contains(sent, StringComparer.Ordinal))
            {
                return Unauthorized();
            }

            return await next(context);
        });

    private static ProblemHttpResult Unauthorized() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Missing or unknown API key");
}
