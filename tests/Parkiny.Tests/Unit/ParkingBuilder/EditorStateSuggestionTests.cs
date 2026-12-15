extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Canvas;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Reviewing suggestions one by one in <see cref="EditorState"/> (003 T049, T051, US3; FR-009, FR-010), and
/// the detection's clock (T056, US4; FR-015–FR-017): the 10 s line, the 60 s stop, "Annuler", the outcomes.
/// </summary>
public sealed class EditorStateSuggestionTests
{
    // 800 × 400 px at scale 2, centred at (1200, 700): the stored pixel (x, y) is the board point (400 + 2x, 300 + 2y).
    private static readonly LevelImageInfo Image = new(LevelImageRules.Jpeg, 800, 400, 1234, 1, 1200, 700, 2, 0, false);

    private const int CopyWidth = 400; // copy pixels × 2 = stored pixels

    private static readonly ZoneDto Zone = new(Guid.NewGuid(), "A", 700, 500, 400, 200, 0, null, null); // x 500–900, y 400–600

    private static readonly SpaceDto Drawn = new(Guid.NewGuid(), null, "P01", SpaceType.Standard, false, 1500, 900, 40, 80, 0);

    private static EditorState Editor(TimeProvider? time = null)
    {
        var editor = new EditorState(
            new LevelLayout([Zone], [Drawn], [], []), [], [],
            (layout, _) => Task.FromResult(SaveOutcome.Success(layout)),
            (_, ct) => Task.Delay(Timeout.Infinite, ct),
            time: time);
        editor.SetImage(Image);
        return editor;
    }

    /// <summary>A 20 × 40 board rectangle centred on the board point (x, y), as copy pixels.</summary>
    private static PixelRectDto CopyRectAt(double x, double y) => new((x - 400) / 4, (y - 300) / 4, 5, 10, 0);

    /// <summary>Three suggestions in the open (one in zone A) and one on the drawn space.</summary>
    private static EditorState WithSuggestions(TimeProvider? time = null)
    {
        var editor = Editor(time);
        editor.ShowDetection([CopyRectAt(600, 500), CopyRectAt(1000, 800), CopyRectAt(1100, 800), CopyRectAt(1500, 900)], CopyWidth);
        Assert.Equal((3, 1), (editor.Suggestions.Count, editor.AlreadyDrawn));
        return editor;
    }

    // ---- US3: one by one --------------------------------------------------------------------------------

    [Fact]
    public void Accepting_one_adds_one_space_as_one_undo_step()
    {
        var editor = WithSuggestions();
        var first = editor.Suggestions[0];
        editor.SelectSuggestion(first.Id);

        var space = editor.AcceptSuggestion(first.Id);

        Assert.NotNull(space);
        Assert.Equal(("A01", Zone.Id, SpaceType.Standard, false), (space.Code, space.ZoneId, space.Type, space.OutOfService));
        Assert.Equal(new Shape(600, 500, 20, 40, 0), EditorState.ShapeOf(space));
        Assert.Equal([Drawn, space], editor.Spaces);
        Assert.Equal(2, editor.Suggestions.Count);
        Assert.Null(editor.SelectedSuggestionId);

        editor.Undo();
        Assert.Equal([Drawn], editor.Spaces);
        Assert.False(editor.CanUndo); // one step
    }

    [Fact]
    public void Ignoring_one_adds_nothing()
    {
        var editor = WithSuggestions();

        editor.IgnoreSuggestion(editor.Suggestions[1].Id);

        Assert.Equal(2, editor.Suggestions.Count);
        Assert.Equal([Drawn], editor.Spaces);
        Assert.False(editor.CanUndo);
        Assert.False(editor.HasUnsavedChanges);
    }

    [Fact]
    public void Shown_goes_down_by_one_each_time_and_already_drawn_stays_and_the_last_one_clears_the_layer()
    {
        var editor = WithSuggestions();

        editor.AcceptSuggestion(editor.Suggestions[0].Id);
        Assert.Equal((2, 1, DetectionWording.SomeHidden), (editor.Suggestions.Count, editor.AlreadyDrawn, editor.Wording));
        editor.IgnoreSuggestion(editor.Suggestions[0].Id);
        Assert.Equal((1, 1), (editor.Suggestions.Count, editor.AlreadyDrawn));

        editor.AcceptSuggestion(editor.Suggestions[0].Id);

        Assert.Empty(editor.Suggestions);
        Assert.Null(editor.LastWording); // no header, no "all already drawn" line: the Owner reviewed them all
        Assert.Equal(0, editor.AlreadyDrawn);
    }

    [Fact]
    public void A_suggestion_is_moved_resized_and_rotated_then_accepted_with_its_adjusted_geometry()
    {
        var editor = WithSuggestions();
        var id = editor.Suggestions[1].Id; // the board rectangle (1000, 800) 20 × 40

        editor.BeginSuggestionMove(id, 1000, 800);
        editor.DragTo(1052, 818); // steps of 10 units, like a space
        editor.EndDrag();
        Assert.Equal(new Shape(1050, 820, 20, 40, 0), Shape(editor, id));

        editor.BeginResize(1060, 840); // its bottom-right corner
        editor.DragTo(1080, 860);
        editor.EndDrag();
        Assert.Equal(new Shape(1060, 830, 40, 60, 0), Shape(editor, id));

        editor.BeginRotate(1060, 770);
        editor.DragTo(1160, 832, snap: true); // Shift held: 15° steps, so 90°
        Assert.Equal(90, Shape(editor, id).Rotation, 6);
        editor.DragTo(1160, 832); // free like the image (Med, P-0087): atan(2/100) past 90°, to 0.1°
        editor.EndDrag();
        var adjusted = Shape(editor, id);
        Assert.Equal(91.1, adjusted.Rotation, 6);

        var suggestion = editor.Suggestions.Single(s => s.Id == id);
        Assert.True(suggestion.Adjusted);
        Assert.Equal([Drawn], editor.Spaces); // still a suggestion (AI style), not in the layout
        Assert.False(editor.CanUndo);

        var space = editor.AcceptSuggestion(id)!;
        AssertShape(adjusted, EditorState.ShapeOf(space)); // the exact angle is kept
    }

    [Fact]
    public void A_space_drawn_by_hand_keeps_its_15_degree_steps()
    {
        var editor = WithSuggestions();
        var space = editor.PlaceSpace(1800, 300); // 50 × 100, selected

        editor.BeginRotate(space.X, space.Y - 80);
        editor.DragTo(space.X + 100, space.Y + 2); // the same 1.1° past 90° as above
        editor.EndDrag();

        Assert.Equal(90, editor.SelectedSpace!.Rotation);
    }

    [Fact]
    public void An_adjusted_suggestion_still_follows_the_image()
    {
        var editor = WithSuggestions();
        var id = editor.Suggestions[1].Id;
        editor.BeginSuggestionMove(id, 1000, 800);
        editor.DragTo(1050, 800);
        editor.EndDrag();

        editor.SetImage(Image with { X = 1300 }); // the image moved 100 units right (same image)

        AssertShape(new Shape(1150, 800, 20, 40, 0), Shape(editor, id));
    }

    [Fact]
    public void A_suggestion_off_the_board_cant_be_accepted_and_stays()
    {
        var editor = WithSuggestions();
        var id = editor.Suggestions[0].Id;
        editor.SetImage(Image with { X = 200 }); // the suggestion at board x 600 is now at x -400

        Assert.Null(editor.AcceptSuggestion(id));

        Assert.Contains(editor.Suggestions, s => s.Id == id);
        Assert.Equal([Drawn], editor.Spaces);
    }

    [Fact]
    public void Selecting_a_suggestion_and_an_element_exclude_each_other()
    {
        var editor = WithSuggestions();
        var id = editor.Suggestions[0].Id;

        editor.Select(ElementKind.Space, Drawn.Id);
        editor.SelectSuggestion(id);
        Assert.Equal((id, (Guid?)null), (editor.SelectedSuggestionId, editor.SelectedId));

        editor.Select(ElementKind.Space, Drawn.Id);
        Assert.Null(editor.SelectedSuggestionId);

        editor.SelectSuggestion(id);
        editor.ClearSelection();
        Assert.Null(editor.SelectedSuggestion);
    }

    [Fact]
    public void Drawing_tools_still_work_while_suggestions_wait()
    {
        var editor = WithSuggestions();

        var placed = editor.PlaceSpace(1800, 300);

        Assert.Contains(placed, editor.Spaces);
        Assert.Equal(3, editor.Suggestions.Count);
    }

    // ---- US4: the clock -----------------------------------------------------------------------------------

    private const string TooLong = "La détection a pris trop de temps.";

    /// <summary>A detection that answers only when the test says so, or stops when cancelled.</summary>
    private sealed class PendingDetection
    {
        private readonly TaskCompletionSource<DetectionAnswer> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public Task<DetectionAnswer> Run(CancellationToken token)
        {
            Token = token;
            token.Register(() => answer.TrySetCanceled(token));
            return answer.Task;
        }

        public void Answer(DetectionAnswer value) => answer.TrySetResult(value);
    }

    [Fact]
    public async Task The_calm_line_shows_at_10_s_and_the_run_stops_at_60_s_with_its_message()
    {
        var time = new ManualTimeProvider();
        var editor = Editor(time);
        var pending = new PendingDetection();

        var run = editor.RunDetectionAsync(pending.Run, TooLong);
        Assert.True(editor.DetectionRunning);

        time.Advance(TimeSpan.FromSeconds(9.9));
        Assert.False(editor.DetectionSlow);
        time.Advance(TimeSpan.FromSeconds(0.1));
        Assert.True(editor.DetectionSlow);

        time.Advance(TimeSpan.FromSeconds(49.9));
        Assert.False(pending.Token.IsCancellationRequested);
        time.Advance(TimeSpan.FromSeconds(0.1));
        await run;

        Assert.True(pending.Token.IsCancellationRequested); // the request is aborted, so the detector stops
        Assert.Equal((false, false, TooLong), (editor.DetectionRunning, editor.DetectionSlow, editor.DetectionMessage));
        Assert.Empty(editor.Suggestions);
        Assert.Equal(Image, editor.Image); // the image stays
    }

    [Fact]
    public async Task Cancel_stops_the_run_with_no_message()
    {
        var time = new ManualTimeProvider();
        var editor = Editor(time);
        var pending = new PendingDetection();
        var run = editor.RunDetectionAsync(pending.Run, TooLong);

        editor.CancelDetection();
        await run;

        Assert.True(pending.Token.IsCancellationRequested);
        Assert.Equal((false, (string?)null), (editor.DetectionRunning, editor.DetectionMessage));
        time.Advance(TimeSpan.FromSeconds(60)); // nothing left to fire
        Assert.False(editor.DetectionSlow);
    }

    [Theory]
    [InlineData("La détection automatique n'est pas disponible pour le moment.")] // detection_unavailable
    [InlineData("Une détection est déjà en cours.")] // detection_running
    public async Task A_refused_run_shows_its_message_and_no_suggestion(string message)
    {
        var editor = WithSuggestions(new ManualTimeProvider());

        await editor.RunDetectionAsync(_ => Task.FromResult(DetectionAnswer.Failed(message)), TooLong);

        Assert.Equal((false, message), (editor.DetectionRunning, editor.DetectionMessage));
        Assert.Empty(editor.Suggestions);
        Assert.Null(editor.LastWording);
        Assert.Equal([Drawn], editor.Spaces); // the layout doesn't change
    }

    [Fact]
    public async Task None_found_is_its_own_outcome()
    {
        var editor = Editor(new ManualTimeProvider());

        await editor.RunDetectionAsync(_ => Task.FromResult(DetectionAnswer.Found([], CopyWidth)), TooLong);

        Assert.Equal((DetectionWording.NoneFound, (string?)null), (editor.LastWording, editor.DetectionMessage));
        Assert.Empty(editor.Suggestions);
    }

    [Fact]
    public async Task A_second_run_while_one_runs_is_ignored_and_drawing_goes_on()
    {
        var time = new ManualTimeProvider();
        var editor = Editor(time);
        var pending = new PendingDetection();
        var run = editor.RunDetectionAsync(pending.Run, TooLong);
        var calls = 0;

        await editor.RunDetectionAsync(_ => { calls++; return Task.FromResult(DetectionAnswer.Found([], CopyWidth)); }, TooLong);
        var placed = editor.PlaceSpace(1800, 300);

        Assert.Equal(0, calls);
        Assert.Contains(placed, editor.Spaces);
        Assert.True(editor.DetectionRunning);

        pending.Answer(DetectionAnswer.Found([CopyRectAt(1000, 800)], CopyWidth));
        await run;
        Assert.Single(editor.Suggestions);
        Assert.False(editor.DetectionRunning);
    }

    private static Shape Shape(EditorState editor, int id) => editor.SuggestionShape(editor.Suggestions.Single(s => s.Id == id))!.Value;

    private static void AssertShape(Shape expected, Shape actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
        Assert.Equal(expected.Width, actual.Width, 6);
        Assert.Equal(expected.Length, actual.Length, 6);
        Assert.Equal(expected.Rotation, actual.Rotation, 6);
    }
}
