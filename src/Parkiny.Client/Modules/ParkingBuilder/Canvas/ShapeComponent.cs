using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Parkiny.Client.Modules.ParkingBuilder.Canvas;

/// <summary>A pointer going down on a layout element, for <see cref="LevelCanvas"/>.</summary>
public readonly record struct ElementPointer(ElementKind Kind, Guid Id, PointerEventArgs Args);

/// <summary>003 US3: a pointer pressed on the waiting suggestion <paramref name="Id"/>.</summary>
public readonly record struct SuggestionPointer(int Id, PointerEventArgs Args);

/// <summary>
/// Base of the SVG shapes (research.md B4): one component per element, re-rendered only when its element
/// (an immutable record: a change is a new instance), its selection or the zoom changes.
/// </summary>
public abstract class ShapeComponent<T> : ComponentBase
    where T : class
{
    private T? renderedElement;
    private bool renderedSelected;
    private int renderedZoom;
    private bool rendered;

    [Parameter, EditorRequired] public T Element { get; set; } = default!;

    [Parameter] public bool Selected { get; set; }

    /// <summary>Zoom in percent, for sizes that stay the same on screen.</summary>
    [Parameter] public int Zoom { get; set; } = 100;

    [Parameter] public EventCallback<ElementPointer> OnPointerDown { get; set; }

    protected override bool ShouldRender()
    {
        if (rendered && ReferenceEquals(renderedElement, Element) && renderedSelected == Selected && renderedZoom == Zoom)
        {
            return false;
        }

        (renderedElement, renderedSelected, renderedZoom, rendered) = (Element, Selected, Zoom, true);
        return true;
    }

    /// <summary>A number for an SVG attribute, always with a dot.</summary>
    protected static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The <c>transform</c> of a shape centred on (x, y) and turned clockwise.</summary>
    protected static string Place(double x, double y, double rotation) => $"translate({N(x)} {N(y)}) rotate({N(rotation)})";

    /// <summary>
    /// An angle for text along a direction so it never reads upside down: the direction's angle, turned
    /// half a turn when it would point left.
    /// </summary>
    protected static double Readable(double angle)
    {
        angle = ((angle % 360) + 360) % 360;
        return angle is > 90 and <= 270 ? angle - 180 : angle;
    }
}
