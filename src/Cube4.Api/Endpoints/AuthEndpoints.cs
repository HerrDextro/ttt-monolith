using Cube4.Api.Dtos;
using Cube4.Api.Serialization;
using Cube4.Api.Services;
using static Cube4.Api.Endpoints.EndpointHelpers;

namespace Cube4.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/register", async (RegisterRequest req, AuthService service) =>
                From(await service.RegisterAsync(req), AppJsonContext.Default.AuthResponse, 201))
            .RequireRateLimiting(RateLimits.Register)
            .Produces<AuthResponse>(201)
            .WithSummary("Create an account and get a token.");

        auth.MapPost("/login", async (LoginRequest req, AuthService service) =>
                From(await service.LoginAsync(req), AppJsonContext.Default.AuthResponse))
            .RequireRateLimiting(RateLimits.Login)
            .Produces<AuthResponse>()
            .WithSummary("Log in. Takes the same time whether or not the user exists.");
    }
}
