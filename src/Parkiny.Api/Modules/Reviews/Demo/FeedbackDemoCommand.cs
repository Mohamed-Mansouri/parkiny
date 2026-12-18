using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Data;

namespace Parkiny.Api.Modules.Reviews.Demo;

/// <summary>
/// 009 adds the form <c>--reviews &lt;parkingA&gt; &lt;parkingB&gt;</c> (<see cref="FeedbackDemoReviews"/>).
/// 006: <c>dotnet run --project src/Parkiny.Api -- seed-feedback-demo &lt;parkingId&gt; &lt;driverUserId&gt; [--remove]</c>.
/// Gives a real Driver five labelled past bookings on a published parking (three Ended, one NoShow, one Cancelled)
/// through M2's <see cref="IDemoBookingSeeder"/>, so « Laisser un avis » and « Signaler un problème » can be tried
/// at once. It never creates a review or a complaint. <c>--remove</c> deletes the sample bookings and the reviews,
/// replies, moderations and complaints attached to them (M4's own tables). Same shape as <c>seed-pricing-demo</c>:
/// never runs without its argument, refuses outside Development, exits without serving.
/// </summary>
public static class FeedbackDemoCommand
{
    public const string Name = "seed-feedback-demo";

    public const string RemoveFlag = "--remove";

    public const int Done = 0;
    public const int Failed = 1;
    public const int Refused = 2;

    /// <summary>True when the first start argument asks for this command.</summary>
    public static bool IsRequested(string[] args) => args.Length > 0 && string.Equals(args[0], Name, StringComparison.Ordinal);

    /// <summary>Runs the command on a built host's services; returns the process exit code.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output, TextWriter error, CancellationToken ct = default)
    {
        if (!services.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            await error.WriteLineAsync($"{Name} only runs in the Development environment (ASPNETCORE_ENVIRONMENT=Development). Nothing was changed.");
            return Refused;
        }

        if (args.Length > 1 && args[1] == FeedbackDemoReviews.Flag)
        {
            return await FeedbackDemoReviews.RunAsync(services, args, output, error, ct);
        }

        var remove = args.Length == 4 && args[3] == RemoveFlag;
        if (!(args.Length == 3 || remove)
            || !Guid.TryParse(args[1], out var parkingId) || parkingId == Guid.Empty
            || !Guid.TryParse(args[2], out var driverId) || driverId == Guid.Empty)
        {
            await error.WriteLineAsync($"Usage: {Name} <parkingId> <driverUserId> [{RemoveFlag}] (two GUIDs: a published parking and a user). Nothing was changed.");
            return Failed;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            if (await sp.GetRequiredService<IParkingDirectory>().FindAsync(parkingId, ct) is null)
            {
                await error.WriteLineAsync($"Parking {parkingId} does not exist. Nothing was changed.");
                return Failed;
            }

            if (await sp.GetRequiredService<ICoreUserService>().GetAsync(driverId, ct) is null)
            {
                await error.WriteLineAsync($"User {driverId} does not exist. Nothing was changed.");
                return Failed;
            }

            var seeder = sp.GetRequiredService<IDemoBookingSeeder>();
            if (remove)
            {
                var ids = await seeder.ListPastForDriverAsync(parkingId, driverId, ct);
                var feedback = sp.GetRequiredService<FeedbackDbContext>();
                var reviewIds = await feedback.Reviews.Where(r => ids.Contains(r.BookingId)).Select(r => r.Id).ToListAsync(ct);
                var complaintIds = await feedback.Complaints.Where(c => ids.Contains(c.BookingId)).Select(c => c.Id).ToListAsync(ct);
                await feedback.ComplaintMessages.Where(m => complaintIds.Contains(m.ComplaintId)).ExecuteDeleteAsync(ct);
                await feedback.Complaints.Where(c => complaintIds.Contains(c.Id)).ExecuteDeleteAsync(ct);
                await feedback.ReviewModerations.Where(m => reviewIds.Contains(m.ReviewId)).ExecuteDeleteAsync(ct);
                await feedback.ReviewReplies.Where(p => reviewIds.Contains(p.ReviewId)).ExecuteDeleteAsync(ct);
                await feedback.Reviews.Where(r => reviewIds.Contains(r.Id)).ExecuteDeleteAsync(ct);
                var removed = await seeder.RemovePastForDriverAsync(parkingId, driverId, ct);
                await output.WriteLineAsync(
                    $"Sample bookings of driver {driverId} on parking {parkingId}: {removed} removed, with {reviewIds.Count} review(s) and {complaintIds.Count} complaint(s) attached.");
                return Done;
            }

            var bookings = await seeder.SeedPastForDriverAsync(parkingId, driverId, ct);
            await output.WriteLineAsync(
                $"Sample bookings of driver {driverId} on parking {parkingId}: {bookings.Count(b => b.Created)} created, {bookings.Count(b => !b.Created)} already there.");
            foreach (var b in bookings)
            {
                await output.WriteLineAsync($"  {b.Plate}  {b.Status,-9}  {b.Id}  {(b.Created ? "created" : "already there")}");
            }

            await output.WriteLineAsync("No review or complaint was created: do it in the screen (Mes réservations).");
            return Done;
        }
        catch (InvalidOperationException e)
        {
            await error.WriteLineAsync($"{e.Message} Nothing was changed.");
            return Failed;
        }
    }
}
