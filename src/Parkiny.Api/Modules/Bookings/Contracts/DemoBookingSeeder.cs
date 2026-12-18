using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// M2's <see cref="IDemoBookingSeeder"/> (008 contracts/services.md, research.md R11). The pattern is the same every
/// run and depends only on the parking id: busy weekday mornings and Friday evenings (about 90 % of the spaces), a
/// moderate day, quiet nights (nothing). Each slot books an exact share of the spaces in service, so the occupancy of
/// a peak slot is known. About 8 % of the bookings are cancelled and 4 % expired: they are extra rows on the same
/// slot (a space can be booked again after a cancel), so they do not lower the occupancy. Rows are ordinary
/// <see cref="Booking"/>s of the parking's real spaces; they have no payment.
/// </summary>
public sealed class DemoBookingSeeder(
    BookingsDbContext db,
    IParkingDirectory directory,
    IHostEnvironment environment,
    TimeProvider time) : IDemoBookingSeeder
{
    private const int Days = 30;

    /// <summary>Per 100 active bookings: 8 ÷ 88 cancelled and 4 ÷ 88 expired give 8 % and 4 % of all rows.</summary>
    private const double CancelledShare = 8.0 / 88;
    private const double ExpiredShare = 4.0 / 88;

    /// <summary>Slots in Tunisia time with the share of the spaces they book (weekday / Friday / weekend).</summary>
    private static readonly Slot[] Slots =
    [
        new(7, 10, Weekday: 0.9, Friday: 0.9, Weekend: 0.3),
        new(11, 13, Weekday: 0.4, Friday: 0.4, Weekend: 0.4),
        new(14, 16, Weekday: 0.3, Friday: 0.3, Weekend: 0.3),
        new(18, 21, Weekday: 0.3, Friday: 0.9, Weekend: 0.3),
    ];

    public async Task<DemoSeedResult> SeedAsync(Guid parkingId, CancellationToken ct = default)
    {
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("Demo bookings can only be created in the Development environment.");
        }

        var spaces = await directory.GetSpacesAsync(parkingId, ct)
            ?? throw new InvalidOperationException("The parking is not published: it has no demo bookings to create.");
        var inService = spaces.Where(s => !s.OutOfService).ToList();
        if (inService.Count == 0)
        {
            throw new InvalidOperationException("The parking has no space in service.");
        }

        var now = time.GetUtcNow();
        var rows = Build(parkingId, inService, now);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var removed = await db.Bookings
            .Where(b => b.ParkingId == parkingId && b.DriverId == DemoBookings.DriverId && b.Plate.StartsWith(DemoBookings.PlatePrefix))
            .ExecuteDeleteAsync(ct);
        db.Bookings.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new DemoSeedResult(removed, rows.Count);
    }

    /// <summary>The five past sample bookings: AVIS-1…3 ended, AVIS-4 no-show, AVIS-5 cancelled; one day further back each.</summary>
    private static readonly BookingState[] PastStates =
        [BookingState.CheckedIn, BookingState.CheckedIn, BookingState.CheckedIn, BookingState.Confirmed, BookingState.Cancelled];

    public async Task<IReadOnlyList<PastDemoBooking>> SeedPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default)
    {
        RequireDevelopment();
        var spaces = await directory.GetSpacesAsync(parkingId, ct)
            ?? throw new InvalidOperationException("The parking is not published: it has no sample bookings to create.");
        var space = spaces.FirstOrDefault(s => !s.OutOfService)
            ?? throw new InvalidOperationException("The parking has no space in service.");

        var existing = await PastQuery(parkingId, driverId).AsNoTracking().ToListAsync(ct);
        var today = TunisTime.ToLocal(time.GetUtcNow().UtcDateTime).Date;
        var created = new List<Booking>();
        for (var i = 1; i <= PastStates.Length; i++)
        {
            var plate = $"{DemoBookings.PastPlatePrefix}{i}";
            if (existing.Any(b => b.Plate == plate))
            {
                continue;
            }

            var day = today.AddDays(-i); // always before today: the slot is over
            var row = New(parkingId, space, i, TunisTime.ToUtc(day.AddHours(10)), TunisTime.ToUtc(day.AddHours(12)), PastStates[i - 1]);
            row.DriverId = driverId;
            row.Plate = plate;
            if (row.CheckedInBy is not null)
            {
                row.CheckedInBy = driverId;
            }

            created.Add(row);
        }

        db.Bookings.AddRange(created);
        await db.SaveChangesAsync(ct);

        var nowUtc = time.GetUtcNow().UtcDateTime;
        return existing.Select(b => (Row: b, Created: false)).Concat(created.Select(b => (Row: b, Created: true)))
            .OrderBy(x => x.Row.Plate, StringComparer.Ordinal)
            .Select(x => new PastDemoBooking(x.Row.Id, x.Row.Plate, BookingRules.StatusAt(x.Row.Status, x.Row.StartUtc, x.Row.EndUtc, nowUtc), x.Created))
            .ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default)
    {
        RequireDevelopment();
        return await PastQuery(parkingId, driverId).Select(b => b.Id).ToListAsync(ct);
    }

    public Task<int> RemovePastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default)
    {
        RequireDevelopment();
        return PastQuery(parkingId, driverId).ExecuteDeleteAsync(ct);
    }

    private IQueryable<Booking> PastQuery(Guid parkingId, Guid driverId) =>
        db.Bookings.Where(b => b.ParkingId == parkingId && b.DriverId == driverId && b.Plate.StartsWith(DemoBookings.PastPlatePrefix));

    private void RequireDevelopment()
    {
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("Demo bookings can only be created in the Development environment.");
        }
    }

    private static List<Booking> Build(Guid parkingId, IReadOnlyList<PublishedSpace> spaces, DateTimeOffset now)
    {
        var random = new DemoRandom(parkingId);
        var rows = new List<Booking>();
        var windowStart = now.UtcDateTime.AddDays(-Days);
        var today = TunisTime.ToLocal(now.UtcDateTime).Date;

        for (var back = Days; back >= 0; back--)
        {
            var day = today.AddDays(-back);
            foreach (var slot in Slots)
            {
                var start = TunisTime.ToUtc(day.AddHours(slot.From));
                var end = TunisTime.ToUtc(day.AddHours(slot.To));
                if (start < windowStart || end > now.UtcDateTime)
                {
                    continue; // only past bookings inside the 30-day window
                }

                var booked = (int)Math.Round(spaces.Count * slot.ShareOn(day.DayOfWeek), MidpointRounding.AwayFromZero);
                foreach (var space in random.Pick(spaces, Math.Max(1, booked)))
                {
                    rows.Add(New(parkingId, space, rows.Count + 1, start, end, random.Next() < 0.5 ? BookingState.CheckedIn : BookingState.Confirmed));
                    if (random.Next() < CancelledShare)
                    {
                        rows.Add(New(parkingId, space, rows.Count + 1, start, end, BookingState.Cancelled));
                    }
                    else if (random.Next() < ExpiredShare)
                    {
                        rows.Add(New(parkingId, space, rows.Count + 1, start, end, BookingState.Expired));
                    }
                }
            }
        }

        return rows;
    }

    private static Booking New(Guid parkingId, PublishedSpace space, int number, DateTime start, DateTime end, BookingState state)
    {
        var created = new DateTimeOffset(DateTime.SpecifyKind(start.AddDays(-1), DateTimeKind.Utc));
        return new Booking
        {
            Id = Guid.NewGuid(),
            Code = CheckInCode.New(),
            DriverId = DemoBookings.DriverId,
            VehicleId = DemoBookings.VehicleId,
            Plate = $"{DemoBookings.PlatePrefix}{number:0000}",
            ParkingId = parkingId,
            LevelId = space.LevelId,
            SpaceId = space.Id,
            SpaceCode = space.Code,
            LevelName = space.LevelName,
            SpaceType = space.Type,
            StartUtc = DateTime.SpecifyKind(start, DateTimeKind.Utc),
            EndUtc = DateTime.SpecifyKind(end, DateTimeKind.Utc),
            Status = state,
            CreatedAt = created,
            PaymentDueUtc = state == BookingState.Expired ? created.UtcDateTime.AddMinutes(15) : null,
            CheckedInAt = state == BookingState.CheckedIn ? new DateTimeOffset(DateTime.SpecifyKind(start, DateTimeKind.Utc)) : null,
            CheckedInBy = state == BookingState.CheckedIn ? DemoBookings.DriverId : null,
            CancelledAt = state == BookingState.Cancelled ? created.AddHours(2) : null,
            CancelledBy = state == BookingState.Cancelled ? CancelledBy.Driver : null,
        };
    }

    private sealed record Slot(int From, int To, double Weekday, double Friday, double Weekend)
    {
        public double ShareOn(DayOfWeek day) => day switch
        {
            DayOfWeek.Saturday or DayOfWeek.Sunday => Weekend,
            DayOfWeek.Friday => Friday,
            _ => Weekday,
        };
    }

    /// <summary>SplitMix64 seeded by the parking id: the same sequence on every run and every machine.</summary>
    private sealed class DemoRandom(Guid seed)
    {
        private ulong state = BitConverter.ToUInt64(seed.ToByteArray(), 0) ^ BitConverter.ToUInt64(seed.ToByteArray(), 8);

        public double Next()
        {
            state += 0x9E3779B97F4A7C15UL;
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }

        /// <summary><paramref name="count"/> distinct items, chosen by a seeded shuffle.</summary>
        public List<T> Pick<T>(IReadOnlyList<T> items, int count)
        {
            var copy = items.ToList();
            for (var i = copy.Count - 1; i > 0; i--)
            {
                var j = (int)(Next() * (i + 1));
                (copy[i], copy[j]) = (copy[j], copy[i]);
            }

            return copy.Take(Math.Min(count, copy.Count)).ToList();
        }
    }
}
