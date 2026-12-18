extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Tests.Integration;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The set-up the 006 component tests share: a bUnit context signed in as one user against the real API, with MudBlazor, the
/// localizer, <see cref="BookingsApi"/> and <see cref="ReviewsApi"/>. <see cref="Failing"/> and <see cref="Hanging"/> stand in for a
/// server that cannot be reached or does not answer yet (the loading and error states).
/// </summary>
internal static class FeedbackUi
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <summary>Signs <paramref name="ui"/> in as <paramref name="userId"/>; <paramref name="reviewsHttp"/> replaces the client of M4's API.</summary>
    public static IRenderedComponent<MudDialogProvider> SetUp(BunitContext ui, ParkinyApiFactory api, Guid userId, HttpClient? reviewsHttp = null)
    {
        ui.JSInterop.Mode = JSRuntimeMode.Loose;
        ui.Services.AddMudServices();
        ui.Services.AddLocalization();
        ui.Services.AddSingleton(api.CreateUserClient(userId));
        ui.Services.AddScoped<BookingsApi>();
        ui.Services.AddSingleton<TimeProvider>(api.Clock);
        if (reviewsHttp is null)
        {
            ui.Services.AddScoped<ReviewsApi>();
        }
        else
        {
            ui.Services.AddSingleton(sp => new ReviewsApi(reviewsHttp, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        }

        ui.Render<MudPopoverProvider>();
        return ui.Render<MudDialogProvider>();
    }

    public static string T(BunitContext ui, string key) => ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    /// <summary>The mean as the pages show it (one decimal, the current culture).</summary>
    public static string Avg(double average) => average.ToString("0.0", CultureInfo.CurrentCulture);

    /// <summary>A client whose every call fails as if the network were down.</summary>
    public static HttpClient Failing() => new(new Failure()) { BaseAddress = new Uri("http://localhost/") };

    /// <summary>A client whose calls never answer (the page stays on its loading state).</summary>
    public static HttpClient Hanging() => new(new Silence()) { BaseAddress = new Uri("http://localhost/") };

    /// <summary>Runs <paramref name="action"/> with <paramref name="culture"/> as the UI culture, then restores it.</summary>
    public static async Task InCultureAsync(string culture, Func<Task> action)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            await action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private sealed class Failure : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("unreachable");
    }

    private sealed class Silence : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        }
    }
}
