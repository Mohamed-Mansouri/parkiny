// Pointer helpers of the builder canvas (002 research.md B4). Blazor can't do these two things:
// 1. pointer capture, so a drag keeps going when the pointer leaves the shape or the canvas (and touch
//    drags on tablets aren't cut off by the browser);
// 2. screen -> canvas coordinates through the SVG's own matrix, whatever the zoom and the scroll.
// Everything else (tools, selection, snapping, maths) is C#.

/** Keeps sending the pointer's events to `element` until it is released. */
export function capture(element, pointerId) {
    try {
        element?.setPointerCapture(pointerId);
    } catch {
        // The pointer is already gone (e.g. released before the call arrived): nothing to capture.
    }
}

/** Stops sending the pointer's events to `element`. */
export function release(element, pointerId) {
    try {
        if (element?.hasPointerCapture(pointerId)) {
            element.releasePointerCapture(pointerId);
        }
    } catch {
        // Already released.
    }
}

/** A screen point (clientX, clientY) in the SVG's own units (its viewBox), as [x, y]. */
export function toCanvas(svg, clientX, clientY) {
    const matrix = svg?.getScreenCTM();
    if (!matrix) {
        return [0, 0];
    }
    const point = new DOMPoint(clientX, clientY).matrixTransform(matrix.inverse());
    return [point.x, point.y];
}

/** Puts the keyboard focus on the canvas, so its shortcuts work after a click. */
export function focus(element) {
    element?.focus({ preventScroll: true });
}
