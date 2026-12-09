namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Problem <c>type</c> codes added by M1 (contracts/api.md "Problem types added by M1"). The common
/// codes (<c>validation</c>, <c>not_found</c>…) are in <see cref="Core.ProblemTypes"/>.
/// </summary>
public static class BuilderProblemTypes
{
    /// <summary>409: publishing with missing items; the problem's <c>missing</c> lists them (<see cref="PublishMissing"/>).</summary>
    public const string PublishIncomplete = "publish_incomplete";

    /// <summary>409: unpublishing while M2 reports future bookings.</summary>
    public const string HasFutureBookings = "has_future_bookings";

    /// <summary>409: unpublishing a draft.</summary>
    public const string NotPublished = "not_published";

    /// <summary>409: deleting a published parking (unpublish first).</summary>
    public const string ParkingPublished = "parking_published";

    /// <summary>409: a layout save or level delete would remove booked spaces; <c>codes</c> lists them.</summary>
    public const string SpacesBooked = "spaces_booked";

    /// <summary>409: a layout save with codes already used in the parking; <c>codes</c> lists them.</summary>
    public const string DuplicateSpaceCode = "duplicate_space_code";

    /// <summary>Every M1 code, in the order of contracts/api.md.</summary>
    public static readonly IReadOnlyList<string> All =
        [PublishIncomplete, HasFutureBookings, NotPublished, ParkingPublished, SpacesBooked, DuplicateSpaceCode];
}

/// <summary>Items a <c>publish_incomplete</c> problem can list in <c>missing</c> (research.md B14).</summary>
public static class PublishMissing
{
    public const string Name = "name";
    public const string Address = "address";
    public const string Location = "location";
    public const string OpeningHours = "opening_hours";
    public const string InServiceSpace = "in_service_space";
    public const string Entrance = "entrance";

    public static readonly IReadOnlyList<string> All = [Name, Address, Location, OpeningHours, InServiceSpace, Entrance];
}
