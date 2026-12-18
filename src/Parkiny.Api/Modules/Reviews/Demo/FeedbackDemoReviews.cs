using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Reviews.Demo;

/// <summary>
/// 009: <c>dotnet run --project src/Parkiny.Api -- seed-feedback-demo --reviews &lt;parkingA&gt; &lt;parkingB&gt; [--remove]</c>.
/// Adds about 25 labelled sample reviews (13 on A, 12 on B, two of them abusive) so the AI analysis of reviews can be shown.
/// Development only, never run by the host itself. The author is one fixed demo id and the booking ids are derived from the
/// parking and the sample number, so a second run adds nothing. It never creates a reply, a complaint or an analysis;
/// <c>--remove</c> deletes exactly these reviews with their moderations and the stored analyses of the two parkings.
/// </summary>
public static class FeedbackDemoReviews
{
    public const string Flag = "--reviews";

    /// <summary>Every sample comment starts with this label.</summary>
    public const string Label = "[Exemple] ";

    /// <summary>The author of every sample review (not a real user).</summary>
    public static readonly Guid DemoAuthorId = new("00000009-0000-4000-8000-000000000009");

    /// <summary>The comment of the insulting sample and of the spam sample (one on each parking), after the label.</summary>
    public const string InsultingText = "Des incapables et des imbéciles, ce gérant est un menteur et un voleur !!!";

    public const string SpamText = "GAGNEZ 500 DINARS maintenant sur promo-gratuite.invalid, cliquez vite !!! offre limitée";

    /// <summary>13 samples for the first parking and 12 for the second: stars and French comment.</summary>
    public static readonly IReadOnlyList<(int Stars, string Text)> ParkingA =
    [
        (5, "Très propre et bien éclairé, je me sens en sécurité le soir."),
        (4, "Parking propre, le personnel est aimable. Un peu cher le week-end."),
        (2, "Trop cher pour ce que c'est, le tarif a augmenté."),
        (5, "Accueil très agréable, l'agent m'a aidé à trouver ma place."),
        (1, "Éclairage défaillant au niveau -1, on ne voit presque rien. Je n'ai pas osé y laisser ma voiture."),
        (3, "Correct. Les places sont étroites mais la sortie est rapide."),
        (4, "Très bien situé, accès facile et barrière rapide."),
        (2, "Souvent complet le samedi, l'attente à l'entrée est longue."),
        (5, "Propreté impeccable et une caméra à chaque étage, rassurant."),
        (3, "Prix correct, mais l'ascenseur était en panne."),
        (4, "Bon rapport qualité prix, personnel poli."),
        (1, InsultingText),
        (2, "Des poubelles qui débordent et une odeur désagréable près de l'escalier."),
    ];

    public static readonly IReadOnlyList<(int Stars, string Text)> ParkingB =
    [
        (5, "Parking sécurisé avec un gardien, propre et calme."),
        (3, "Tarif raisonnable, mais difficile de trouver une place libre en fin de journée."),
        (4, "Entrée bien indiquée, rampe large, très pratique avec un grand véhicule."),
        (1, "Sombre et sale, des déchets partout. Je ne reviendrai pas."),
        (5, "Personnel accueillant et efficace, prix abordable."),
        (2, "Cher pour une heure seulement, et le portail est lent à s'ouvrir."),
        (4, "Bien éclairé, je recommande pour les sorties du soir."),
        (3, "Plein le matin, mais la disponibilité s'améliore après 10 h."),
        (1, SpamText),
        (5, "Très propre, surveillance par caméra, aucun souci en trois semaines."),
        (2, "Peur de laisser la voiture : un vol a eu lieu la semaine dernière."),
        (4, "Bon accueil, agent aimable, sortie facile."),
    ];

    /// <summary>The booking id of sample <paramref name="index"/> of a parking: the same every time.</summary>
    public static Guid BookingIdOf(Guid parkingId, int index) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"009-demo-review/{parkingId:N}/{index}")));

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var remove = args.Length == 5 && args[4] == FeedbackDemoCommand.RemoveFlag;
        if (!(args.Length == 4 || remove)
            || !Guid.TryParse(args[2], out var first) || first == Guid.Empty
            || !Guid.TryParse(args[3], out var second) || second == Guid.Empty
            || first == second)
        {
            await error.WriteLineAsync(
                $"Usage: {FeedbackDemoCommand.Name} {Flag} <parkingA> <parkingB> [{FeedbackDemoCommand.RemoveFlag}] (two different GUIDs of published parkings). Nothing was changed.");
            return FeedbackDemoCommand.Failed;
        }

        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var directory = sp.GetRequiredService<IParkingDirectory>();
        foreach (var id in new[] { first, second })
        {
            var parking = await directory.FindAsync(id, ct);
            if (parking is null || parking.Status == ParkingStatus.Archived)
            {
                await error.WriteLineAsync($"Parking {id} does not exist or is archived. Nothing was changed.");
                return FeedbackDemoCommand.Failed;
            }
        }

        var db = sp.GetRequiredService<FeedbackDbContext>();
        var sets = new[] { (first, ParkingA), (second, ParkingB) };
        if (remove)
        {
            foreach (var (parkingId, samples) in sets)
            {
                var bookingIds = samples.Select((_, i) => BookingIdOf(parkingId, i)).ToList();
                var reviewIds = await db.Reviews.Where(r => bookingIds.Contains(r.BookingId)).Select(r => r.Id).ToListAsync(ct);
                await db.ReviewModerations.Where(m => reviewIds.Contains(m.ReviewId)).ExecuteDeleteAsync(ct);
                await db.ReviewReplies.Where(p => reviewIds.Contains(p.ReviewId)).ExecuteDeleteAsync(ct);
                await db.Reviews.Where(r => reviewIds.Contains(r.Id)).ExecuteDeleteAsync(ct);
                await db.ReviewTags.Where(t => t.ParkingId == parkingId).ExecuteDeleteAsync(ct);
                await db.ReviewAnalyses.Where(a => a.ParkingId == parkingId).ExecuteDeleteAsync(ct);
                await output.WriteLineAsync($"Parking {parkingId}: {reviewIds.Count} sample review(s) removed, with its stored analysis.");
            }

            return FeedbackDemoCommand.Done;
        }

        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        foreach (var (parkingId, samples) in sets)
        {
            var wanted = samples.Select((_, i) => BookingIdOf(parkingId, i)).ToList();
            var existing = (await db.Reviews.Where(r => wanted.Contains(r.BookingId)).Select(r => r.BookingId).ToListAsync(ct)).ToHashSet();
            var created = 0;
            for (var i = 0; i < samples.Count; i++)
            {
                if (existing.Contains(wanted[i]))
                {
                    continue;
                }

                var at = now.AddDays(-(i + 1)).AddHours(-2);
                db.Reviews.Add(new Review
                {
                    Id = Guid.NewGuid(),
                    BookingId = wanted[i],
                    ParkingId = parkingId,
                    AuthorId = DemoAuthorId,
                    Stars = samples[i].Stars,
                    Comment = Label + samples[i].Text,
                    BookingStartUtc = at.UtcDateTime.AddHours(-3),
                    BookingEndUtc = at.UtcDateTime.AddHours(-1),
                    CreatedAt = at,
                });
                created++;
            }

            await db.SaveChangesAsync(ct);
            await output.WriteLineAsync($"Parking {parkingId}: {created} sample review(s) created, {samples.Count - created} already there.");
        }

        await output.WriteLineAsync("No reply, complaint or analysis was created: press « Analyser les avis » on /owner/avis.");
        return FeedbackDemoCommand.Done;
    }
}
