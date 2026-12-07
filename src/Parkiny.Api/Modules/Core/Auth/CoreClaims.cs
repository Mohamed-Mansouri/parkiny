namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>Claim types used by the shared core. The cookie only carries identity claims; roles
/// and status are added from the database on each request (research.md R4).</summary>
public static class CoreClaims
{
    /// <summary>Parkiny user id (guid). Present once the account exists.</summary>
    public const string UserId = "parkiny:uid";

    /// <summary>Marks an onboarding session: Google identity, no Parkiny account yet (R3).</summary>
    public const string Onboarding = "parkiny:onboarding";

    /// <summary>Google <c>sub</c> of an onboarding session.</summary>
    public const string GoogleSubject = "parkiny:gsub";

    /// <summary>Google email of an onboarding session.</summary>
    public const string Email = "parkiny:email";

    /// <summary>Google display name of an onboarding session.</summary>
    public const string Name = "parkiny:name";

    /// <summary>Account status loaded from the database (<c>Active</c> / <c>Suspended</c>).</summary>
    public const string Status = "parkiny:status";

    /// <summary>Authentication type of the identity added by <see cref="CoreClaimsTransformation"/>.</summary>
    public const string DatabaseIdentity = "parkiny-db";
}
