using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.ParkingBuilder.Canvas;

/// <summary>The drawing tools of the left panel (mockup 5), with their keyboard letters.</summary>
public enum EditorTool
{
    Select,
    Space,
    Zone,
    Aisle,
    Entrance,
}

/// <summary>Kinds of layout element.</summary>
public enum ElementKind
{
    Zone,
    Space,
    Aisle,
    Entrance,
}

/// <summary>What the status line says about the level (FR-011, research.md B3).</summary>
public enum SaveState
{
    /// <summary>Everything shown is stored.</summary>
    Saved,

    /// <summary>A change waits for the autosave (about 1 s after the last change).</summary>
    Pending,

    Saving,

    /// <summary>The last save failed (network or server); the change is kept and can be retried.</summary>
    NotSaved,
}

/// <summary>Why a space code typed in the side panel is refused.</summary>
public enum CodeProblem
{
    None,
    Invalid,
    Duplicate,
}

/// <summary>
/// Reply of one layout save. <see cref="Saved"/> on success; otherwise <see cref="Refused"/> is true when
/// the API refused the layout itself (<c>400</c>/<c>409</c>: the editor goes back to the last saved
/// layout), false when the save just failed (network, server: the editor keeps the change for a retry).
/// </summary>
public sealed record SaveOutcome(LevelLayout? Saved, bool Refused = false, string? Message = null, IReadOnlyList<string>? Items = null)
{
    public static SaveOutcome Success(LevelLayout saved) => new(saved);
}

/// <summary>
/// A detected space waiting for the Owner (003 data-model.md SpaceSuggestion): a local id and its rotated
/// rectangle in pixels of the stored level image. Never saved.
/// </summary>
public sealed record SpaceSuggestion(int Id, PixelRectDto Pixels, bool Adjusted = false);

/// <summary>
/// What one detection run gave (003 US4): the rectangles in pixels of the browser's copy of
/// <see cref="CopyWidth"/> pixels, or the localized message of why there are none (unavailable, already
/// running, unreachable…).
/// </summary>
public sealed record DetectionAnswer(IReadOnlyList<PixelRectDto>? Spaces, int CopyWidth, string? Message)
{
    public static DetectionAnswer Found(IReadOnlyList<PixelRectDto> spaces, int copyWidth) => new(spaces, copyWidth, null);

    public static DetectionAnswer Failed(string? message) => new(null, 0, message);
}

/// <summary>A zone whose deletion must be confirmed: it holds <see cref="SpaceCount"/> spaces (research.md B4).</summary>
public sealed record ZoneDeletion(string Letter, int SpaceCount);

/// <summary>
/// The level being edited in the builder (US3; research.md B3, B4, B5): its layout in memory, the tool,
/// the selection, snapping and the drag / resize / rotate maths, new ids, free codes and zone letters,
/// the footer counts and the autosave. Pure C# so it is unit-tested; the canvas only turns pointer events
/// into calls here. Elements are immutable records: a changed element is a new instance, so each shape
/// component re-renders only when its own element changes.
/// </summary>
public sealed class EditorState
{
    /// <summary>Autosave delay after the last change (B3).</summary>
    public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    /// <summary>A space placed with the "Place" tool: about the size of mockup 5's spaces at 100 % (1:2).</summary>
    public const double SpaceWidth = 50;
    public const double SpaceLength = 100;

    /// <summary>A zone or aisle created with a click instead of a drag.</summary>
    public const double ZoneWidth = 500;
    public const double ZoneLength = 100;
    public const double AisleWidth = 70;
    public const double AisleLength = 500;

    /// <summary>Smallest side of a drawn or resized shape; a shorter drag counts as a click.</summary>
    public const double MinSize = Board.MinSpaceSize;

    /// <summary>Rotation steps of the rotate handle, in degrees.</summary>
    public const double RotationStep = 15;

    /// <summary>Prefix of the code of a space placed outside any zone ("P" for place: P01, P02…).</summary>
    public const string LooseSpacePrefix = "P";

    /// <summary>How many actions Undo can go back (Med asked for at least 20, B4).</summary>
    public const int HistoryLimit = 50;

    private readonly Func<LevelLayout, CancellationToken, Task<SaveOutcome>> save;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private readonly HashSet<string> otherCodes;
    private readonly HashSet<string> otherLetters;

    private List<ZoneDto> zones = [];
    private List<SpaceDto> spaces = [];
    private List<AisleDto> aisles = [];
    private List<EntranceDto> entrances = [];
    private LevelLayout lastSaved;

    // Undo / redo (B4): the layout after the last action, and the layouts before (undo) and after (redo) it.
    private readonly LinkedList<LevelLayout> undo = new();
    private readonly Stack<LevelLayout> redo = new();
    private LevelLayout committed;

    private CancellationTokenSource? debounce;
    private bool saving;
    private int version;
    private int savedVersion;

    private Drag? drag;

    /// <param name="layout">The level as stored.</param>
    /// <param name="otherCodes">Space codes used on the parking's other levels (from <c>ParkingDetails.spaceCodes</c>).</param>
    /// <param name="otherLetters">Zone letters used on the other levels (from <c>ParkingDetails.zoneLetters</c>).</param>
    /// <param name="save">Saves the whole level (<c>PUT …/layout</c>).</param>
    /// <param name="delay">Waits before an autosave; tests replace it.</param>
    /// <param name="saveImagePlacement">
    /// 003: saves the level image's placement and hidden flag (<c>PUT …/image/placement</c>); true when saved.
    /// </param>
    /// <param name="time">003 US4: the clock of the detection's 10 s line and 60 s stop; tests replace it.</param>
    public EditorState(
        LevelLayout layout,
        IEnumerable<string> otherCodes,
        IEnumerable<string> otherLetters,
        Func<LevelLayout, CancellationToken, Task<SaveOutcome>> save,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<ImagePlacementDto, CancellationToken, Task<bool>>? saveImagePlacement = null,
        TimeProvider? time = null)
    {
        this.save = save;
        this.saveImagePlacement = saveImagePlacement;
        this.delay = delay ?? Task.Delay;
        this.time = time ?? TimeProvider.System;
        this.otherCodes = otherCodes.Select(LayoutValidation.NormalizeCode).ToHashSet(StringComparer.Ordinal);
        this.otherLetters = otherLetters.Select(LayoutValidation.NormalizeCode).ToHashSet(StringComparer.Ordinal);
        lastSaved = LayoutValidation.Normalize(layout);
        committed = lastSaved;
        Load(lastSaved);
    }

    /// <summary>Raised after any change of what the builder shows (layout, tool, selection, save state).</summary>
    public event Action? Changed;

    public IReadOnlyList<ZoneDto> Zones => zones;

    public IReadOnlyList<SpaceDto> Spaces => spaces;

    public IReadOnlyList<AisleDto> Aisles => aisles;

    public IReadOnlyList<EntranceDto> Entrances => entrances;

    public EditorTool Tool { get; private set; } = EditorTool.Select;

    public Guid? SelectedId { get; private set; }

    public ElementKind? SelectedKind { get; private set; }

    public SaveState SaveState { get; private set; } = SaveState.Saved;

    /// <summary>The localized message of the last failed or refused save, until the next good one.</summary>
    public string? ProblemMessage { get; private set; }

    /// <summary>Lines under <see cref="ProblemMessage"/> (e.g. the codes of <c>duplicate_space_code</c>).</summary>
    public IReadOnlyList<string> ProblemItems { get; private set; } = [];

    /// <summary>True while a drag, resize or rotation is under way (of an element or of the level image).</summary>
    public bool IsDragging => drag is not null || imageDrag is not null || suggestionDrag is not null;

    private bool readOnly;

    /// <summary>
    /// The read-only view (US7, FR-018, FR-026): every edit is ignored and nothing is saved; the layout
    /// stays loaded when it is switched on or off (spec edge case). A drag under way ends first.
    /// </summary>
    public bool ReadOnly
    {
        get => readOnly;
        set
        {
            if (value == readOnly)
            {
                return;
            }

            if (value)
            {
                EndDrag();
                (SelectedKind, SelectedId, SelectedSuggestionId) = (null, null, null);
                ImageAdjusting = false;
            }

            readOnly = value;
            Notify();
        }
    }

    /// <summary>Footer counts (FR-010): spaces, PMR, electric; out-of-service spaces included.</summary>
    public (int Spaces, int Pmr, int Electric) Counts =>
        (spaces.Count, spaces.Count(s => s.Type == SpaceType.Pmr), spaces.Count(s => s.Type == SpaceType.Electric));

    public SpaceDto? SelectedSpace => SelectedKind == ElementKind.Space ? spaces.Find(s => s.Id == SelectedId) : null;

    public ZoneDto? SelectedZone => SelectedKind == ElementKind.Zone ? zones.Find(z => z.Id == SelectedId) : null;

    public AisleDto? SelectedAisle => SelectedKind == ElementKind.Aisle ? aisles.Find(a => a.Id == SelectedId) : null;

    public EntranceDto? SelectedEntrance => SelectedKind == ElementKind.Entrance ? entrances.Find(e => e.Id == SelectedId) : null;

    /// <summary>The whole level as it is now, for the save.</summary>
    public LevelLayout ToLayout() => new([.. zones], [.. spaces], [.. aisles], [.. entrances]);

    /// <summary>A value on the 10-unit grid (B5).</summary>
    public static double Snap(double value) => Math.Round(value / Board.Snap) * Board.Snap;

    public void SetTool(EditorTool tool)
    {
        Tool = tool;
        ImageAdjusting = false; // a drawing tool ends "Ajuster l'image"
        Notify();
    }

    public void Select(ElementKind kind, Guid id)
    {
        (SelectedKind, SelectedId, SelectedSuggestionId) = (kind, id, null);
        Notify();
    }

    public void ClearSelection()
    {
        (SelectedKind, SelectedId, SelectedSuggestionId) = (null, null, null);
        Notify();
    }

    // ---- Creating -------------------------------------------------------------------------------------

    /// <summary>
    /// "Place" tool: a Standard space centred on the point (snapped, kept on the board), selected. Inside a
    /// zone it belongs to that zone, takes its rotation and a code from its letter; elsewhere its code is
    /// P01, P02… Codes are free in the whole parking (FR-009, B7).
    /// </summary>
    public SpaceDto PlaceSpace(double x, double y)
    {
        var zone = ZoneAt(x, y);
        var rotation = zone?.Rotation ?? 0;
        var (cx, cy) = KeepOnBoard(new Shape(Snap(x), Snap(y), SpaceWidth, SpaceLength, rotation));
        var space = new SpaceDto(
            Guid.NewGuid(), zone?.Id, NextCode(zone?.Letter ?? LooseSpacePrefix), SpaceType.Standard, false,
            cx, cy, SpaceWidth, SpaceLength, rotation);
        if (ReadOnly)
        {
            return space; // not added
        }

        spaces.Add(space);
        SelectAndTouch(ElementKind.Space, space.Id);
        return space;
    }

    /// <summary>"Zone" tool: a zone over the dragged rectangle (or a default one for a click), with the next free letter (D2).</summary>
    public ZoneDto DrawZone(double x1, double y1, double x2, double y2)
    {
        var (x, y, width, length) = DrawnRectangle(x1, y1, x2, y2, ZoneWidth, ZoneLength);
        var (cx, cy) = KeepOnBoard(new Shape(x, y, width, length, 0));
        var letter = ZoneLetters.Next(otherLetters.Concat(zones.Select(z => z.Letter ?? "")));
        var zone = new ZoneDto(Guid.NewGuid(), letter, cx, cy, width, length, 0, null, null);
        if (ReadOnly)
        {
            return zone; // not added
        }

        zones.Add(zone);
        SelectAndTouch(ElementKind.Zone, zone.Id);
        return zone;
    }

    /// <summary>
    /// "Aisle" tool: a two-way aisle over the dragged rectangle. Its length follows the longer side of the
    /// drag and points the way the pointer moved, so a one-way arrow follows the drag (B13); a click gives
    /// a default aisle pointing right.
    /// </summary>
    public AisleDto DrawAisle(double x1, double y1, double x2, double y2)
    {
        var (dx, dy) = (Snap(x2) - Snap(x1), Snap(y2) - Snap(y1));
        double x, y, width, length, rotation;
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < MinSize || Math.Min(Math.Abs(dx), Math.Abs(dy)) < MinSize)
        {
            (x, y, width, length, rotation) = (Snap(x1), Snap(y1), AisleWidth, AisleLength, 270);
        }
        else if (Math.Abs(dx) >= Math.Abs(dy))
        {
            (x, y, width, length, rotation) = (Snap(x1) + (dx / 2), Snap(y1) + (dy / 2), Math.Abs(dy), Math.Abs(dx), dx > 0 ? 270 : 90);
        }
        else
        {
            (x, y, width, length, rotation) = (Snap(x1) + (dx / 2), Snap(y1) + (dy / 2), Math.Abs(dx), Math.Abs(dy), dy > 0 ? 0 : 180);
        }

        var (cx, cy) = KeepOnBoard(new Shape(x, y, width, length, rotation));
        var aisle = new AisleDto(Guid.NewGuid(), cx, cy, width, length, rotation, AisleDirection.TwoWay);
        if (ReadOnly)
        {
            return aisle; // not added
        }

        aisles.Add(aisle);
        SelectAndTouch(ElementKind.Aisle, aisle.Id);
        return aisle;
    }

    /// <summary>"Entrance / exit" tool: an entrance marker on the point (snapped, on the board).</summary>
    public EntranceDto PlaceEntrance(double x, double y)
    {
        var entrance = new EntranceDto(
            Guid.NewGuid(), Math.Clamp(Snap(x), 0, Board.Width), Math.Clamp(Snap(y), 0, Board.Height), EntranceKind.Entrance);
        if (ReadOnly)
        {
            return entrance; // not added
        }

        entrances.Add(entrance);
        SelectAndTouch(ElementKind.Entrance, entrance.Id);
        return entrance;
    }

    // ---- Moving, resizing, rotating -------------------------------------------------------------------

    /// <summary>Starts moving an element from the board point where the pointer went down; it gets selected.</summary>
    public void BeginMove(ElementKind kind, Guid id, double x, double y)
    {
        if (ReadOnly)
        {
            return;
        }

        (SelectedKind, SelectedId, SelectedSuggestionId) = (kind, id, null);
        drag = new Drag(DragMode.Move, kind, id, x, y, ToLayout());
        Notify();
    }

    /// <summary>Starts resizing the selected zone, space or aisle from its own bottom-right corner.</summary>
    public void BeginResize(double x, double y) => BeginTransform(DragMode.Resize, x, y);

    /// <summary>Starts rotating the selected zone, space or aisle around its centre.</summary>
    public void BeginRotate(double x, double y) => BeginTransform(DragMode.Rotate, x, y);

    /// <summary>
    /// Follows the pointer during a move, resize or rotation. Steps are snapped (10 units, 15°); a step
    /// that would leave the board is not taken, so shapes always stay inside it. A zone carries its spaces.
    /// The level image and a suggestion (003) rotate freely; <paramref name="snap"/> (Shift held) gives them 15° steps.
    /// </summary>
    public void DragTo(double x, double y, bool snap = false)
    {
        if (imageDrag is { } image)
        {
            if (DragImageTo(image, x, y, snap))
            {
                Notify();
            }

            return;
        }

        if (suggestionDrag is { } adjusting)
        {
            if (DragSuggestionTo(adjusting, x, y, snap))
            {
                Notify();
            }

            return;
        }

        if (drag is not { } d)
        {
            return;
        }

        var moved = d.Mode switch
        {
            DragMode.Move => MoveTo(d, Snap(x - d.StartX), Snap(y - d.StartY)),
            DragMode.Resize => ResizeTo(d, x, y),
            _ => RotateTo(d, x, y),
        };

        if (moved)
        {
            Notify();
        }
    }

    /// <summary>Ends the drag; a change is then saved (B3). A moved space joins the zone it is dropped in, or none.</summary>
    public void EndDrag()
    {
        if (imageDrag is { } image)
        {
            imageDrag = null;
            if (Image is not null && Image.Placement != image.Before)
            {
                MarkImageChanged(); // saved like the layout, but not an undo step (spec assumption)
            }
            else
            {
                Notify();
            }

            return;
        }

        if (suggestionDrag is not null)
        {
            suggestionDrag = null; // a suggestion isn't part of the layout: no undo step, nothing saved
            Notify();
            return;
        }

        if (drag is not { } d)
        {
            return;
        }

        drag = null;
        if (d.Mode == DragMode.Move && d.Kind == ElementKind.Space && spaces.FindIndex(s => s.Id == d.Id) is var i and >= 0)
        {
            var space = spaces[i];
            var zoneId = ZoneAt(space.X, space.Y)?.Id;
            if (zoneId != space.ZoneId)
            {
                spaces[i] = space with { ZoneId = zoneId };
            }
        }

        if (!LayoutsEqual(d.Before, ToLayout()))
        {
            Touch();
        }
        else
        {
            Notify();
        }
    }

    // ---- Side panel -----------------------------------------------------------------------------------

    /// <summary>
    /// The code a space may take: valid (B7) and not used by another space of the parking (FR-009), so the
    /// refusal is explained before anything is saved (US3 scenario 5).
    /// </summary>
    public CodeProblem CheckCode(Guid spaceId, string? code)
    {
        var normalized = LayoutValidation.NormalizeCode(code);
        if (!LayoutValidation.IsValidCode(normalized))
        {
            return CodeProblem.Invalid;
        }

        return otherCodes.Contains(normalized) || spaces.Any(s => s.Id != spaceId && s.Code == normalized)
            ? CodeProblem.Duplicate
            : CodeProblem.None;
    }

    /// <summary>Gives a space a new code (upper-cased); a refused code changes nothing.</summary>
    public CodeProblem SetSpaceCode(Guid spaceId, string? code)
    {
        if (ReadOnly)
        {
            return CodeProblem.None; // nothing changes
        }

        var problem = CheckCode(spaceId, code);
        if (problem == CodeProblem.None)
        {
            UpdateSpace(spaceId, s => s with { Code = LayoutValidation.NormalizeCode(code) });
        }

        return problem;
    }

    public void SetSpaceType(Guid spaceId, SpaceType type) => UpdateSpace(spaceId, s => s with { Type = type });

    public void SetOutOfService(Guid spaceId, bool outOfService) => UpdateSpace(spaceId, s => s with { OutOfService = outOfService });

    public void SetAisleDirection(Guid aisleId, AisleDirection direction)
    {
        if (!ReadOnly && aisles.FindIndex(a => a.Id == aisleId) is var i and >= 0 && aisles[i].Direction != direction)
        {
            aisles[i] = aisles[i] with { Direction = direction };
            Touch();
        }
    }

    public void SetEntranceKind(Guid entranceId, EntranceKind kind)
    {
        if (!ReadOnly && entrances.FindIndex(e => e.Id == entranceId) is var i and >= 0 && entrances[i].Kind != kind)
        {
            entrances[i] = entrances[i] with { Kind = kind };
            Touch();
        }
    }

    // ---- Auto-fill (US4) ------------------------------------------------------------------------------

    /// <summary>How many spaces a zone holds (what "Régénérer les places" would replace, FR-014).</summary>
    public int SpacesInZone(Guid zoneId) => spaces.Count(s => s.ZoneId == zoneId);

    /// <summary>
    /// "Générer / Régénérer les places" (FR-012–FR-014, B6): replaces all the zone's spaces with
    /// <paramref name="count"/> new ones at <paramref name="angle"/> and stores both settings on the zone,
    /// as ONE action (one Undo step), then the autosave. A refused generation changes nothing. The
    /// builder asks for confirmation first when the zone already has spaces.
    /// </summary>
    public AutoFillResult FillZone(Guid zoneId, int count, int angle)
    {
        if (ReadOnly || drag is not null || zones.FindIndex(z => z.Id == zoneId) is not (var i and >= 0))
        {
            return new AutoFillResult([], AutoFillProblem.Invalid) { Count = count };
        }

        var zone = zones[i];
        var used = spaces.Where(s => s.ZoneId != zoneId).Select(s => s.Code ?? "").Concat(otherCodes);
        var result = AutoFill.Generate(zone, count, angle, used);
        if (!result.Succeeded)
        {
            return result;
        }

        spaces.RemoveAll(s => s.ZoneId == zoneId);
        spaces.AddRange(result.Spaces);
        zones[i] = zone with { SpaceCount = count, Angle = angle };
        SelectAndTouch(ElementKind.Zone, zoneId);
        return result;
    }

    /// <summary>
    /// What the builder must confirm before <see cref="DeleteSelected"/>: the selected zone when it holds
    /// spaces ("Supprimer la zone A et ses 10 places ?"). Null when no dialog is needed: a single space,
    /// aisle or entrance, or an empty zone (B4; Undo can bring them back).
    /// </summary>
    public ZoneDeletion? DeletionToConfirm()
    {
        if (SelectedZone is not { } zone)
        {
            return null;
        }

        var count = spaces.Count(s => s.ZoneId == zone.Id);
        return count > 0 ? new ZoneDeletion(zone.Letter ?? "", count) : null;
    }

    /// <summary>Deletes the selected element; a zone is deleted with its spaces (FR-017, B4).</summary>
    public void DeleteSelected()
    {
        if (ReadOnly || SelectedId is not { } id || drag is not null)
        {
            return;
        }

        var removed = SelectedKind switch
        {
            ElementKind.Zone => zones.RemoveAll(z => z.Id == id),
            ElementKind.Space => spaces.RemoveAll(s => s.Id == id),
            ElementKind.Aisle => aisles.RemoveAll(a => a.Id == id),
            ElementKind.Entrance => entrances.RemoveAll(e => e.Id == id),
            _ => 0,
        };

        if (SelectedKind == ElementKind.Zone)
        {
            spaces.RemoveAll(s => s.ZoneId == id);
        }

        (SelectedKind, SelectedId) = (null, null);
        if (removed > 0)
        {
            Touch();
        }
        else
        {
            Notify();
        }
    }

    // ---- Undo / redo ----------------------------------------------------------------------------------

    /// <summary>True when an action can be undone (not during a drag).</summary>
    public bool CanUndo => undo.Count > 0 && drag is null && !ReadOnly;

    /// <summary>True when an undone action can be done again (not during a drag).</summary>
    public bool CanRedo => redo.Count > 0 && drag is null && !ReadOnly;

    /// <summary>
    /// Ctrl+Z / the top bar's Undo: the level goes back to how it was before the last action (up to
    /// <see cref="HistoryLimit"/> actions). The result is saved by the normal autosave (B3, B4).
    /// </summary>
    public void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        redo.Push(committed);
        var previous = undo.Last!.Value;
        undo.RemoveLast();
        Restore(previous);
    }

    /// <summary>Ctrl+Y, Ctrl+Shift+Z / the top bar's Redo: does the last undone action again.</summary>
    public void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        Remember(committed);
        Restore(redo.Pop());
    }

    // ---- Autosave -------------------------------------------------------------------------------------

    /// <summary>
    /// Saves now (status Saving). On success the status is Saved, unless something changed meanwhile, which
    /// is saved next. A refused layout (<c>400</c>/<c>409</c>) is replaced by the last saved one and the
    /// problem is shown; a failed save keeps the change with status Not saved (retry, B3).
    /// </summary>
    public async Task SaveNowAsync()
    {
        if (ImagePending)
        {
            await SaveImageNowAsync().ConfigureAwait(false);
        }

        debounce?.Cancel();
        if (saving)
        {
            return; // the running save checks the version when it ends and saves again if needed
        }

        if (version == savedVersion)
        {
            SaveState = ImagePending ? SaveState.NotSaved : SaveState.Saved; // a placement that failed stays to retry
            Notify();
            return;
        }

        saving = true;
        SaveState = SaveState.Saving;
        Notify();

        var sentVersion = version;
        var layout = ToLayout();
        SaveOutcome outcome;
        try
        {
            outcome = await save(layout, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            outcome = new SaveOutcome(null);
        }
        finally
        {
            saving = false;
        }

        if (outcome.Saved is not null)
        {
            lastSaved = layout;
            savedVersion = sentVersion;
            (ProblemMessage, ProblemItems) = (null, []);
            if (version != savedVersion)
            {
                SaveState = SaveState.Pending;
                Notify();
                _ = ScheduleSaveAsync();
                return;
            }

            SaveState = imageSaving || imageVersion != imageSavedVersion ? SaveState.Pending : SaveState.Saved;
        }
        else if (outcome.Refused)
        {
            // Back to the stored level. The history is dropped: its steps lead to or through the refused layout.
            drag = null;
            Load(lastSaved);
            committed = lastSaved;
            undo.Clear();
            redo.Clear();
            savedVersion = ++version;
            SaveState = SaveState.Saved;
            (ProblemMessage, ProblemItems) = (outcome.Message, outcome.Items ?? []);
        }
        else
        {
            SaveState = SaveState.NotSaved;
            (ProblemMessage, ProblemItems) = (outcome.Message, outcome.Items ?? []);
        }

        Notify();
    }

    /// <summary>"Réessayer" after Not saved.</summary>
    public Task RetryAsync() => SaveNowAsync();

    /// <summary>True when a change hasn't been stored yet (before leaving the level).</summary>
    public bool HasUnsavedChanges => version != savedVersion || saving || ImagePending || imageSaving;

    /// <summary>Hides the problem message.</summary>
    public void DismissProblem()
    {
        (ProblemMessage, ProblemItems) = (null, []);
        Notify();
    }

    // ---- Level image (003 US1) ------------------------------------------------------------------------

    /// <summary>Smallest long side of the image on the board when scaled down, in canvas units.</summary>
    public const double MinImageSide = 50;

    /// <summary>Largest scale, as a multiple of the scale that fits the image on the board.</summary>
    public const double MaxImageZoom = 20;

    private readonly Func<ImagePlacementDto, CancellationToken, Task<bool>>? saveImagePlacement;
    private CancellationTokenSource? imageDebounce;
    private ImageDrag? imageDrag;
    private bool imageSaving;
    private int imageVersion;
    private int imageSavedVersion;

    /// <summary>
    /// The level's background image (type, size, placement, hidden), or null. Each level has its own
    /// <see cref="EditorState"/>, so the image is dropped on a level switch.
    /// </summary>
    public LevelImageInfo? Image { get; private set; }

    /// <summary>"Ajuster l'image": the image can be moved, scaled and rotated; otherwise it can't be touched (FR-002).</summary>
    public bool ImageAdjusting { get; private set; }

    /// <summary>The image's outline on the board, or null without an image.</summary>
    public Shape? ImageFrame => Image is { } i ? ImagePlacement.Frame(i.Placement, i.PixelWidth, i.PixelHeight) : null;

    /// <summary>A placement change waits for its save.</summary>
    private bool ImagePending => Image is not null && imageVersion != imageSavedVersion;

    /// <summary>Sets the image as stored (after loading the level, an upload or a replace), or none (removed).</summary>
    public void SetImage(LevelImageInfo? image)
    {
        imageDebounce?.Cancel();
        imageDrag = null;
        if (image is null || image.Version != Image?.Version)
        {
            // Waiting suggestions belong to the old image (FR-014); the page warned first (FR-021).
            ClearSuggestions();
        }

        Image = image;
        imageSavedVersion = imageVersion;
        if (image is null || image.Hidden)
        {
            ImageAdjusting = false;
        }

        Notify();
    }

    /// <summary>Turns "Ajuster l'image" on or off; on, the select tool is chosen and the selection cleared.</summary>
    public void SetImageAdjusting(bool on)
    {
        if (on && (ReadOnly || Image is null || Image.Hidden))
        {
            return;
        }

        if (on)
        {
            EndDrag();
            Tool = EditorTool.Select;
            (SelectedKind, SelectedId, SelectedSuggestionId) = (null, null, null);
        }

        ImageAdjusting = on;
        Notify();
    }

    /// <summary>"Masquer" / "Afficher" (FR-003): the placement is kept; saved like a placement change.</summary>
    public void SetImageHidden(bool hidden)
    {
        if (ReadOnly || Image is null || Image.Hidden == hidden)
        {
            return;
        }

        Image = Image with { Hidden = hidden };
        if (hidden)
        {
            ImageAdjusting = false;
        }

        MarkImageChanged();
    }

    /// <summary>True when the board point is on the shown image.</summary>
    public bool ImageContains(double x, double y) => Image is { Hidden: false } && ImageFrame is { } frame && frame.Contains(x, y);

    /// <summary>Starts moving the image ("Ajuster l'image").</summary>
    public void BeginImageMove(double x, double y) => BeginImageDrag(ImageDragMode.Move, x, y);

    /// <summary>Starts scaling the image from its bottom-right corner handle, around its centre.</summary>
    public void BeginImageScale(double x, double y) => BeginImageDrag(ImageDragMode.Scale, x, y);

    /// <summary>
    /// Starts rotating the image around its centre: free (to 0.1°), or in 15° steps while Shift is held
    /// (<see cref="DragTo"/>; Med, P-0084).
    /// </summary>
    public void BeginImageRotate(double x, double y) => BeginImageDrag(ImageDragMode.Rotate, x, y);

    /// <summary>The angle field of "Ajuster l'image": an exact rotation in degrees (any value, kept in [0, 360)).</summary>
    public void SetImageRotation(double degrees)
    {
        if (ReadOnly || Image is not { } image || !double.IsFinite(degrees))
        {
            return;
        }

        var rotation = ImagePlacement.NormalizeAngle(Math.Round(degrees, 1));
        if (rotation != image.Rotation)
        {
            Image = image with { Rotation = rotation };
            MarkImageChanged();
        }
    }

    /// <summary>Saves the placement now (status Saving); a failure leaves it waiting, with status Not saved.</summary>
    public async Task SaveImageNowAsync()
    {
        imageDebounce?.Cancel();
        if (saveImagePlacement is null || Image is not { } image || imageSaving || !ImagePending)
        {
            return;
        }

        imageSaving = true;
        SaveState = SaveState.Saving;
        Notify();

        var sent = imageVersion;
        bool saved;
        try
        {
            saved = await saveImagePlacement(image.Placement, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            saved = false;
        }
        finally
        {
            imageSaving = false;
        }

        if (saved)
        {
            imageSavedVersion = sent;
            if (ImagePending)
            {
                _ = ScheduleImageSaveAsync();
            }

            SaveState = saving ? SaveState.Saving
                : ImagePending || version != savedVersion ? SaveState.Pending
                : SaveState.Saved;
        }
        else
        {
            SaveState = SaveState.NotSaved;
        }

        Notify();
    }

    private enum ImageDragMode
    {
        Move,
        Scale,
        Rotate,
    }

    private sealed record ImageDrag(ImageDragMode Mode, double StartX, double StartY, ImagePlacementDto Before);

    private void BeginImageDrag(ImageDragMode mode, double x, double y)
    {
        if (!ReadOnly && ImageAdjusting && Image is { Hidden: false } image)
        {
            imageDrag = new ImageDrag(mode, x, y, image.Placement);
            Notify();
        }
    }

    private bool DragImageTo(ImageDrag d, double x, double y, bool snap)
    {
        if (Image is not { } image)
        {
            return false;
        }

        var p = d.Before;
        var angle = (Math.Atan2(y - p.Y, x - p.X) * 180 / Math.PI) + 90; // the handle is above the top edge
        angle = snap ? Math.Round(angle / RotationStep) * RotationStep : Math.Round(angle, 1);
        var next = d.Mode switch
        {
            // The centre stays on the board, so the image can always be found again.
            ImageDragMode.Move => p with
            {
                X = Math.Clamp(p.X + x - d.StartX, 0, Board.Width),
                Y = Math.Clamp(p.Y + y - d.StartY, 0, Board.Height),
            },
            ImageDragMode.Scale => p with { Scale = ScaledTo(d, image, x, y) },
            _ => p with { Rotation = ImagePlacement.NormalizeAngle(angle) },
        };

        if (next == image.Placement)
        {
            return false;
        }

        Image = image with { X = next.X, Y = next.Y, Scale = next.Scale, Rotation = next.Rotation };
        return true;
    }

    /// <summary>The scale after a corner drag: the pointer's distance to the centre against the start's, within limits.</summary>
    private static double ScaledTo(ImageDrag d, LevelImageInfo image, double x, double y)
    {
        var p = d.Before;
        var start = Math.Max(1, Math.Sqrt(Math.Pow(d.StartX - p.X, 2) + Math.Pow(d.StartY - p.Y, 2)));
        var now = Math.Sqrt(Math.Pow(x - p.X, 2) + Math.Pow(y - p.Y, 2));
        var longSide = Math.Max(image.PixelWidth, image.PixelHeight);
        var min = MinImageSide / longSide;
        var max = Math.Max(min, ImagePlacement.Fit(image.PixelWidth, image.PixelHeight).Scale * MaxImageZoom);
        return Math.Clamp(p.Scale * now / start, min, max);
    }

    private void MarkImageChanged()
    {
        imageVersion++;
        if (!saving && !imageSaving)
        {
            SaveState = SaveState.Pending;
        }

        Notify();
        _ = ScheduleImageSaveAsync();
    }

    private async Task ScheduleImageSaveAsync()
    {
        imageDebounce?.Cancel();
        var cts = new CancellationTokenSource();
        imageDebounce = cts;
        try
        {
            await delay(SaveDelay, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (imageDebounce == cts && !imageSaving)
        {
            await SaveImageNowAsync().ConfigureAwait(false);
        }
    }

    // ---- Detection and suggestions (003 US2, US3, US4) ------------------------------------------------

    /// <summary>The calm line shows after 10 s without an answer; the client stops at 60 s (FR-015, R7).</summary>
    public static readonly TimeSpan DetectionSlowAfter = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan DetectionLimit = TimeSpan.FromSeconds(60);

    private readonly TimeProvider time;
    private readonly List<SpaceSuggestion> suggestions = [];
    private int nextSuggestionId;
    private SuggestionDrag? suggestionDrag;
    private CancellationTokenSource? detectionRun;
    private bool detectionCancelled;

    /// <summary>
    /// The suggestions waiting for the Owner (data-model.md SpaceSuggestion): on screen only, never saved, not
    /// part of the layout (FR-008, FR-020). Each keeps its rectangle in stored-image pixels, so it follows the
    /// image when the image is moved, scaled or rotated (spec edge case); an adjustment is kept the same way.
    /// </summary>
    public IReadOnlyList<SpaceSuggestion> Suggestions => suggestions;

    /// <summary>US3: the id of the selected suggestion (one at a time, never with a layout element), or null.</summary>
    public int? SelectedSuggestionId { get; private set; }

    public SpaceSuggestion? SelectedSuggestion => SelectedSuggestionId is { } id ? suggestions.Find(s => s.Id == id) : null;

    /// <summary>Suggestions hidden as already drawn at the last detection; fixed until the next one (Q3 follow-up).</summary>
    public int AlreadyDrawn { get; private set; }

    /// <summary>The result line of the last detection, or null before any (contracts/api.md "Result wording").</summary>
    public DetectionWording? LastWording { get; private set; }

    /// <summary>A detection runs in this tab.</summary>
    public bool DetectionRunning { get; private set; }

    /// <summary>The detection has run 10 s without an answer: the calm "can take up to a minute" line shows (FR-015).</summary>
    public bool DetectionSlow { get; private set; }

    /// <summary>The message of the last detection that failed (unavailable, too long, already running…), else null.</summary>
    public string? DetectionMessage { get; private set; }

    /// <summary>The wording for the waiting suggestions now: shown = still waiting, hidden = fixed at detection.</summary>
    public DetectionWording Wording => SuggestionFilter.Wording(suggestions.Count, AlreadyDrawn);

    /// <summary>A suggestion's rectangle on the board, through the image's current placement.</summary>
    public Shape? SuggestionShape(SpaceSuggestion suggestion) =>
        Image is { } image ? ImagePlacement.ToBoard(image.Placement, image.PixelWidth, image.PixelHeight, suggestion.Pixels) : null;

    /// <summary>
    /// "Détecter" / "Réessayer" (FR-006, FR-015, FR-016; US4): runs <paramref name="detect"/> with the
    /// detection's clock. After 10 s the calm line shows; at 60 s the run is cancelled and
    /// <paramref name="timeoutMessage"/> shows; "Annuler" (<see cref="CancelDetection"/>) cancels it with no
    /// message. The layout and the image never change; drawing goes on while it runs.
    /// </summary>
    public async Task RunDetectionAsync(Func<CancellationToken, Task<DetectionAnswer>> detect, string timeoutMessage)
    {
        if (ReadOnly || DetectionRunning)
        {
            return;
        }

        using var run = new CancellationTokenSource(DetectionLimit, time);
        (detectionRun, detectionCancelled) = (run, false);
        StartDetection();
        using var slow = time.CreateTimer(_ => MarkDetectionSlow(), null, DetectionSlowAfter, Timeout.InfiniteTimeSpan);
        try
        {
            var answer = await detect(run.Token).ConfigureAwait(false);
            if (detectionRun != run)
            {
                return; // dropped meanwhile
            }

            if (answer.Spaces is { } spaces)
            {
                ShowDetection(spaces, answer.CopyWidth);
            }
            else
            {
                FailDetection(answer.Message);
            }
        }
        catch (OperationCanceledException)
        {
            FailDetection(detectionCancelled ? null : timeoutMessage);
        }
        finally
        {
            if (detectionRun == run)
            {
                detectionRun = null;
            }
        }
    }

    /// <summary>"Annuler" (FR-016): the run stops (its request is aborted, which stops the detector); no message.</summary>
    public void CancelDetection()
    {
        detectionCancelled = true;
        detectionRun?.Cancel();
    }

    /// <summary>"Détecter" was pressed: earlier suggestions and messages go (the page asked first, FR-021).</summary>
    public void StartDetection()
    {
        ClearSuggestions();
        DetectionMessage = null;
        (DetectionRunning, DetectionSlow) = (true, false);
        Notify();
    }

    /// <summary>10 s without an answer (FR-015).</summary>
    public void MarkDetectionSlow()
    {
        if (DetectionRunning && !DetectionSlow)
        {
            DetectionSlow = true;
            Notify();
        }
    }

    /// <summary>The detection ended without suggestions: <paramref name="message"/> says why (null after "Annuler").</summary>
    public void FailDetection(string? message)
    {
        (DetectionRunning, DetectionSlow, DetectionMessage) = (false, false, message);
        Notify();
    }

    /// <summary>
    /// The detector's answer (FR-006, FR-013; research.md R3): rectangles in pixels of the browser's copy of
    /// <paramref name="copyWidth"/> pixels, scaled to the stored image, placed on the board with the image's
    /// placement, then filtered against the level's spaces (30 % rule; too small or off the board: dropped).
    /// The layout doesn't change. Returns the result line.
    /// </summary>
    public DetectionWording ShowDetection(IReadOnlyList<PixelRectDto> rects, int copyWidth)
    {
        (DetectionRunning, DetectionSlow, DetectionMessage) = (false, false, null);
        ClearSuggestions();
        if (Image is { } image && copyWidth > 0)
        {
            var toStored = image.PixelWidth / (double)copyWidth;
            var inPixels = rects
                .Select(r => new PixelRectDto(r.X * toStored, r.Y * toStored, r.Width * toStored, r.Length * toStored, r.Rotation))
                .ToList();
            var onBoard = inPixels.Select(r => ImagePlacement.ToBoard(image.Placement, image.PixelWidth, image.PixelHeight, r)).ToList();
            var filtered = SuggestionFilter.Apply(onBoard, spaces.Select(ShapeOf));
            foreach (var i in filtered.Shown)
            {
                suggestions.Add(new SpaceSuggestion(++nextSuggestionId, inPixels[i]));
            }

            AlreadyDrawn = filtered.AlreadyDrawn;
        }

        LastWording = Wording;
        Notify();
        return LastWording.Value;
    }

    /// <summary>
    /// "Accepter" (FR-009, FR-011, FR-012; research.md R6): every waiting suggestion that lies on the board
    /// becomes a Standard space with a code, in the zone that holds its centre or loose, as ONE undo step,
    /// then the autosave. Returns how many spaces were added.
    /// </summary>
    public int AcceptAllSuggestions()
    {
        if (ReadOnly || drag is not null || suggestionDrag is not null || suggestions.Count == 0)
        {
            return 0;
        }

        var accepted = suggestions.Select(s => (Suggestion: s, Shape: SuggestionShape(s)))
            .Where(p => p.Shape is { } shape && shape.IsInsideBoard())
            .ToList();
        var used = spaces.Select(s => s.Code ?? "").Concat(otherCodes);
        var added = SuggestionAcceptance.Accept(accepted.Select(p => p.Shape!.Value), zones, used);
        foreach (var (suggestion, _) in accepted)
        {
            suggestions.Remove(suggestion);
        }

        SelectedSuggestionId = null;
        if (added.Count == 0)
        {
            Notify();
            return 0;
        }

        spaces.AddRange(added);
        (SelectedKind, SelectedId) = (null, null);
        Touch();
        return added.Count;
    }

    /// <summary>"Ignorer" (FR-009): every waiting suggestion goes; nothing is added.</summary>
    public void IgnoreAllSuggestions() => DropSuggestions();

    /// <summary>Drops the waiting suggestions (a new detection, an image replaced or removed, FR-014).</summary>
    public void DropSuggestions()
    {
        if (suggestions.Count == 0 && LastWording is null)
        {
            return;
        }

        ClearSuggestions();
        Notify();
    }

    /// <summary>US3: a click on a suggestion selects it (and nothing else), with its handles and its own bar.</summary>
    public void SelectSuggestion(int id)
    {
        if (ReadOnly || !suggestions.Exists(s => s.Id == id))
        {
            return;
        }

        (SelectedKind, SelectedId, SelectedSuggestionId) = (null, null, id);
        Notify();
    }

    /// <summary>US3: starts moving a suggestion from the board point where the pointer went down; it gets selected.</summary>
    public void BeginSuggestionMove(int id, double x, double y)
    {
        if (ReadOnly || suggestions.Find(s => s.Id == id) is not { } suggestion || SuggestionShape(suggestion) is not { } shape)
        {
            return;
        }

        (SelectedKind, SelectedId, SelectedSuggestionId) = (null, null, id);
        suggestionDrag = new SuggestionDrag(DragMode.Move, id, x, y, shape);
        Notify();
    }

    /// <summary>
    /// US3 "Accepter" on one suggestion (FR-009, FR-011): it becomes a space like with "Accepter" for all,
    /// with its adjusted geometry, as one undo step. A suggestion not wholly on the board can't be accepted
    /// (it stays). Returns the new space, or null.
    /// </summary>
    public SpaceDto? AcceptSuggestion(int id)
    {
        if (ReadOnly || drag is not null || suggestionDrag is not null
            || suggestions.Find(s => s.Id == id) is not { } suggestion
            || SuggestionShape(suggestion) is not { } shape || !shape.IsInsideBoard())
        {
            return null;
        }

        var used = spaces.Select(s => s.Code ?? "").Concat(otherCodes);
        var space = SuggestionAcceptance.Accept([shape], zones, used)[0];
        RemoveSuggestion(suggestion);
        spaces.Add(space);
        (SelectedKind, SelectedId) = (null, null);
        Touch();
        return space;
    }

    /// <summary>US3 "Ignorer" on one suggestion: it goes; nothing is added.</summary>
    public void IgnoreSuggestion(int id)
    {
        if (suggestionDrag is null && suggestions.Find(s => s.Id == id) is { } suggestion)
        {
            RemoveSuggestion(suggestion);
            Notify();
        }
    }

    /// <summary>A suggestion leaves the layer; with the last one the layer and its header go too.</summary>
    private void RemoveSuggestion(SpaceSuggestion suggestion)
    {
        suggestions.Remove(suggestion);
        if (SelectedSuggestionId == suggestion.Id)
        {
            SelectedSuggestionId = null;
        }

        if (suggestions.Count == 0)
        {
            (AlreadyDrawn, LastWording) = (0, null);
        }
    }

    private void ClearSuggestions()
    {
        suggestions.Clear();
        (AlreadyDrawn, LastWording, SelectedSuggestionId, suggestionDrag) = (0, null, null, null);
    }

    private sealed record SuggestionDrag(DragMode Mode, int Id, double StartX, double StartY, Shape Before);

    /// <summary>
    /// US3: moves or resizes the dragged suggestion in a space's 10-unit steps; rotates it freely like the
    /// image, in 15° steps while Shift is held (Med, P-0087). It stays on the board. The result goes back into image pixels, so it still follows the image.
    /// </summary>
    private bool DragSuggestionTo(SuggestionDrag d, double x, double y, bool snap)
    {
        if (Image is not { } image || suggestions.FindIndex(s => s.Id == d.Id) is not (var i and >= 0))
        {
            return false;
        }

        var shape = d.Before;
        Shape next;
        if (d.Mode == DragMode.Move)
        {
            var (dx, dy) = shape.IsInsideBoard() ? Limit(Snap(x - d.StartX), Snap(y - d.StartY), [shape]) : (Snap(x - d.StartX), Snap(y - d.StartY));
            next = shape with { X = shape.X + dx, Y = shape.Y + dy };
        }
        else
        {
            next = d.Mode == DragMode.Resize ? Resized(shape, x, y) : Rotated(shape, x, y, free: !snap);
            if (!next.IsInsideBoard())
            {
                return false;
            }
        }

        var p = image.Placement;
        var (px, py) = ImagePlacement.ToPixel(p, image.PixelWidth, image.PixelHeight, next.X, next.Y);
        var pixels = new PixelRectDto(px, py, next.Width / p.Scale, next.Length / p.Scale, ImagePlacement.NormalizeAngle(next.Rotation - p.Rotation));
        if (pixels == suggestions[i].Pixels)
        {
            return false;
        }

        suggestions[i] = suggestions[i] with { Pixels = pixels, Adjusted = true };
        return true;
    }

    // ---- Internals ------------------------------------------------------------------------------------

    private enum DragMode
    {
        Move,
        Resize,
        Rotate,
    }

    private sealed record Drag(DragMode Mode, ElementKind Kind, Guid Id, double StartX, double StartY, LevelLayout Before);

    private void Load(LevelLayout layout)
    {
        zones = [.. layout.Zones];
        spaces = [.. layout.Spaces];
        aisles = [.. layout.Aisles];
        entrances = [.. layout.Entrances];
        if (SelectedId is { } id && !zones.Any(z => z.Id == id) && !spaces.Any(s => s.Id == id)
            && !aisles.Any(a => a.Id == id) && !entrances.Any(e => e.Id == id))
        {
            (SelectedKind, SelectedId) = (null, null);
        }
    }

    private void Notify() => Changed?.Invoke();

    private void SelectAndTouch(ElementKind kind, Guid id)
    {
        (SelectedKind, SelectedId, SelectedSuggestionId) = (kind, id, null);
        Touch();
    }

    /// <summary>Records an action (for Undo) and (re)starts the 1 s autosave delay.</summary>
    private void Touch()
    {
        Remember(committed);
        redo.Clear();
        committed = ToLayout();
        MarkChanged();
    }

    /// <summary>Adds a layout to the undo history, dropping the oldest beyond <see cref="HistoryLimit"/>.</summary>
    private void Remember(LevelLayout layout)
    {
        undo.AddLast(layout);
        if (undo.Count > HistoryLimit)
        {
            undo.RemoveFirst();
        }
    }

    /// <summary>Shows a layout from the history; it is saved like any change.</summary>
    private void Restore(LevelLayout layout)
    {
        Load(layout);
        committed = layout;
        MarkChanged();
    }

    private void MarkChanged()
    {
        version++;
        if (!saving)
        {
            SaveState = SaveState.Pending;
        }

        Notify();
        _ = ScheduleSaveAsync();
    }

    private async Task ScheduleSaveAsync()
    {
        debounce?.Cancel();
        var cts = new CancellationTokenSource();
        debounce = cts;
        try
        {
            // ConfigureAwait(false): Blazor WebAssembly has one thread anyway; tests then run the save inline.
            await delay(SaveDelay, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (debounce == cts && !saving)
        {
            await SaveNowAsync().ConfigureAwait(false);
        }
    }

    private void UpdateSpace(Guid spaceId, Func<SpaceDto, SpaceDto> change)
    {
        if (!ReadOnly && spaces.FindIndex(s => s.Id == spaceId) is var i and >= 0)
        {
            var updated = change(spaces[i]);
            if (updated != spaces[i])
            {
                spaces[i] = updated;
                Touch();
            }
        }
    }

    private ZoneDto? ZoneAt(double x, double y) =>
        zones.LastOrDefault(z => new Shape(z.X, z.Y, z.Width, z.Length, z.Rotation).Contains(x, y));

    /// <summary>The first free code <c>prefix</c> + 2 digits (A01, A02… P01…) in the whole parking.</summary>
    private string NextCode(string prefix)
    {
        var used = spaces.Select(s => s.Code ?? "").Concat(otherCodes).ToHashSet(StringComparer.Ordinal);
        for (var n = 1; ; n++)
        {
            var code = $"{prefix}{n:00}";
            if (!used.Contains(code))
            {
                return code;
            }
        }
    }

    private static (double X, double Y, double Width, double Length) DrawnRectangle(
        double x1, double y1, double x2, double y2, double defaultWidth, double defaultLength)
    {
        var (left, top) = (Snap(Math.Min(x1, x2)), Snap(Math.Min(y1, y2)));
        var (right, bottom) = (Snap(Math.Max(x1, x2)), Snap(Math.Max(y1, y2)));
        if (right - left < MinSize || bottom - top < MinSize)
        {
            return (Snap(x1), Snap(y1), defaultWidth, defaultLength);
        }

        return ((left + right) / 2, (top + bottom) / 2, right - left, bottom - top);
    }

    /// <summary>The centre moved just enough for the whole shape to be on the board.</summary>
    private static (double X, double Y) KeepOnBoard(Shape shape)
    {
        var (minX, minY, maxX, maxY) = shape.Bounds();
        var dx = minX < 0 ? -minX : maxX > Board.Width ? Board.Width - maxX : 0;
        var dy = minY < 0 ? -minY : maxY > Board.Height ? Board.Height - maxY : 0;
        return (shape.X + dx, shape.Y + dy);
    }

    private void BeginTransform(DragMode mode, double x, double y)
    {
        if (!ReadOnly && SelectedSuggestion is { } suggestion && SuggestionShape(suggestion) is { } shape)
        {
            suggestionDrag = new SuggestionDrag(mode, suggestion.Id, x, y, shape);
            Notify();
            return;
        }

        if (!ReadOnly && SelectedId is { } id && SelectedKind is { } kind and not ElementKind.Entrance)
        {
            drag = new Drag(mode, kind, id, x, y, ToLayout());
            Notify();
        }
    }

    private bool MoveTo(Drag d, double dx, double dy)
    {
        var before = d.Before;
        switch (d.Kind)
        {
            case ElementKind.Entrance:
                var entrance = before.Entrances.First(e => e.Id == d.Id);
                var (ex, ey) = (Math.Clamp(entrance.X + dx, 0, Board.Width), Math.Clamp(entrance.Y + dy, 0, Board.Height));
                return Replace(entrances, d.Id, e => e.Id, entrance with { X = ex, Y = ey });

            case ElementKind.Space:
                var space = before.Spaces.First(s => s.Id == d.Id);
                (dx, dy) = Limit(dx, dy, [ShapeOf(space)]);
                return Replace(spaces, d.Id, s => s.Id, space with { X = space.X + dx, Y = space.Y + dy });

            case ElementKind.Aisle:
                var aisle = before.Aisles.First(a => a.Id == d.Id);
                (dx, dy) = Limit(dx, dy, [ShapeOf(aisle)]);
                return Replace(aisles, d.Id, a => a.Id, aisle with { X = aisle.X + dx, Y = aisle.Y + dy });

            default:
                var zone = before.Zones.First(z => z.Id == d.Id);
                var members = before.Spaces.Where(s => s.ZoneId == zone.Id).ToList();
                (dx, dy) = Limit(dx, dy, [ShapeOf(zone), .. members.Select(ShapeOf)]);
                var changed = Replace(zones, d.Id, z => z.Id, zone with { X = zone.X + dx, Y = zone.Y + dy });
                foreach (var member in members)
                {
                    changed |= Replace(spaces, member.Id, s => s.Id, member with { X = member.X + dx, Y = member.Y + dy });
                }

                return changed;
        }
    }

    /// <summary>The largest part of a move (on the grid) that keeps every shape on the board.</summary>
    private static (double Dx, double Dy) Limit(double dx, double dy, IReadOnlyList<Shape> shapes)
    {
        var minX = shapes.Min(s => s.Bounds().MinX);
        var minY = shapes.Min(s => s.Bounds().MinY);
        var maxX = shapes.Max(s => s.Bounds().MaxX);
        var maxY = shapes.Max(s => s.Bounds().MaxY);
        dx = Math.Clamp(dx, Math.Ceiling(-minX / Board.Snap) * Board.Snap, Math.Floor((Board.Width - maxX) / Board.Snap) * Board.Snap);
        dy = Math.Clamp(dy, Math.Ceiling(-minY / Board.Snap) * Board.Snap, Math.Floor((Board.Height - maxY) / Board.Snap) * Board.Snap);
        return (dx, dy);
    }

    private bool ResizeTo(Drag d, double x, double y)
    {
        var original = ShapeOfElement(d.Before, d.Kind, d.Id);
        if (original is not { } shape)
        {
            return false;
        }

        var resized = Resized(shape, x, y);
        return resized.IsInsideBoard() && Apply(d.Kind, d.Id, resized);
    }

    /// <summary>The shape resized by its corner handle: its own top-left corner stays, the pointer gives the bottom-right one.</summary>
    private static Shape Resized(Shape shape, double x, double y)
    {
        var (lx, ly) = shape.ToLocal(x, y);
        var width = Math.Max(MinSize, Snap(lx + (shape.Width / 2)));
        var length = Math.Max(MinSize, Snap(ly + (shape.Length / 2)));
        var (cx, cy) = shape.ToBoard((width - shape.Width) / 2, (length - shape.Length) / 2);
        return shape with { X = cx, Y = cy, Width = width, Length = length };
    }

    /// <summary>
    /// The shape turned by its rotate handle (above its own top edge: straight up is 0°): in 15° steps, or
    /// free to 0.1° when <paramref name="free"/> (a suggestion, like the image; Med, P-0087).
    /// </summary>
    private static Shape Rotated(Shape shape, double x, double y, bool free = false)
    {
        var angle = (Math.Atan2(y - shape.Y, x - shape.X) * 180 / Math.PI) + 90;
        angle = free ? Math.Round(angle, 1) : Math.Round(angle / RotationStep) * RotationStep;
        return shape with { Rotation = ImagePlacement.NormalizeAngle(angle) };
    }

    private bool RotateTo(Drag d, double x, double y)
    {
        var original = ShapeOfElement(d.Before, d.Kind, d.Id);
        if (original is not { } shape)
        {
            return false;
        }

        var rotated = Rotated(shape, x, y);
        var turn = rotated.Rotation - shape.Rotation;
        if (!rotated.IsInsideBoard())
        {
            return false;
        }

        if (d.Kind != ElementKind.Zone)
        {
            return Apply(d.Kind, d.Id, rotated);
        }

        // A zone turns with its spaces, around the zone's centre.
        var pivot = new Shape(shape.X, shape.Y, 0, 0, turn);
        var members = d.Before.Spaces.Where(s => s.ZoneId == d.Id)
            .Select(s =>
            {
                var (px, py) = pivot.ToBoard(s.X - shape.X, s.Y - shape.Y);
                return s with { X = px, Y = py, Rotation = ((s.Rotation + turn) % 360 + 360) % 360 };
            })
            .ToList();
        if (members.Any(s => !ShapeOf(s).IsInsideBoard()))
        {
            return false;
        }

        var changed = Apply(d.Kind, d.Id, rotated);
        foreach (var member in members)
        {
            changed |= Replace(spaces, member.Id, s => s.Id, member);
        }

        return changed;
    }

    private bool Apply(ElementKind kind, Guid id, Shape shape) => kind switch
    {
        ElementKind.Zone => Replace(zones, id, z => z.Id, zones.First(z => z.Id == id) with
        {
            X = shape.X, Y = shape.Y, Width = shape.Width, Length = shape.Length, Rotation = shape.Rotation,
        }),
        ElementKind.Space => Replace(spaces, id, s => s.Id, spaces.First(s => s.Id == id) with
        {
            X = shape.X, Y = shape.Y, Width = shape.Width, Length = shape.Length, Rotation = shape.Rotation,
        }),
        ElementKind.Aisle => Replace(aisles, id, a => a.Id, aisles.First(a => a.Id == id) with
        {
            X = shape.X, Y = shape.Y, Width = shape.Width, Length = shape.Length, Rotation = shape.Rotation,
        }),
        _ => false,
    };

    private static bool Replace<T>(List<T> list, Guid id, Func<T, Guid> idOf, T value)
        where T : class
    {
        var i = list.FindIndex(item => idOf(item) == id);
        if (i < 0 || Equals(list[i], value))
        {
            return false;
        }

        list[i] = value;
        return true;
    }

    private static Shape? ShapeOfElement(LevelLayout layout, ElementKind kind, Guid id) => kind switch
    {
        ElementKind.Zone => layout.Zones.FirstOrDefault(z => z.Id == id) is { } z ? ShapeOf(z) : null,
        ElementKind.Space => layout.Spaces.FirstOrDefault(s => s.Id == id) is { } s ? ShapeOf(s) : null,
        ElementKind.Aisle => layout.Aisles.FirstOrDefault(a => a.Id == id) is { } a ? ShapeOf(a) : null,
        _ => null,
    };

    public static Shape ShapeOf(ZoneDto z) => new(z.X, z.Y, z.Width, z.Length, z.Rotation);

    public static Shape ShapeOf(SpaceDto s) => new(s.X, s.Y, s.Width, s.Length, s.Rotation);

    public static Shape ShapeOf(AisleDto a) => new(a.X, a.Y, a.Width, a.Length, a.Rotation);

    private static bool LayoutsEqual(LevelLayout a, LevelLayout b) =>
        a.Zones.SequenceEqual(b.Zones) && a.Spaces.SequenceEqual(b.Spaces)
        && a.Aisles.SequenceEqual(b.Aisles) && a.Entrances.SequenceEqual(b.Entrances);
}
