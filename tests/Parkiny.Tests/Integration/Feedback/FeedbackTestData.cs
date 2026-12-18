using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The people of an M4 scenario (006 T009): a Driver, the Owner of the parking, another Owner, another Driver, an
/// Administrator and a suspended Driver.
/// </summary>
public sealed record FeedbackActors(
    SeededDriver Driver,
    Guid Owner,
    Guid OtherOwner,
    SeededDriver OtherDriver,
    Guid Admin,
    SeededDriver SuspendedDriver);

/// <summary>
/// Seeds 006's data directly in the core, builder, bookings and feedback tables: one booking in each of the eight
/// <see cref="BookingStatus"/> states, reviews and complaints. "Now" is <see cref="BookingTestData.Now"/>: set the
/// factory's clock to it first (<c>api.Clock.Set(BookingTestData.Now)</c>), because the display status of a booking
/// depends on it (<see cref="BookingRules.StatusAt"/>).
/// </summary>
public static class FeedbackTestData
{
    /// <summary>The eight display statuses, in a stable order, for the theories that run over all of them.</summary>
    public static readonly BookingStatus[] EveryStatus = Enum.GetValues<BookingStatus>();

    public static TheoryData<BookingStatus> EveryStatusData()
    {
        var data = new TheoryData<BookingStatus>();
        foreach (var status in EveryStatus)
        {
            data.Add(status);
        }

        return data;
    }

    /// <summary>Only an <see cref="BookingStatus.Ended"/> booking can be reviewed (FR-001).</summary>
    public static bool IsReviewable(BookingStatus status) => status == BookingStatus.Ended;

    /// <summary>Seeds the six actors: active unless said otherwise (the suspended Driver has the Driver role).</summary>
    public static async Task<FeedbackActors> SeedActorsAsync(this ParkinyApiFactory api)
    {
        var driver = await api.SeedDriverAsync("Sami Ben Ali", UserStatus.Active, "111TU1111");
        var owner = await api.SeedUserAsync([Role.ParkingOwner]);
        var otherOwner = await api.SeedUserAsync([Role.ParkingOwner]);
        var otherDriver = await api.SeedDriverAsync("Leila Trabelsi", UserStatus.Active, "222TU2222");
        var admin = await api.SeedUserAsync([Role.Administrator]);
        var suspended = await api.SeedDriverAsync("Karim Suspendu", UserStatus.Suspended, "333TU3333");
        return new FeedbackActors(driver, owner, otherOwner, otherDriver, admin, suspended);
    }

    /// <summary>
    /// One booking of <paramref name="driver"/> in each of the eight statuses at <see cref="BookingTestData.Now"/>, each on
    /// its own space (A01 to A09 of the default parking), keyed by the status it shows.
    /// </summary>
    public static async Task<IReadOnlyDictionary<BookingStatus, Booking>> SeedBookingsInEveryStatusAsync(
        this ParkinyApiFactory api, TestParking parking, SeededDriver driver)
    {
        var now = BookingTestData.Now.UtcDateTime;
        var hour = TimeSpan.FromHours(1);
        var day = TimeSpan.FromDays(1);

        // (display status, stored state, start, end, payment deadline)
        (BookingStatus Status, BookingState State, DateTime Start, DateTime End, DateTime? Due)[] plan =
        [
            (BookingStatus.Upcoming, BookingState.Confirmed, now + day, now + day + (2 * hour), null),
            (BookingStatus.Current, BookingState.Confirmed, now - hour, now + hour, null),
            (BookingStatus.CheckedIn, BookingState.CheckedIn, now - hour, now + hour, null),
            (BookingStatus.Ended, BookingState.CheckedIn, now - (3 * hour), now - hour, null),
            (BookingStatus.NoShow, BookingState.Confirmed, now - (3 * hour), now - hour, null),
            (BookingStatus.Cancelled, BookingState.Cancelled, now + day, now + day + (2 * hour), null),
            (BookingStatus.AwaitingPayment, BookingState.Pending, now + day, now + day + (2 * hour), now + TimeSpan.FromMinutes(10)),
            (BookingStatus.Expired, BookingState.Expired, now + day, now + day + (2 * hour), null),
        ];

        var spaces = parking.Spaces.Where(s => !s.OutOfService).ToList();
        var seeded = new Dictionary<BookingStatus, Booking>();
        for (var i = 0; i < plan.Length; i++)
        {
            var (status, state, start, end, due) = plan[i];
            seeded[status] = await api.SeedBookingAsync(parking, spaces[i], driver, start, end, state, paymentDueUtc: due);
        }

        return seeded;
    }

    /// <summary>Stores a review of <paramref name="booking"/> directly (no rule is checked).</summary>
    public static async Task<Review> SeedReviewAsync(
        this ParkinyApiFactory api,
        Booking booking,
        int stars = 4,
        string? comment = "Très bien",
        bool hidden = false,
        DateTimeOffset? createdAt = null,
        Guid? authorId = null)
    {
        var review = new Review
        {
            Id = Guid.NewGuid(),
            BookingId = booking.Id,
            ParkingId = booking.ParkingId,
            AuthorId = authorId ?? booking.DriverId,
            Stars = stars,
            Comment = comment,
            BookingStartUtc = booking.StartUtc,
            BookingEndUtc = booking.EndUtc,
            CreatedAt = createdAt ?? BookingTestData.Now,
            IsHidden = hidden,
        };
        await using var db = api.Sql.CreateFeedbackDbContext();
        db.Reviews.Add(review);
        await db.SaveChangesAsync();
        return review;
    }

    /// <summary>Stores a review for a parking without a real booking (a fresh booking id), for the rating checks.</summary>
    public static async Task<Review> SeedReviewForParkingAsync(
        this ParkinyApiFactory api, Guid parkingId, int stars, string? comment = null, bool hidden = false, DateTimeOffset? createdAt = null)
    {
        var review = new Review
        {
            Id = Guid.NewGuid(),
            BookingId = Guid.NewGuid(),
            ParkingId = parkingId,
            AuthorId = Guid.NewGuid(),
            Stars = stars,
            Comment = comment,
            BookingStartUtc = BookingTestData.Now.UtcDateTime.AddHours(-3),
            BookingEndUtc = BookingTestData.Now.UtcDateTime.AddHours(-1),
            CreatedAt = createdAt ?? BookingTestData.Now,
            IsHidden = hidden,
        };
        await using var db = api.Sql.CreateFeedbackDbContext();
        db.Reviews.Add(review);
        await db.SaveChangesAsync();
        return review;
    }

    /// <summary>Stores a complaint of <paramref name="booking"/> directly.</summary>
    public static async Task<Complaint> SeedComplaintAsync(
        this ParkinyApiFactory api,
        Booking booking,
        ComplaintCategory category = ComplaintCategory.Other,
        ComplaintStatus status = ComplaintStatus.Open,
        string description = "La place était occupée.",
        DateTimeOffset? createdAt = null)
    {
        var complaint = new Complaint
        {
            Id = Guid.NewGuid(),
            BookingId = booking.Id,
            ParkingId = booking.ParkingId,
            DriverId = booking.DriverId,
            Category = category,
            Description = description,
            Status = status,
            BookingStartUtc = booking.StartUtc,
            BookingEndUtc = booking.EndUtc,
            CreatedAt = createdAt ?? BookingTestData.Now,
        };
        await using var db = api.Sql.CreateFeedbackDbContext();
        db.Complaints.Add(complaint);
        await db.SaveChangesAsync();
        return complaint;
    }
}
