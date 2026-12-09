namespace Parkiny.Api.Modules.Core.Data;

/// <summary>Kind of logged account action (data-model.md <c>AccountAction.Action</c>).</summary>
public enum AccountActionType
{
    RoleAdded,
    RoleRemoved,
    Suspended,
    Reactivated,
}

/// <summary>Append-only log row (data-model.md, table <c>core.AccountActions</c>, FR-030).</summary>
public sealed class AccountAction
{
    public long Id { get; set; }

    /// <summary>Who did it; <c>null</c> means System (bootstrap promotion, R3).</summary>
    public Guid? ActorUserId { get; set; }

    public Guid TargetUserId { get; set; }

    public AccountActionType Action { get; set; }

    /// <summary>Role name for role actions, empty otherwise.</summary>
    public string Detail { get; set; } = "";

    public DateTimeOffset At { get; set; }
}
