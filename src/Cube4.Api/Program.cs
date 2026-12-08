using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using Cube4.Api.Background;
using Cube4.Api.Dtos;
using Cube4.Api.Endpoints;
using Cube4.Api.Events;
using Cube4.Api.Options;
using Cube4.Api.Persistence;
using Cube4.Api.Realtime;
using Cube4.Api.Serialization;
using Cube4.Api.Services;
using Cube4.Engine.Ai;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

// `Cube4.Api --healthcheck` is used by Docker: the chiseled image has no curl.
if (args.Contains("--healthcheck")) return await HealthCheck.RunAsync();

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
builder.Services.Configure<GameOptions>(builder.Configuration.GetSection(GameOptions.Section));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.Section));

// Singletons: things that must outlive a request.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<JwtKey>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<LiveGameRegistry>();
builder.Services.AddSingleton<LobbyFeed>();
builder.Services.AddSingleton<IGameEvents, InMemoryGameEvents>();
builder.Services.AddSingleton<BotTurnQueue>();
// Bots: register each model explicitly (no assembly scanning, so Native AOT keeps working).
builder.Services.AddSingleton<IAiPlayer, BlockerAi>();

// Scoped: everything else.
builder.Services.AddScoped<Db>();
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<RatingRepository>();
builder.Services.AddScoped<StatsRepository>();
builder.Services.AddScoped<RoomRepository>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<RoomService>();

builder.Services.AddHostedService<BotTurnService>();
builder.Services.AddHostedService<GameClockService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtKey, IOptions<AuthOptions>>((o, key, auth) =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = auth.Value.Issuer,
            ValidAudience = auth.Value.Issuer,
            IssuerSigningKey = key.Key,
            NameClaimType = Claims.Name,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.StatusCode = 429;
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(ctx.HttpContext.Response.Body,
            new ApiError("https://cube4.local/errors/rate_limited", "Too many requests. Slow down a little.", 429, "rate_limited"),
            AppJsonContext.Default.ApiError, ct);
    };

    static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    static string User(HttpContext c) => c.User.UserId() is var id and > 0 ? id.ToString() : Ip(c);
    var enabled = builder.Configuration.GetValue("RateLimits:Enabled", true);
    RateLimitPartition<string> Fixed(string key, int permits, TimeSpan window) => !enabled
        ? RateLimitPartition.GetNoLimiter(key)
        : RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = window,
            QueueLimit = 0,
        });

    o.AddPolicy(RateLimits.Login, c => Fixed(Ip(c), 5, TimeSpan.FromMinutes(1)));
    o.AddPolicy(RateLimits.Register, c => Fixed(Ip(c), 3, TimeSpan.FromHours(1)));
    o.AddPolicy(RateLimits.Join, c => Fixed(Ip(c), 10, TimeSpan.FromMinutes(1)));
    o.AddPolicy(RateLimits.Moves, c => Fixed(User(c), 4, TimeSpan.FromSeconds(1)));
    o.AddPolicy(RateLimits.Ai, c => Fixed(User(c), 10, TimeSpan.FromSeconds(1)));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var ip in (builder.Configuration["ForwardedHeaders:KnownProxy"] ?? "")
                 .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (IPAddress.TryParse(ip, out var address)) o.KnownProxies.Add(address);
    }
});

builder.Services.AddOpenApi();

var app = builder.Build();

// Database, password hasher and live games are ready before the first request.
await Migrations.ApplyAsync(Db.ConnectionString(app.Configuration), app.Logger);
PasswordHasher.Configure(app.Services.GetRequiredService<IOptions<AuthOptions>>().Value.BcryptWorkFactor);
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<RoomService>().RestoreAsync();
}

app.UseForwardedHeaders();
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    if (ctx.Request.Path.StartsWithSegments("/api"))
        h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Path.StartsWithSegments("/_app/immutable")
            ? "public, max-age=31536000, immutable"
            : "no-cache";
    },
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapAuthEndpoints();
app.MapMeEndpoints();
app.MapRoomEndpoints();
app.MapHistoryEndpoints();
app.MapAiEndpoints();
app.MapGet("/healthz", () => Results.Json(new HealthResponse("ok"), AppJsonContext.Default.HealthResponse))
    .WithTags("Health");
app.MapOpenApi("/openapi/{documentName}.json");

// Unknown API routes are 404s; every other path is the single-page app.
// (A normal catch-all route, not MapFallback: a second fallback would shadow the SPA fallback.)
app.Map("/api/{**rest}", () => new Failure(404, "not_found", "No such endpoint.").ToResult())
    .ExcludeFromDescription();
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

await app.RunAsync();
return 0;

internal static class HealthCheck
{
    public static async Task<int> RunAsync()
    {
        var port = (Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080").Split(';', ',')[0];
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var res = await http.GetAsync($"http://127.0.0.1:{port}/healthz");
            return res.IsSuccessStatusCode ? 0 : 1;
        }
        catch
        {
            return 1;
        }
    }
}

public partial class Program;
