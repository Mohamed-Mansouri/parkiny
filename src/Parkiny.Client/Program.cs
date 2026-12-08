using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Parkiny.Client;
using Parkiny.Client.Auth;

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

await builder.Build().RunAsync();
