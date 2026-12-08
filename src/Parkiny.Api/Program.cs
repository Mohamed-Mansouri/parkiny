using Parkiny.Api.Http;
using Parkiny.Api.Modules.Core;
using Parkiny.Shared.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddUnreadableRequestProblems();
builder.Services.AddCore(builder.Configuration, builder.Environment);

var app = builder.Build();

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

/// <summary>Entry point, public so integration tests can use WebApplicationFactory.</summary>
public partial class Program;
