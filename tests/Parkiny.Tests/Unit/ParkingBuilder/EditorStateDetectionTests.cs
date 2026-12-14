extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Canvas;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Suggestions in <see cref="EditorState"/> (003 T044, US2; FR-006–FR-009, FR-012–FR-014, research.md R3):
/// copy pixels scaled to the stored image and placed on the board, the 30 % filter, "accept all" as one
/// undo step, "ignore all", suggestions following the image, and dropped with a replaced or removed image.
/// </summary>
public sealed class EditorStateDetectionTests
{
    // 800 × 400 px at scale 2, centred at (1200, 700): it covers 400–2000 × 300–1100 on the board, so the
    // stored pixel (x, y) is the board point (400 + 2x, 300 + 2y).
    private static readonly LevelImageInfo Image = new(LevelImageRules.Jpeg, 800, 400, 1234, 1, 1200, 700, 2, 0, false);

    // The browser's copy is half the stored size: copy pixels × 2 = stored pixels.
    private const int CopyWidth = 400;

    private static readonly ZoneDto Zone = new(Guid.NewGuid(), "A", 700, 500, 400, 200, 0, null, null); // x 500–900, y 400–600

    private static readonly SpaceDto Drawn = new(Guid.NewGuid(), null, "P01", SpaceType.Standard, false, 1500, 900, 40, 80, 0);

    private static EditorState Editor()
    {
        var editor = new EditorState(
            new LevelLayout([Zone], [Drawn], [], []), ["A01"], [],
            (layout, _) => Task.FromResult(SaveOutcome.Success(layout)),
            (_, ct) => Task.Delay(Timeout.Infinite, ct));
        editor.SetImage(Image);
        return editor;
    }

    /// <summary>A 20 × 40 board rectangle centred on the board point (x, y), as copy pixels.</summary>
    private static PixelRectDto CopyRectAt(double x, double y) => new((x - 400) / 4, (y - 300) / 4, 5, 10, 0);

    [Fact]
    public void Suggestions_are_placed_through_the_image_and_filtered_and_the_layout_is_unchanged()
    {
        var editor = Editor();
        editor.StartDetection();

        var wording = editor.ShowDetection([CopyRectAt(600, 500), CopyRectAt(1000, 800), CopyRectAt(1500, 900)], CopyWidth);

        Assert.Equal(DetectionWording.SomeHidden, wording);
        Assert.Equal((2, 1), (editor.Suggestions.Count, editor.AlreadyDrawn)); // the third lies on the drawn space
        Assert.Equal(new Shape(600, 500, 20, 40, 0), editor.SuggestionShape(editor.Suggestions[0]));
        Assert.Single(editor.Spaces);
        Assert.False(editor.HasUnsavedChanges);
        Assert.False(editor.DetectionRunning);
    }

    [Fact]
    public void Accept_all_adds_coded_spaces_as_one_undo_step()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500), CopyRectAt(1000, 800), CopyRectAt(1100, 800)], CopyWidth);

        Assert.Equal(3, editor.AcceptAllSuggestions());

        Assert.Empty(editor.Suggestions);
        var added = editor.Spaces.Skip(1).ToList();
        Assert.Equal(["A02", "P02", "P03"], added.Select(s => s.Code)); // A01 is used on another level
        Assert.Equal([Zone.Id, null, null], added.Select(s => s.ZoneId));
        Assert.All(added, s => Assert.Equal((SpaceType.Standard, false), (s.Type, s.OutOfService)));

        editor.Undo();
        Assert.Equal([Drawn], editor.Spaces);
        Assert.False(editor.CanUndo);
        editor.Redo();
        Assert.Equal(4, editor.Spaces.Count);
    }

    [Fact]
    public void Ignore_all_adds_nothing()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500)], CopyWidth);

        editor.IgnoreAllSuggestions();

        Assert.Empty(editor.Suggestions);
        Assert.Equal([Drawn], editor.Spaces);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void Waiting_suggestions_follow_the_image()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500)], CopyWidth);
        editor.SetImageAdjusting(true);

        editor.BeginImageMove(1200, 700);
        editor.DragTo(1300, 750);
        editor.EndDrag();

        Assert.Equal(new Shape(700, 550, 20, 40, 0), editor.SuggestionShape(editor.Suggestions[0]));
        editor.SetImageRotation(90);
        Assert.Equal(90, editor.SuggestionShape(editor.Suggestions[0])!.Value.Rotation);
    }

    [Fact]
    public void A_replaced_or_removed_image_drops_the_suggestions_but_the_same_image_keeps_them()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500)], CopyWidth);

        editor.SetImage(Image with { Hidden = true }); // the same version (e.g. reloaded): kept
        Assert.Single(editor.Suggestions);

        editor.SetImage(Image with { Version = 2 });
        Assert.Empty(editor.Suggestions);

        editor.ShowDetection([CopyRectAt(600, 500)], CopyWidth);
        editor.SetImage(null);
        Assert.Empty(editor.Suggestions);
    }

    [Fact]
    public void All_hidden_and_none_found_have_no_suggestions_to_accept()
    {
        var editor = Editor();

        Assert.Equal(DetectionWording.AllHidden, editor.ShowDetection([CopyRectAt(1500, 900)], CopyWidth));
        Assert.Equal(0, editor.AcceptAllSuggestions());
        Assert.Equal(DetectionWording.NoneFound, editor.ShowDetection([], CopyWidth));
        Assert.Equal(DetectionWording.NoneFound, editor.LastWording);
    }

    [Fact]
    public void The_hidden_count_stays_while_suggestions_are_accepted()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500), CopyRectAt(1500, 900)], CopyWidth);

        editor.AcceptAllSuggestions();

        Assert.Equal(1, editor.AlreadyDrawn);
    }

    [Fact]
    public void A_new_detection_starts_clean_and_marks_the_slow_line_only_while_running()
    {
        var editor = Editor();
        editor.ShowDetection([CopyRectAt(600, 500)], CopyWidth);

        editor.StartDetection();
        Assert.Empty(editor.Suggestions);
        editor.MarkDetectionSlow();
        Assert.True(editor.DetectionSlow);

        editor.FailDetection("too long");
        Assert.Equal(("too long", false, false), (editor.DetectionMessage, editor.DetectionRunning, editor.DetectionSlow));
        editor.MarkDetectionSlow();
        Assert.False(editor.DetectionSlow);
    }
}
