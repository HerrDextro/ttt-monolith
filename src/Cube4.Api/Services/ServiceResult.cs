using Cube4.Api.Dtos;
using Cube4.Api.Serialization;

namespace Cube4.Api.Services;

/// <summary>An API error: HTTP status, machine-readable code and a human-readable message.</summary>
public sealed record Failure(int Status, string Code, string Message)
{
    public IResult ToResult() => Results.Json(
        new ApiError($"https://cube4.local/errors/{Code}", Message, Status, Code),
        AppJsonContext.Default.ApiError,
        contentType: "application/problem+json",
        statusCode: Status);

    public static Failure BadRequest(string code, string message) => new(400, code, message);
    public static Failure Unauthorized(string code, string message) => new(401, code, message);
    public static Failure Forbidden(string code, string message) => new(403, code, message);
    public static Failure NotFound(string code, string message) => new(404, code, message);
    public static Failure Conflict(string code, string message) => new(409, code, message);
    public static Failure TooMany(string code, string message) => new(429, code, message);

    public static readonly Failure RoomNotFound = NotFound("room_not_found", "There is no room with that code.");
    public static readonly Failure NotSeated = Forbidden("not_seated", "You are not a player in this room.");
}

/// <summary>Either a value or a <see cref="Failure"/>.</summary>
public readonly struct Outcome<T>
{
    private Outcome(T? value, Failure? failure)
    {
        Value = value;
        Failure = failure;
    }

    public T? Value { get; }

    public Failure? Failure { get; }

    public bool Ok => Failure is null;

    public static implicit operator Outcome<T>(T value) => new(value, null);

    public static implicit operator Outcome<T>(Failure failure) => new(default, failure);
}

/// <summary>Marker for operations that return no value.</summary>
public readonly record struct Done;
