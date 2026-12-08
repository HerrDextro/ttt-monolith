namespace Cube4.Api.Options;

public sealed class GameOptions
{
    public const string Section = "Game";

    /// <summary>Seconds a disconnected player has to come back.</summary>
    public int GraceSeconds { get; set; } = 60;

    /// <summary>Pause before a bot moves.</summary>
    public int BotDelayMs { get; set; } = 500;

    /// <summary>Seconds an adjourn proposal stays open.</summary>
    public int AdjournProposalSeconds { get; set; } = 60;

    /// <summary>Days an adjourned game may wait before it expires.</summary>
    public int AdjournedExpiryDays { get; set; } = 7;

    /// <summary>Minutes a waiting room may sit idle before it closes.</summary>
    public int WaitingIdleMinutes { get; set; } = 30;
}

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public int BcryptWorkFactor { get; set; } = 11;

    public int TokenHours { get; set; } = 12;

    public string Issuer { get; set; } = "cube4";
}
