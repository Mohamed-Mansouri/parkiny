using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Http;
using Parkiny.Api.Modules.Bookings;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.ParkingBuilder;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.Payments;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Pricing.Demo;
using Parkiny.Api.Modules.Reviews;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Api.Modules.Reviews.Demo;
using Parkiny.Shared.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddUnreadableRequestProblems();
builder.Services.AddCore(builder.Configuration, builder.Environment);
builder.Services.AddParkingBuilder(builder.Configuration);
builder.Services.AddBookings(builder.Configuration);
builder.Services.AddPayments(builder.Configuration); // after M2: replaces M2's ports to M3 (005)
builder.Services.AddReviews(builder.Configuration); // M4 (006): after M2 and M3, whose interfaces it reads

var app = builder.Build();

// Development only: bring the local database up to date (quickstart.md). Other environments
// run `dotnet ef database update` (or a migration bundle) on purpose; tests migrate their own database.
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<CoreDbContext>().Database.Migrate();
    scope.ServiceProvider.GetRequiredService<ParkingBuilderDbContext>().Database.Migrate();
    scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Database.Migrate();
    scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Database.Migrate();
    scope.ServiceProvider.GetRequiredService<FeedbackDbContext>().Database.Migrate();
}

// 008 D5: `-- seed-pricing-demo <parkingId>` fills a parking with sample bookings and exits without serving.
// Without that first argument nothing of this runs.
if (PricingDemoCommand.IsRequested(args))
{
    return await PricingDemoCommand.RunAsync(app.Services, args, Console.Out, Console.Error);
}

// 006: `-- seed-feedback-demo <parkingId> <driverUserId> [--remove]` gives a Driver past bookings to review, and exits.
if (FeedbackDemoCommand.IsRequested(args))
{
    return await FeedbackDemoCommand.RunAsync(app.Services, args, Console.Out, Console.Error);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
    app.UseHsts();
}

app.UseHttpsRedirection();

// The API hosts the Blazor WebAssembly client: same origin, so the session cookie just works.
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseCore();
app.UseAuthorization();

// After authorization, so the per-user limits of M2 (R8, D4) see the signed-in user.
app.UseRateLimiter();

// Unreadable request bodies → 400 validation on every endpoint (contracts/api.md common rules).
app.UseMiddleware<UnreadableRequestMiddleware>();

app.MapStaticAssets();
app.MapModuleEndpoints();

// Unknown API routes get a 404 problem instead of the client shell.
app.MapFallback("/api/{**rest}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound));

// Same for unknown BFF routes. Anonymous, like the BFF endpoints themselves (/bff/user, /bff/login).
app.MapFallback("/bff/{**rest}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound))
    .AllowAnonymous();

// Every other route is a client page: serve index.html to anyone; the client decides what to show.
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
return 0;

/// <summary>Entry point, public so integration tests can use WebApplicationFactory.</summary>
public partial class Program;
