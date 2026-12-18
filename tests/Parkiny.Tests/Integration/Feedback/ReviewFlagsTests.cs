using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// 009 US4 (T018): « Signalé par l'IA » on the Administrator's list (call #16 with <c>aiFlagged</c>): flags only from an AI analysis whose
/// tag is current, gone after an edit, a hide, a restore or a delete, nothing hidden by the flag, no way to start an analysis.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewFlagsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewFlagsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private const string List = "/api/feedback/admin/reviews";

    private async Task<(AnalysisScene Scene, Guid Admin, Review Flagged)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var scene = await _api.ArrangeAsync();
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        // Position 3 is the third newest review.
        _api.Assistant.Answer = ReviewAnalysisTestData.Answer(6, flagged: 3);
        await scene.Client.RunAsync(scene.Parking.Id);
        return (scene, admin, scene.Reviews[2]);
    }

    private async Task<IReadOnlyList<AdminReviewDto>> AdminListAsync(Guid admin, string query = "")
    {
        var response = await _api.CreateUserClient(admin).GetAsync(List + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<AdminReviewDto>>())!;
    }

    [Fact]
    public async Task A_flag_from_an_ai_analysis_shows_with_its_code_and_both_reasons_and_the_filter_keeps_it()
    {
        var (_, admin, flagged) = await ArrangeAsync();

        var all = await AdminListAsync(admin);

        Assert.Equal(6, all.Count);
        var withFlag = Assert.Single(all, r => r.AiFlag is not null);
        Assert.Equal(flagged.Id, withFlag.Id);
        Assert.Equal(new ReviewAiFlagDto("insulting", "Propos injurieux envers le gérant.", "Insulting words about the manager."), withFlag.AiFlag);
        Assert.All(all, r => Assert.True(r.ParkingAiAnalysed));
        Assert.False(withFlag.Hidden);

        var onlyFlagged = await AdminListAsync(admin, "?aiFlagged=true");
        Assert.Equal(flagged.Id, Assert.Single(onlyFlagged).Id);
        Assert.Equal(6, (await AdminListAsync(admin, "?aiFlagged=false")).Count);
    }

    [Fact]
    public async Task An_automatic_analysis_flags_nothing_and_a_never_analysed_parking_is_not_ai_analysed()
    {
        await _sql.ResetAsync();
        var scene = await _api.ArrangeAsync();
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        Assert.All(await AdminListAsync(admin), r => Assert.False(r.ParkingAiAnalysed));

        _api.Assistant.IsAvailable = false;
        await scene.Client.RunAsync(scene.Parking.Id);

        var list = await AdminListAsync(admin);
        Assert.All(list, r => Assert.Null(r.AiFlag));
        Assert.All(list, r => Assert.False(r.ParkingAiAnalysed));
        Assert.Empty(await AdminListAsync(admin, "?aiFlagged=true"));
    }

    [Fact]
    public async Task The_flag_goes_after_an_edit_and_after_a_delete_of_the_review()
    {
        var (_, admin, flagged) = await ArrangeAsync();

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == flagged.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.EditedAt, BookingTestData.Now));
        }

        Assert.All(await AdminListAsync(admin), r => Assert.Null(r.AiFlag));
        Assert.Empty(await AdminListAsync(admin, "?aiFlagged=true"));

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == flagged.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.EditedAt, (DateTimeOffset?)null));
        }

        Assert.NotNull(Assert.Single(await AdminListAsync(admin), r => r.Id == flagged.Id).AiFlag);

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == flagged.Id).ExecuteDeleteAsync();
        }

        Assert.DoesNotContain(await AdminListAsync(admin), r => r.Id == flagged.Id);
        Assert.Empty(await AdminListAsync(admin, "?aiFlagged=true"));
    }

    [Fact]
    public async Task Hide_and_restore_delete_the_tag_so_the_flag_and_the_chip_are_gone_and_the_history_is_kept()
    {
        var (scene, admin, flagged) = await ArrangeAsync();
        var client = _api.CreateUserClient(admin);

        var hide = await client.PostAsJsonAsync($"{List}/{flagged.Id}/hide", new HideReviewRequest("Propos injurieux"));
        Assert.Equal(HttpStatusCode.OK, hide.StatusCode);

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            Assert.False(await db.ReviewTags.AnyAsync(t => t.ReviewId == flagged.Id));
            Assert.Equal(5, await db.ReviewTags.CountAsync());
        }

        Assert.Empty(await AdminListAsync(admin, "?aiFlagged=true"));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"{List}/{flagged.Id}/restore", null)).StatusCode);
        Assert.All(await AdminListAsync(admin), r => Assert.Null(r.AiFlag));

        var history = await client.GetFromJsonAsync<List<ModerationEntryDto>>($"{List}/{flagged.Id}/history");
        Assert.Equal([ModerationAction.Hidden, ModerationAction.Restored], history!.Select(h => h.Action));
        var state = await scene.Client.GetStateAsync(scene.Parking.Id);
        Assert.True(state.CanReanalyse);
    }

    [Fact]
    public async Task A_flagged_review_stays_visible_to_everyone_until_the_administrator_hides_it()
    {
        var (scene, admin, flagged) = await ArrangeAsync();
        var driver = await _api.SeedDriverAsync();

        var response = await _api.CreateUserClient(driver.Id).GetAsync($"/api/feedback/parkings/{scene.Parking.Id}/reviews");
        var page = await response.Content.ReadFromJsonAsync<ReviewPage>();

        Assert.Contains(page!.Items, r => r.Id == flagged.Id);
        await using var db = _sql.CreateFeedbackDbContext();
        Assert.False((await db.Reviews.SingleAsync(r => r.Id == flagged.Id)).IsHidden);
        Assert.Equal(0, await db.ReviewModerations.CountAsync());
        Assert.NotNull(admin);
    }

    [Fact]
    public async Task Nobody_but_the_administrator_reads_the_flags_and_the_administrator_cannot_start_an_analysis()
    {
        var (scene, admin, _) = await ArrangeAsync();
        var driver = await _api.SeedDriverAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(scene.Owner).GetAsync(List + "?aiFlagged=true")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(driver.Id).GetAsync(List + "?aiFlagged=true")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().GetAsync(List + "?aiFlagged=true")).StatusCode);

        var calls = _api.Assistant.Calls;
        var adminClient = _api.CreateUserClient(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.PostAsync(ReviewAnalysisTestData.Url(scene.Parking.Id), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(ReviewAnalysisTestData.Url(scene.Parking.Id))).StatusCode);
        Assert.Equal(calls, _api.Assistant.Calls);
    }
}
