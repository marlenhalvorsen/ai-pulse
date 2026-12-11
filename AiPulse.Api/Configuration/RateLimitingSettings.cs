namespace AiPulse.Api.Configuration;

public sealed class RateLimitingSettings
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }

    public bool IsValid => PermitLimit > 0 && WindowSeconds > 0;
}
