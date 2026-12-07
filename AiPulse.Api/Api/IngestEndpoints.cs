using AiPulse.Application.Interfaces;
using Microsoft.Extensions.Primitives;

namespace AiPulse.Api.Api;

public static class IngestEndpoints
{
    public static IEndpointRouteBuilder MapIngestEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ingest/refresh", async (
            HttpContext context,
            IConfiguration config,
            ITrendRefreshJob job,
            CancellationToken cancellationToken) =>
        {
            var expected = config["RedditIngest:Secret"] ?? string.Empty;
            context.Request.Headers.TryGetValue("X-Ingest-Secret", out StringValues provided);

            if (string.IsNullOrEmpty(expected) || provided.ToString() != expected)
                return Results.Unauthorized();

            var result = await job.ExecuteAsync(cancellationToken);
            return result.Sources.Any(source => source.Succeeded)
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status502BadGateway);
        })
        .RequireRateLimiting("api");

        return app;
    }
}
