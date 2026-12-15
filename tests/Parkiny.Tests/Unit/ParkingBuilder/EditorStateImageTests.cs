extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Canvas;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// The level image in <see cref="EditorState"/> (003 T025, US1; FR-002, FR-003): "Ajuster l'image" moves,
/// scales and rotates it; hide and show; the placement is saved like the layout but is not an undo step.
/// The autosave delay never ends here: tests save with <see cref="EditorState.SaveNowAsync"/>.
/// </summary>
public sealed class EditorStateImageTests
{
    // 400 × 200 px at scale 1, centred at (1200, 700): it covers 1000–1400 × 600–800 on the board.
    private static readonly LevelImageInfo Image = new(LevelImageRules.Png, 400, 200, 1234, 1, 1200, 700, 1, 0, false);

    private readonly List<ImagePlacementDto> saved = [];

    private bool failSaves;

    private EditorState Editor()
    {
        var editor = new EditorState(
            LevelLayout.Empty, [], [],
            (layout, _) => Task.FromResult(SaveOutcome.Success(layout)),
            (_, ct) => Task.Delay(Timeout.Infinite, ct),
            (placement, _) =>
            {
                saved.Add(placement);
                return Task.FromResult(!failSaves);
            });
        editor.SetImage(Image);
        return editor;
    }

    [Fact]
    public void Outside_adjust_mode_the_image_cant_be_moved()
    {
        var editor = Editor();

        editor.BeginImageMove(1200, 700);
        editor.DragTo(1300, 750);
        editor.EndDrag();

        Assert.Equal(Image, editor.Image);
        Assert.False(editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task Moving_the_image_is_saved_but_is_not_an_undo_step()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.BeginImageMove(1200, 700);
        editor.DragTo(1300, 750);
        editor.EndDrag();

        Assert.Equal((1300d, 750d), (editor.Image!.X, editor.Image.Y));
        Assert.False(editor.CanUndo);
        Assert.True(editor.HasUnsavedChanges);
        Assert.Equal(SaveState.Pending, editor.SaveState);

        await editor.SaveNowAsync();

        Assert.Equal([new ImagePlacementDto(1300, 750, 1, 0, false)], saved);
        Assert.False(editor.HasUnsavedChanges);
        Assert.Equal(SaveState.Saved, editor.SaveState);
    }

    [Fact]
    public void The_corner_handle_scales_around_the_centre()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.BeginImageScale(1400, 800); // bottom-right corner
        editor.DragTo(1600, 900); // twice as far from the centre
        editor.EndDrag();

        Assert.Equal(2, editor.Image!.Scale, 6);
        Assert.Equal((1200d, 700d), (editor.Image.X, editor.Image.Y));
    }

    [Fact]
    public void The_scale_stays_within_its_limits()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.BeginImageScale(1400, 800);
        editor.DragTo(1200.001, 700.001); // onto the centre

        Assert.Equal(EditorState.MinImageSide / 400, editor.Image!.Scale, 6);
    }

    [Fact]
    public void The_rotate_handle_turns_freely()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.BeginImageRotate(1200, 500);
        editor.DragTo(1400, 690); // a little above the centre's right: 87.14°
        editor.EndDrag();

        Assert.Equal(87.1, editor.Image!.Rotation, 6); // to 0.1° (Med, P-0084)
        Assert.Equal((1200d, 700d, 1d), (editor.Image.X, editor.Image.Y, editor.Image.Scale));
    }

    [Fact]
    public void With_Shift_held_the_rotate_handle_turns_in_15_degree_steps()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.BeginImageRotate(1200, 500);
        editor.DragTo(1400, 690, snap: true);
        editor.EndDrag();

        Assert.Equal(90, editor.Image!.Rotation);
    }

    [Theory]
    [InlineData(12.34, 12.3)]
    [InlineData(-10, 350)]
    [InlineData(359.96, 0)] // rounds to 360, kept as 0: the image was already at 0, so nothing changes
    [InlineData(725, 5)]
    public async Task The_angle_field_sets_an_exact_rotation_which_is_saved(double typed, double expected)
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.SetImageRotation(typed);

        Assert.Equal(expected, editor.Image!.Rotation, 6);
        Assert.False(editor.CanUndo); // not an undo step (spec assumption)
        await editor.SaveNowAsync();
        Assert.Equal(expected, saved.Count == 0 ? Image.Rotation : saved[^1].Rotation, 6);
    }

    [Fact]
    public void The_angle_field_does_nothing_in_the_read_only_view_or_for_a_value_that_isnt_a_number()
    {
        var editor = Editor();

        editor.SetImageRotation(double.NaN);
        editor.ReadOnly = true;
        editor.SetImageRotation(45);

        Assert.Equal(0, editor.Image!.Rotation);
        Assert.False(editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task Hiding_keeps_the_placement_ends_adjust_mode_and_is_saved()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.SetImageHidden(true);

        Assert.True(editor.Image!.Hidden);
        Assert.False(editor.ImageAdjusting);
        Assert.False(editor.ImageContains(1200, 700)); // a hidden image can't be grabbed
        editor.SetImageAdjusting(true);
        Assert.False(editor.ImageAdjusting);
        await editor.SaveNowAsync();
        Assert.Equal([Image.Placement with { Hidden = true }], saved);

        editor.SetImageHidden(false);
        await editor.SaveNowAsync();
        Assert.Equal(Image.Placement, saved[^1]);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public async Task A_failed_placement_save_is_not_saved_and_can_be_retried()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);
        failSaves = true;
        editor.BeginImageMove(1200, 700);
        editor.DragTo(1210, 700);
        editor.EndDrag();

        await editor.SaveNowAsync();

        Assert.Equal(SaveState.NotSaved, editor.SaveState);
        Assert.True(editor.HasUnsavedChanges);

        failSaves = false;
        await editor.RetryAsync();

        Assert.Equal(SaveState.Saved, editor.SaveState);
        Assert.False(editor.HasUnsavedChanges);
        Assert.Equal(2, saved.Count);
    }

    [Fact]
    public void Choosing_a_tool_ends_adjust_mode_and_adjusting_clears_the_selection()
    {
        var editor = Editor();
        var space = editor.PlaceSpace(500, 500);
        Assert.Equal(space.Id, editor.SelectedId);

        editor.SetImageAdjusting(true);
        Assert.True(editor.ImageAdjusting);
        Assert.Null(editor.SelectedId);
        Assert.Equal(EditorTool.Select, editor.Tool);

        editor.SetTool(EditorTool.Space);
        Assert.False(editor.ImageAdjusting);
    }

    [Fact]
    public void The_read_only_view_cant_adjust_and_a_removed_image_ends_adjust_mode()
    {
        var editor = Editor();
        editor.SetImageAdjusting(true);

        editor.ReadOnly = true;
        Assert.False(editor.ImageAdjusting);
        editor.SetImageAdjusting(true);
        Assert.False(editor.ImageAdjusting);

        editor.ReadOnly = false;
        editor.SetImageAdjusting(true);
        editor.SetImage(null);
        Assert.False(editor.ImageAdjusting);
        Assert.Null(editor.ImageFrame);
    }
}
