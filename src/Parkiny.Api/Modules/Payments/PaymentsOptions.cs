namespace Parkiny.Api.Modules.Payments;

/// <summary>
/// The <c>Payments</c> configuration section (005 contracts/gateway.md "Configuration"). ClicToPay's user
/// name and password come only from user-secrets or environment variables, never from appsettings files.
/// </summary>
public sealed class PaymentsOptions
{
    public const string Section = "Payments";
    public const string SimulatorProvider = "Simulator";
    public const string ClicToPayProvider = "ClicToPay";

    /// <summary><c>Simulator</c> (default) or <c>ClicToPay</c>.</summary>
    public string Provider { get; set; } = SimulatorProvider;

    /// <summary>Runs the background sweep (expiry, settling, refund retries); false in the test host.</summary>
    public bool WorkerEnabled { get; set; } = true;

    /// <summary>How long a new booking is held for payment (FR-013).</summary>
    public int HoldMinutes { get; set; } = 15;

    public ClicToPaySettings ClicToPay { get; set; } = new();

    public SimulatorSettings Simulator { get; set; } = new();

    /// <summary>The settings ClicToPay can't work without, by configuration key, when they are empty.</summary>
    public IReadOnlyList<string> MissingClicToPaySettings()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(ClicToPay.UserName))
        {
            missing.Add($"{Section}:ClicToPay:{nameof(ClicToPaySettings.UserName)}");
        }

        if (string.IsNullOrWhiteSpace(ClicToPay.Password))
        {
            missing.Add($"{Section}:ClicToPay:{nameof(ClicToPaySettings.Password)}");
        }

        return missing;
    }
}

/// <summary><c>Payments:ClicToPay</c>: the address defaults to ClicToPay's test environment (FR-023).</summary>
public sealed class ClicToPaySettings
{
    public string BaseUrl { get; set; } = "https://test.clictopay.com/payment/rest/";

    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>Merchant user name: user-secrets only.</summary>
    public string? UserName { get; set; }

    /// <summary>Merchant password: user-secrets only.</summary>
    public string? Password { get; set; }
}

/// <summary><c>Payments:Simulator</c>.</summary>
public sealed class SimulatorSettings
{
    /// <summary>Makes every simulated refund fail, to test the retries of FR-033.</summary>
    public bool FailRefunds { get; set; }
}
