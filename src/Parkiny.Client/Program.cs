using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using MudBlazor.Services;
using Parkiny.Client;
using Parkiny.Client.Auth;
using Parkiny.Client.Localization;
using Parkiny.Client.Modules.Bookings;
using Parkiny.Client.Modules.ParkingBuilder;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// T025: session from the server (GET /bff/user), refreshed on every page change.
builder.Services.AddAuthorizationCore(ClientPolicies.Configure); // T040: page access
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<BffAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<BffAuthenticationStateProvider>());

// T024 + T026: API client = CSRF header → error handling → browser fetch (same-origin cookie).
builder.Services.AddScoped<ApiErrorHandler>();
builder.Services.AddScoped(sp =>
{
    var errors = sp.GetRequiredService<ApiErrorHandler>();
    errors.InnerHandler = new HttpClientHandler();
    var csrf = new CsrfHeaderHandler { InnerHandler = errors };
    return new HttpClient(csrf) { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };
});

// M1 Parking Builder: typed client for /api/builder (uses the HttpClient above).
builder.Services.AddScoped<BuilderApi>();
builder.Services.AddScoped<BookingsApi>(); // 004 M2
builder.Services.AddScoped<Parkiny.Client.Modules.Payments.PaymentsApi>(); // 005 M3
builder.Services.AddScoped<Parkiny.Client.Modules.Reviews.ReviewsApi>(); // 006 M4

// Design (specs/design/design.md): MudBlazor components and theme; UI text from Resources/UiText*.resx.
builder.Services.AddMudServices();
builder.Services.AddLocalization();

var host = builder.Build();

// UI language: the saved choice (FR | EN toggle), French by default. Applied before the app renders;
// changing it reloads the page.
UiCulture.Apply(UiCulture.Resolve(await UiCulture.ReadSavedAsync(host.Services.GetRequiredService<IJSRuntime>())));

await host.RunAsync();
