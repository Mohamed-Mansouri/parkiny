using Parkiny.Api.Modules.Bookings.Contracts;

namespace Parkiny.Api.Modules.Payments.Pricing.Demo;

/// <summary>
/// 008 D5: <c>dotnet run --project src/Parkiny.Api -- seed-pricing-demo &lt;parkingId&gt;</c>. Fills one parking with
/// labelled sample bookings through M2's <see cref="IDemoBookingSeeder"/> and exits without serving. It never runs
/// without that argument, and refuses (non-zero exit, a clear message, nothing changed) outside Development.
/// </summary>
public static class PricingDemoCommand
{
    public const string Name = "seed-pricing-demo";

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

        if (args.Length != 2 || !Guid.TryParse(args[1], out var parkingId) || parkingId == Guid.Empty)
        {
            await error.WriteLineAsync($"Usage: {Name} <parkingId> (the id of a published parking, a GUID). Nothing was changed.");
            return Failed;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IDemoBookingSeeder>().SeedAsync(parkingId, ct);
            await output.WriteLineAsync($"Demo bookings of parking {parkingId}: {result.Removed} removed, {result.Created} created.");
            return Done;
        }
        catch (InvalidOperationException e)
        {
            await error.WriteLineAsync($"{e.Message} Nothing was changed.");
            return Failed;
        }
    }
}
