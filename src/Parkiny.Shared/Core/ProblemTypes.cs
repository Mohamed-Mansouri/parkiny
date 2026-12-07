namespace Parkiny.Shared.Core;

/// <summary>Values of the problem details <c>type</c> field (contracts/api.md).</summary>
public static class ProblemTypes
{
    public const string Validation = "validation";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string AccountSuspended = "account_suspended";
    public const string AlreadyOnboarded = "already_onboarded";
    public const string DuplicatePlate = "duplicate_plate";
    public const string SelfActionForbidden = "self_action_forbidden";
    public const string LastAdmin = "last_admin";
}
