extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Canvas;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// The builder's editor (002 tasks.md T038; research.md B3, B4, B5): snapping, shapes kept on the board,
/// new elements, codes and letters free in the parking, the side panel's changes, delete, footer counts and
/// the autosave (1 s after the last change; Saving → Saved / Not saved with retry; a refused layout goes
/// back to the last saved one).
/// </summary>
public sealed class EditorStateTests
{
    /// <summary>A controllable autosave: delays and saves wait until the test lets them go.</summary>
    private sealed class Harness
    {
        public List<(TimeSpan Delay, TaskCompletionSource Done)> Delays { get; } = [];

        public List<LevelLayout> Sent { get; } = [];

        public Queue<Func<LevelLayout, SaveOutcome>> Replies { get; } = new();

        public TaskCompletionSource? HeldSave { get; set; }

        private EditorState? editor;

        public EditorState Create(LevelLayout? layout = null, IEnumerable<string>? codes = null, IEnumerable<string>? letters = null) =>
            editor = new(layout ?? LevelLayout.Empty, codes ?? [], letters ?? [], SaveAsync, DelayAsync);

        /// <summary>
        /// Lets the latest pending delay end (earlier ones were cancelled by later changes) and waits until
        /// the autosave it starts is over (it may continue on another thread under the test runner).
        /// </summary>
        public async Task ElapseAsync()
        {
            var (_, done) = Delays.Last(d => !d.Done.Task.IsCompleted);
            var sent = Sent.Count;
            done.TrySetResult();
            for (var i = 0; i < 500 && (Sent.Count == sent || editor!.SaveState is SaveState.Saving or SaveState.Pending); i++)
            {
                await Task.Delay(10);
            }
        }

        private Task DelayAsync(TimeSpan delay, CancellationToken ct)
        {
            var done = new TaskCompletionSource();
            ct.Register(() => done.TrySetCanceled(ct));
            Delays.Add((delay, done));
            return done.Task;
        }

        private async Task<SaveOutcome> SaveAsync(LevelLayout layout, CancellationToken ct)
        {
            Sent.Add(layout);
            if (HeldSave is { } held)
            {
                await held.Task;
            }

            return Replies.TryDequeue(out var reply) ? reply(layout) : SaveOutcome.Success(layout);
        }
    }

    private static SpaceDto Space(string code, double x = 100, double y = 100, Guid? zoneId = null, SpaceType type = SpaceType.Standard) =>
        new(Guid.NewGuid(), zoneId, code, type, false, x, y, 50, 100, 0);

    // ---- Snapping and the board -----------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0)]
    [InlineData(14.9, 10)]
    [InlineData(15.1, 20)]
    [InlineData(1234, 1230)]
    public void Positions_snap_to_10_units(double value, double expected) => Assert.Equal(expected, EditorState.Snap(value));

    [Fact]
    public void A_placed_space_is_standard_snapped_selected_and_gets_a_new_id_and_a_free_code()
    {
        var editor = new Harness().Create(codes: ["P01", "P03"]);

        var first = editor.PlaceSpace(203, 318);
        var second = editor.PlaceSpace(400, 300);

        Assert.Equal((200, 320), (first.X, first.Y));
        Assert.Equal(SpaceType.Standard, first.Type);
        Assert.False(first.OutOfService);
        Assert.Null(first.ZoneId);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(["P02", "P04"], editor.Spaces.Select(s => s.Code));
        Assert.Equal((ElementKind.Space, second.Id), (editor.SelectedKind, editor.SelectedId));
    }

    [Fact]
    public void A_space_placed_in_a_zone_joins_it_and_takes_its_letter()
    {
        var editor = new Harness().Create(codes: ["A01"]);
        var zone = editor.DrawZone(100, 100, 700, 300);

        var space = editor.PlaceSpace(150, 200);

        Assert.Equal("A", zone.Letter);
        Assert.Equal(zone.Id, space.ZoneId);
        Assert.Equal("A02", space.Code);
    }

    [Fact]
    public void A_new_zone_gets_the_next_letter_free_in_the_parking()
    {
        var editor = new Harness().Create(letters: ["A", "B"]);

        var c = editor.DrawZone(100, 100, 600, 200);
        var d = editor.DrawZone(100, 400, 600, 500);

        Assert.Equal(("C", "D"), (c.Letter, d.Letter));
        Assert.Equal((350, 150, 500, 100), (c.X, c.Y, c.Width, c.Length));
    }

    [Fact]
    public void A_click_with_the_zone_or_aisle_tool_gives_a_default_shape_on_the_board()
    {
        var editor = new Harness().Create();

        var zone = editor.DrawZone(2395, 1395, 2396, 1396);
        var aisle = editor.DrawAisle(5, 5, 5, 5);

        Assert.True(EditorState.ShapeOf(zone).IsInsideBoard());
        Assert.Equal((EditorState.ZoneWidth, EditorState.ZoneLength), (zone.Width, zone.Length));
        Assert.True(EditorState.ShapeOf(aisle).IsInsideBoard());
        Assert.Equal((EditorState.AisleWidth, EditorState.AisleLength), (aisle.Width, aisle.Length));
    }

    [Theory]
    [InlineData(100, 100, 700, 170, 270)] // dragged right: the arrow points right
    [InlineData(700, 100, 100, 170, 90)] // dragged left
    [InlineData(100, 100, 170, 700, 0)] // dragged down
    [InlineData(100, 700, 170, 100, 180)] // dragged up
    public void An_aisle_runs_along_the_drag(double x1, double y1, double x2, double y2, double rotation)
    {
        var aisle = new Harness().Create().DrawAisle(x1, y1, x2, y2);

        Assert.Equal(rotation, aisle.Rotation);
        Assert.Equal((70, 600), (aisle.Width, aisle.Length));
        Assert.Equal(AisleDirection.TwoWay, aisle.Direction);
    }

    [Fact]
    public void An_entrance_is_placed_on_the_board()
    {
        var entrance = new Harness().Create().PlaceEntrance(-30, 1408);

        Assert.Equal((0, Board.Height, EntranceKind.Entrance), (entrance.X, entrance.Y, entrance.Kind));
    }

    [Fact]
    public void Moving_snaps_and_stops_at_the_board_edge()
    {
        var editor = new Harness().Create(new LevelLayout([], [Space("A01", 100, 100)], [], []));
        var id = editor.Spaces[0].Id;

        editor.BeginMove(ElementKind.Space, id, 100, 100);
        editor.DragTo(143, 76);
        Assert.Equal((140, 80), (editor.Spaces[0].X, editor.Spaces[0].Y));

        editor.DragTo(-500, -500);
        Assert.Equal((30, 50), (editor.Spaces[0].X, editor.Spaces[0].Y)); // its corner on the board's corner
        editor.EndDrag();

        Assert.True(EditorState.ShapeOf(editor.Spaces[0]).IsInsideBoard());
        Assert.Equal(SaveState.Pending, editor.SaveState);
    }

    [Fact]
    public void A_zone_moves_and_turns_with_its_spaces()
    {
        var zoneId = Guid.NewGuid();
        var zone = new ZoneDto(zoneId, "A", 500, 500, 200, 100, 0, null, null);
        var editor = new Harness().Create(new LevelLayout([zone], [Space("A01", 450, 500, zoneId), Space("P01", 900, 900)], [], []));

        editor.BeginMove(ElementKind.Zone, zoneId, 500, 500);
        editor.DragTo(600, 520);
        editor.EndDrag();

        Assert.Equal((600, 520), (editor.Zones[0].X, editor.Zones[0].Y));
        Assert.Equal((550, 520), (editor.Spaces[0].X, editor.Spaces[0].Y));
        Assert.Equal((900, 900), (editor.Spaces[1].X, editor.Spaces[1].Y)); // not in the zone

        editor.BeginRotate(600, 400);
        editor.DragTo(700, 520); // pointer to the right of the centre: a quarter turn
        editor.EndDrag();

        Assert.Equal(90, editor.Zones[0].Rotation);
        Assert.Equal(90, editor.Spaces[0].Rotation);
        Assert.Equal(600, editor.Spaces[0].X, 6);
        Assert.Equal(470, editor.Spaces[0].Y, 6); // 50 left of the centre turned to 50 above it
    }

    [Fact]
    public void Resizing_keeps_the_top_left_corner_snaps_and_has_a_minimum()
    {
        var editor = new Harness().Create(new LevelLayout([], [Space("A01", 100, 100)], [], []));
        editor.Select(ElementKind.Space, editor.Spaces[0].Id);

        editor.BeginResize(125, 150);
        editor.DragTo(161, 252); // bottom-right corner dragged to about (160, 250)
        var resized = editor.Spaces[0];
        Assert.Equal((90, 200), (resized.Width, resized.Length));
        Assert.Equal((120, 150), (resized.X, resized.Y)); // top-left stays at (75, 50)

        editor.DragTo(0, 0);
        Assert.Equal((EditorState.MinSize, EditorState.MinSize), (editor.Spaces[0].Width, editor.Spaces[0].Length));
        editor.EndDrag();
    }

    [Fact]
    public void A_step_that_would_leave_the_board_is_not_taken()
    {
        var editor = new Harness().Create(new LevelLayout([], [Space("A01", Board.Width - 30, 100)], [], []));
        editor.Select(ElementKind.Space, editor.Spaces[0].Id);

        editor.BeginResize(Board.Width - 5, 150);
        editor.DragTo(Board.Width + 200, 150);
        Assert.Equal(50, editor.Spaces[0].Width);

        editor.EndDrag();
        editor.BeginRotate(Board.Width - 30, 0);
        editor.DragTo(Board.Width + 300, 100); // a quarter turn would put it 100 wide, past the edge
        editor.EndDrag();

        Assert.Equal(0, editor.Spaces[0].Rotation);
        Assert.Equal(SaveState.Saved, editor.SaveState); // nothing changed, nothing to save
    }

    [Fact]
    public void Rotation_snaps_to_15_degrees()
    {
        var editor = new Harness().Create(new LevelLayout([], [Space("A01", 500, 500)], [], []));
        editor.Select(ElementKind.Space, editor.Spaces[0].Id);

        editor.BeginRotate(500, 400);
        editor.DragTo(500 + 100, 500 - 100 * Math.Tan(Math.PI / 180 * 50)); // about 40° from straight up
        editor.EndDrag();

        Assert.Equal(45, editor.Spaces[0].Rotation);
    }

    [Fact]
    public void A_space_dropped_out_of_its_zone_leaves_it()
    {
        var zoneId = Guid.NewGuid();
        var editor = new Harness().Create(new LevelLayout(
            [new ZoneDto(zoneId, "A", 500, 500, 200, 100, 0, null, null)], [Space("A01", 450, 500, zoneId)], [], []));

        editor.BeginMove(ElementKind.Space, editor.Spaces[0].Id, 450, 500);
        editor.DragTo(1450, 1000);
        editor.EndDrag();

        Assert.Null(editor.Spaces[0].ZoneId);
        Assert.Equal("A01", editor.Spaces[0].Code);
    }

    // ---- Side panel, delete, counts -------------------------------------------------------------------

    [Fact]
    public void A_code_is_upper_cased_and_refused_when_invalid_or_used_in_the_parking()
    {
        var editor = new Harness().Create(new LevelLayout([], [Space("A01"), Space("A02", 300)], [], []), codes: ["B07"]);
        var id = editor.Spaces[0].Id;

        Assert.Equal(CodeProblem.None, editor.SetSpaceCode(id, " a10 "));
        Assert.Equal("A10", editor.Spaces[0].Code);
        Assert.Equal(CodeProblem.Duplicate, editor.SetSpaceCode(id, "b07")); // another level
        Assert.Equal(CodeProblem.Duplicate, editor.SetSpaceCode(id, "A02")); // this level
        Assert.Equal(CodeProblem.Invalid, editor.SetSpaceCode(id, "A 1"));
        Assert.Equal("A10", editor.Spaces[0].Code);
        Assert.Equal(CodeProblem.None, editor.CheckCode(id, "A10")); // its own code
    }

    [Fact]
    public void Type_out_of_service_direction_and_kind_change_the_element()
    {
        var editor = new Harness().Create();
        var space = editor.PlaceSpace(100, 100);
        var aisle = editor.DrawAisle(100, 300, 700, 370);
        var entrance = editor.PlaceEntrance(50, 50);

        editor.SetSpaceType(space.Id, SpaceType.Electric);
        editor.SetOutOfService(space.Id, true);
        editor.SetAisleDirection(aisle.Id, AisleDirection.OneWay);
        editor.SetEntranceKind(entrance.Id, EntranceKind.Exit);

        Assert.Equal((SpaceType.Electric, true), (editor.Spaces[0].Type, editor.Spaces[0].OutOfService));
        Assert.Equal(AisleDirection.OneWay, editor.Aisles[0].Direction);
        Assert.Equal(EntranceKind.Exit, editor.Entrances[0].Kind);
    }

    [Fact]
    public void Delete_removes_the_selection_and_a_zone_goes_with_its_spaces()
    {
        var editor = new Harness().Create();
        var zone = editor.DrawZone(100, 100, 700, 300);
        var space = editor.PlaceSpace(150, 200);
        var loose = editor.PlaceSpace(1000, 1000);
        var other = editor.PlaceSpace(1200, 1000);

        editor.Select(ElementKind.Space, other.Id);
        editor.DeleteSelected();
        Assert.Equal([space.Id, loose.Id], editor.Spaces.Select(s => s.Id));
        Assert.Null(editor.SelectedId);

        editor.Select(ElementKind.Zone, zone.Id);
        editor.DeleteSelected();
        Assert.Empty(editor.Zones);
        Assert.Equal([loose.Id], editor.Spaces.Select(s => s.Id)); // FR-017: "with its zone"
    }

    [Fact]
    public void Only_a_zone_with_spaces_needs_a_confirmation_naming_its_letter_and_space_count()
    {
        var editor = new Harness().Create();
        var full = editor.DrawZone(100, 100, 700, 300);
        for (var x = 150; x <= 650; x += 100)
        {
            editor.PlaceSpace(x, 200);
        }

        var empty = editor.DrawZone(100, 600, 700, 800);
        var aisle = editor.DrawAisle(900, 100, 1500, 170);
        var entrance = editor.PlaceEntrance(2000, 100);
        var loose = editor.PlaceSpace(2000, 1000);

        editor.Select(ElementKind.Zone, full.Id);
        Assert.Equal(new ZoneDeletion("A", 6), editor.DeletionToConfirm());

        editor.Select(ElementKind.Zone, empty.Id);
        Assert.Null(editor.DeletionToConfirm());
        editor.Select(ElementKind.Space, loose.Id);
        Assert.Null(editor.DeletionToConfirm());
        editor.Select(ElementKind.Aisle, aisle.Id);
        Assert.Null(editor.DeletionToConfirm());
        editor.Select(ElementKind.Entrance, entrance.Id);
        Assert.Null(editor.DeletionToConfirm());
        editor.ClearSelection();
        Assert.Null(editor.DeletionToConfirm());
    }

    // ---- Undo / redo ----------------------------------------------------------------------------------

    [Fact]
    public void Undo_and_redo_walk_back_and_forth_through_the_actions()
    {
        var editor = new Harness().Create();
        Assert.False(editor.CanUndo);
        Assert.False(editor.CanRedo);

        var first = editor.PlaceSpace(100, 100);
        var second = editor.PlaceSpace(300, 100);
        editor.SetSpaceType(second.Id, SpaceType.Pmr);

        editor.Undo();
        Assert.Equal(SpaceType.Standard, editor.Spaces[1].Type);
        editor.Undo();
        Assert.Equal([first.Id], editor.Spaces.Select(s => s.Id));
        Assert.True(editor.CanRedo);

        editor.Redo();
        Assert.Equal([first.Id, second.Id], editor.Spaces.Select(s => s.Id));
        editor.Redo();
        Assert.Equal(SpaceType.Pmr, editor.Spaces[1].Type);
        Assert.False(editor.CanRedo);

        editor.Undo();
        editor.Undo();
        editor.Undo();
        Assert.Empty(editor.Spaces);
        Assert.False(editor.CanUndo);
        editor.Undo(); // nothing left: no change
        Assert.Empty(editor.Spaces);
    }

    [Fact]
    public void Undo_brings_back_a_deleted_zone_with_its_spaces_and_a_whole_drag_is_one_action()
    {
        var editor = new Harness().Create();
        var zone = editor.DrawZone(100, 100, 700, 300);
        editor.PlaceSpace(150, 200);
        editor.PlaceSpace(250, 200);

        editor.BeginMove(ElementKind.Zone, zone.Id, 400, 200);
        editor.DragTo(450, 200);
        editor.DragTo(500, 250);
        Assert.False(editor.CanUndo); // not during a drag
        editor.EndDrag();
        Assert.Equal(500, editor.Zones[0].X);

        editor.Select(ElementKind.Zone, zone.Id);
        editor.DeleteSelected();
        Assert.Empty(editor.Zones);
        Assert.Empty(editor.Spaces);

        editor.Undo();
        Assert.Single(editor.Zones);
        Assert.All(editor.Spaces, s => Assert.Equal(zone.Id, s.ZoneId));
        Assert.Equal(2, editor.Spaces.Count);

        editor.Undo(); // the whole drag at once
        Assert.Equal(400, editor.Zones[0].X);
    }

    [Fact]
    public void A_new_action_after_undo_clears_redo()
    {
        var editor = new Harness().Create();
        editor.PlaceSpace(100, 100);
        editor.Undo();
        Assert.True(editor.CanRedo);

        editor.PlaceEntrance(500, 500);
        Assert.False(editor.CanRedo);
        Assert.Empty(editor.Spaces);
    }

    [Fact]
    public void Undo_keeps_at_least_the_last_20_actions()
    {
        Assert.True(EditorState.HistoryLimit >= 20);
        var editor = new Harness().Create();
        for (var i = 0; i < EditorState.HistoryLimit + 5; i++)
        {
            editor.PlaceEntrance(10 * i, 100);
        }

        var undone = 0;
        while (editor.CanUndo)
        {
            editor.Undo();
            undone++;
        }

        Assert.Equal(EditorState.HistoryLimit, undone);
        Assert.Equal(5, editor.Entrances.Count); // the 5 oldest actions are out of the history
    }

    [Fact]
    public async Task Undo_and_redo_are_saved_by_the_autosave()
    {
        var harness = new Harness();
        var editor = harness.Create();
        editor.PlaceSpace(100, 100);
        await harness.ElapseAsync();
        Assert.Single(harness.Sent[^1].Spaces);

        editor.Undo();
        Assert.Equal(SaveState.Pending, editor.SaveState);
        await harness.ElapseAsync();
        Assert.Empty(harness.Sent[^1].Spaces);

        editor.Redo();
        await harness.ElapseAsync();
        Assert.Single(harness.Sent[^1].Spaces);
        Assert.Equal(SaveState.Saved, editor.SaveState);
    }

    [Fact]
    public async Task A_refused_save_clears_the_history()
    {
        var harness = new Harness();
        harness.Replies.Enqueue(_ => new SaveOutcome(null, Refused: true, Message: "refused"));
        var editor = harness.Create();
        editor.PlaceSpace(100, 100);

        await editor.SaveNowAsync();

        Assert.Empty(editor.Spaces);
        Assert.False(editor.CanUndo);
        Assert.False(editor.CanRedo);
    }

    // ---- Auto-fill (T052) -----------------------------------------------------------------------------

    [Fact]
    public void Auto_fill_replaces_the_zone_spaces_and_remembers_count_and_angle()
    {
        var editor = new Harness().Create();
        var zone = editor.DrawZone(100, 100, 1100, 200); // 1000 × 100
        var outside = editor.PlaceSpace(1500, 800);
        editor.PlaceSpace(150, 150);

        var result = editor.FillZone(zone.Id, 20, 90);

        Assert.True(result.Succeeded);
        Assert.Equal(20, editor.SpacesInZone(zone.Id));
        Assert.Contains(editor.Spaces, s => s.Id == outside.Id);
        Assert.Equal(21, editor.Spaces.Count);
        Assert.Equal((20, 90), (editor.Zones[0].SpaceCount, editor.Zones[0].Angle));
        Assert.Equal((ElementKind.Zone, zone.Id), (editor.SelectedKind, editor.SelectedId));

        Assert.True(editor.FillZone(zone.Id, 18, 60).Succeeded); // regenerate
        Assert.Equal(18, editor.SpacesInZone(zone.Id));
        Assert.Equal((18, 60), (editor.Zones[0].SpaceCount, editor.Zones[0].Angle));
    }

    [Fact]
    public void A_refused_auto_fill_changes_nothing_and_adds_no_undo_step()
    {
        var editor = new Harness().Create();
        var zone = editor.DrawZone(100, 100, 1100, 200);
        editor.PlaceSpace(150, 150);
        var before = editor.ToLayout();

        var result = editor.FillZone(zone.Id, 40, 90); // 25 × 100: 1:4

        Assert.Equal(AutoFillProblem.TooNarrow, result.Problem);
        Assert.Equal(before.Spaces, editor.ToLayout().Spaces);
        Assert.Equal(before.Zones, editor.ToLayout().Zones);
        editor.Undo(); // undoes the hand-placed space, not a fill
        Assert.Empty(editor.Spaces);
        Assert.Equal(AutoFillProblem.Invalid, editor.FillZone(Guid.NewGuid(), 20, 90).Problem);
    }

    [Fact]
    public void One_auto_fill_or_regenerate_is_one_undo_step()
    {
        var editor = new Harness().Create();
        var zone = editor.DrawZone(100, 100, 1100, 200);
        editor.FillZone(zone.Id, 20, 90);
        editor.FillZone(zone.Id, 15, 45);

        editor.Undo();
        Assert.Equal(20, editor.SpacesInZone(zone.Id));
        Assert.Equal(90, editor.Zones[0].Angle);

        editor.Undo();
        Assert.Equal(0, editor.SpacesInZone(zone.Id));
        Assert.Null(editor.Zones[0].SpaceCount);

        editor.Redo();
        Assert.Equal(20, editor.SpacesInZone(zone.Id));
    }

    [Fact]
    public void Generated_spaces_edit_like_hand_placed_ones_and_their_codes_skip_other_levels()
    {
        var editor = new Harness().Create(codes: ["A01", "A03"]);
        var zone = editor.DrawZone(100, 100, 1100, 200);
        editor.FillZone(zone.Id, 20, 90);

        Assert.Equal("A02", editor.Spaces[0].Code);
        Assert.DoesNotContain(editor.Spaces, s => s.Code is "A01" or "A03");

        var space = editor.Spaces[0];
        editor.SetSpaceType(space.Id, SpaceType.Pmr);
        editor.Select(ElementKind.Space, editor.Spaces[1].Id);
        editor.DeleteSelected();

        Assert.Equal(SpaceType.Pmr, editor.Spaces[0].Type);
        Assert.Equal(19, editor.SpacesInZone(zone.Id));
    }

    // ---- Read-only view (T071) ------------------------------------------------------------------------

    [Fact]
    public async Task In_read_only_mode_every_edit_is_ignored_and_nothing_is_saved()
    {
        var harness = new Harness();
        var editor = harness.Create();
        var zone = editor.DrawZone(100, 100, 1100, 200);
        var space = editor.PlaceSpace(1500, 800);
        var aisle = editor.DrawAisle(100, 500, 600, 560);
        var entrance = editor.PlaceEntrance(50, 50);
        await harness.ElapseAsync();
        var sent = harness.Sent.Count;
        var before = editor.ToLayout();

        editor.ReadOnly = true;
        editor.PlaceSpace(300, 300);
        editor.DrawZone(100, 900, 600, 1000);
        editor.DrawAisle(1000, 1000, 1500, 1060);
        editor.PlaceEntrance(700, 700);
        editor.BeginMove(ElementKind.Space, space.Id, 1500, 800);
        editor.DragTo(1700, 900);
        editor.EndDrag();
        editor.Select(ElementKind.Space, space.Id);
        editor.BeginResize(1525, 850);
        editor.DragTo(1600, 950);
        editor.EndDrag();
        editor.SetSpaceCode(space.Id, "Z99");
        editor.SetSpaceType(space.Id, SpaceType.Pmr);
        editor.SetOutOfService(space.Id, true);
        editor.SetAisleDirection(aisle.Id, AisleDirection.OneWay);
        editor.SetEntranceKind(entrance.Id, EntranceKind.Exit);
        Assert.False(editor.FillZone(zone.Id, 20, 90).Succeeded);
        editor.Select(ElementKind.Zone, zone.Id);
        editor.DeleteSelected();
        Assert.False(editor.CanUndo);
        editor.Undo();

        Assert.Equivalent(before, editor.ToLayout(), strict: true);
        Assert.False(editor.HasUnsavedChanges);
        Assert.DoesNotContain(harness.Delays, d => !d.Done.Task.IsCompleted);
        Assert.Equal(sent, harness.Sent.Count);
    }

    [Fact]
    public void Switching_read_only_on_and_off_keeps_the_loaded_layout_and_editing_works_again()
    {
        var editor = new Harness().Create();
        editor.PlaceSpace(100, 100);
        var loaded = editor.ToLayout();

        editor.ReadOnly = true;
        Assert.Equivalent(loaded, editor.ToLayout(), strict: true);
        Assert.Null(editor.SelectedId); // nothing selected in the view

        editor.ReadOnly = false;
        Assert.Equivalent(loaded, editor.ToLayout(), strict: true);
        Assert.True(editor.CanUndo); // the history is still there
        editor.PlaceSpace(300, 100);
        Assert.Equal(2, editor.Spaces.Count);
    }

    [Fact]
    public void A_drag_under_way_ends_before_read_only_starts()
    {
        var editor = new Harness().Create();
        var space = editor.PlaceSpace(100, 100);
        editor.BeginMove(ElementKind.Space, space.Id, 100, 100);
        editor.DragTo(300, 100);

        editor.ReadOnly = true;

        Assert.False(editor.IsDragging);
        Assert.Equal(300, editor.Spaces[0].X); // the move is kept, as an action of its own
    }

    [Fact]
    public void Footer_counts_spaces_pmr_and_electric_out_of_service_included()
    {
        var layout = new LevelLayout(
            [],
            [Space("A01"), Space("A02", type: SpaceType.Pmr), Space("A03", type: SpaceType.Electric) with { OutOfService = true },
             Space("A04", type: SpaceType.Electric)],
            [], []);

        Assert.Equal((4, 1, 2), new Harness().Create(layout).Counts);
    }

    // ---- Autosave -------------------------------------------------------------------------------------

    [Fact]
    public async Task Changes_are_saved_once_1_second_after_the_last_one()
    {
        var harness = new Harness();
        var editor = harness.Create();

        editor.PlaceSpace(100, 100);
        editor.PlaceSpace(300, 100);
        Assert.Equal(SaveState.Pending, editor.SaveState);
        Assert.All(harness.Delays, d => Assert.Equal(TimeSpan.FromSeconds(1), d.Delay));
        Assert.True(harness.Delays[0].Done.Task.IsCanceled); // the second change restarted the delay
        Assert.Empty(harness.Sent);

        await harness.ElapseAsync();

        var sent = Assert.Single(harness.Sent);
        Assert.Equal(2, sent.Spaces.Count);
        Assert.Equal(SaveState.Saved, editor.SaveState);
        Assert.False(editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task The_status_is_Saving_during_the_save_and_a_change_meanwhile_is_saved_next()
    {
        var harness = new Harness { HeldSave = new TaskCompletionSource() };
        var editor = harness.Create();
        editor.PlaceSpace(100, 100);

        var saving = editor.SaveNowAsync();
        Assert.Equal(SaveState.Saving, editor.SaveState);
        editor.PlaceSpace(300, 100); // while the first save runs

        harness.HeldSave.SetResult();
        await saving;
        Assert.Equal(SaveState.Pending, editor.SaveState);

        harness.HeldSave = null;
        await harness.ElapseAsync();
        Assert.Equal(2, harness.Sent.Count);
        Assert.Equal(2, harness.Sent[1].Spaces.Count);
        Assert.Equal(SaveState.Saved, editor.SaveState);
    }

    [Fact]
    public async Task A_failed_save_keeps_the_change_as_not_saved_and_the_retry_saves_it()
    {
        var harness = new Harness();
        harness.Replies.Enqueue(_ => throw new HttpRequestException("offline"));
        var editor = harness.Create();
        editor.PlaceSpace(100, 100);

        await editor.SaveNowAsync();
        Assert.Equal(SaveState.NotSaved, editor.SaveState);
        Assert.Single(editor.Spaces);
        Assert.True(editor.HasUnsavedChanges);

        await editor.RetryAsync();
        Assert.Equal(SaveState.Saved, editor.SaveState);
        Assert.Equal(2, harness.Sent.Count);
    }

    [Fact]
    public async Task A_refused_save_goes_back_to_the_last_saved_layout_and_shows_the_problem()
    {
        var harness = new Harness();
        var stored = new LevelLayout([], [Space("A01")], [], []);
        var editor = harness.Create(stored);
        harness.Replies.Enqueue(_ => new SaveOutcome(null, Refused: true, Message: "Code déjà utilisé", Items: ["A02"]));

        editor.PlaceSpace(500, 500);
        Assert.Equal(2, editor.Spaces.Count);
        await editor.SaveNowAsync();

        Assert.Equal(["A01"], editor.Spaces.Select(s => s.Code));
        Assert.Equal(SaveState.Saved, editor.SaveState);
        Assert.Equal("Code déjà utilisé", editor.ProblemMessage);
        Assert.Equal(["A02"], editor.ProblemItems);
        Assert.Null(editor.SelectedId); // the refused space is gone

        editor.DismissProblem();
        Assert.Null(editor.ProblemMessage);
    }

    [Fact]
    public async Task Nothing_changed_means_nothing_is_sent()
    {
        var harness = new Harness();
        var editor = harness.Create(new LevelLayout([], [Space("A01")], [], []));

        editor.BeginMove(ElementKind.Space, editor.Spaces[0].Id, 100, 100);
        editor.DragTo(102, 103); // less than half a grid step
        editor.EndDrag();
        await editor.SaveNowAsync();

        Assert.Empty(harness.Sent);
        Assert.Equal(SaveState.Saved, editor.SaveState);
    }

    [Fact]
    public void Tools_have_their_keyboard_letters()
    {
        Assert.Equal(EditorTool.Space, EditorTools.FromKey('p'));
        Assert.Equal(EditorTool.Select, EditorTools.FromKey('V'));
        Assert.Equal(EditorTool.Entrance, EditorTools.FromKey('e'));
        Assert.Null(EditorTools.FromKey('x'));
        Assert.Equal(["V", "P", "Z", "A", "E"], EditorTools.All.Select(t => t.Key.ToString()));
    }
}
