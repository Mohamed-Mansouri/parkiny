// Pointer helpers of the builder canvas (002 research.md B4). Blazor can't do these things:
// 1. pointer capture, so a drag keeps going when the pointer leaves the shape or the canvas (and touch
//    drags on tablets aren't cut off by the browser);
// 2. screen -> canvas coordinates through the SVG's own matrix, whatever the zoom and the scroll;
// 3. panning (B5): scrolling the canvas panel by dragging, at pointer-move speed, and knowing whether
//    Space is held (Space + drag pans with any tool) without the page scrolling on Space;
// 4. a non-passive wheel listener: every wheel event over the canvas is handled by C# (zoom around the
//    pointer, or Shift + wheel sideways pan), so the browser must neither scroll nor zoom the page.
//    Blazor's own wheel listener can't do this (wheel listeners at the document level are passive).
// Everything else (tools, selection, snapping, maths, when to pan or zoom) is C#.

const spaceHeld = new WeakMap();

/** Tracks the Space key on the focused canvas panel and takes over its wheel events. Call once. */
export function attach(scroller) {
    if (!scroller || spaceHeld.has(scroller)) {
        return;
    }
    spaceHeld.set(scroller, false);
    scroller.addEventListener("wheel", e => e.preventDefault(), { passive: false });
    // A middle-button drag pans (B5): no browser auto-scroll circle.
    scroller.addEventListener("mousedown", e => {
        if (e.button === 1) {
            e.preventDefault();
        }
    });
    scroller.addEventListener("keydown", e => {
        if (e.code === "Space") {
            e.preventDefault();
            spaceHeld.set(scroller, true);
            scroller.classList.add("pan-ready");
        }
    });
    const up = () => {
        spaceHeld.set(scroller, false);
        scroller.classList.remove("pan-ready");
    };
    scroller.addEventListener("keyup", e => {
        if (e.code === "Space") {
            up();
        }
    });
    scroller.addEventListener("blur", up);
}

/** True while Space is held on the canvas panel. */
export function isSpaceHeld(scroller) {
    return spaceHeld.get(scroller) === true;
}

/** The inner size of the canvas panel, [width, height] in CSS px (for "Fit"). */
export function size(scroller) {
    return scroller ? [scroller.clientWidth, scroller.clientHeight] : [0, 0];
}

/**
 * The panel's scroll and inner size, and where its inner box starts on the screen:
 * [scrollLeft, scrollTop, clientWidth, clientHeight, left, top] in CSS px.
 */
export function view(scroller) {
    if (!scroller) {
        return [0, 0, 0, 0, 0, 0];
    }
    const rect = scroller.getBoundingClientRect();
    return [scroller.scrollLeft, scroller.scrollTop, scroller.clientWidth, scroller.clientHeight,
        rect.left + scroller.clientLeft, rect.top + scroller.clientTop];
}

/** Scrolls the panel by (dx, dy) CSS px (wheel / two-finger pan). */
export function scrollBy(scroller, dx, dy) {
    if (scroller) {
        scroller.scrollLeft += dx;
        scroller.scrollTop += dy;
    }
}

/** Scrolls the panel to (left, top); the browser keeps it within range (zoom around the pointer). */
export function scrollTo(scroller, left, top) {
    if (scroller) {
        scroller.scrollLeft = left;
        scroller.scrollTop = top;
    }
}

/** Scrolls the canvas panel with the pointer until it is released (drag to pan). */
export function pan(scroller, svg, pointerId, clientX, clientY) {
    if (!scroller || !svg) {
        return;
    }
    capture(svg, pointerId);
    scroller.classList.add("panning");
    let x = clientX;
    let y = clientY;
    const move = e => {
        if (e.pointerId !== pointerId) {
            return;
        }
        scroller.scrollLeft -= e.clientX - x;
        scroller.scrollTop -= e.clientY - y;
        x = e.clientX;
        y = e.clientY;
    };
    const end = e => {
        if (e.pointerId !== pointerId) {
            return;
        }
        svg.removeEventListener("pointermove", move);
        svg.removeEventListener("pointerup", end);
        svg.removeEventListener("pointercancel", end);
        scroller.classList.remove("panning");
        release(svg, pointerId);
    };
    svg.addEventListener("pointermove", move);
    svg.addEventListener("pointerup", end);
    svg.addEventListener("pointercancel", end);
}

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
