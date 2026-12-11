// Pointer helpers of the builder canvas (002 research.md B4). Blazor can't do these things:
// 1. pointer capture, so a drag keeps going when the pointer leaves the shape or the canvas (and touch
//    drags on tablets aren't cut off by the browser);
// 2. screen -> canvas coordinates through the SVG's own matrix, whatever the zoom and the scroll;
// 3. panning (B5): scrolling the canvas panel by dragging, at pointer-move speed, and knowing whether
//    Space is held (Space + drag pans with any tool) without the page scrolling on Space;
// 4. a non-passive wheel listener: every wheel event over the canvas is handled by C# (zoom around the
//    pointer, or Shift + wheel sideways pan), so the browser must neither scroll nor zoom the page.
//    Blazor's own wheel listener can't do this (wheel listeners at the document level are passive).
// 5. touch pinch (phones and tablets, US7): two fingers on the canvas report how much they spread or
//    close, and around which point, to C# (`Pinch`), which zooms like the wheel. One finger pans (3.).
// Everything else (tools, selection, snapping, maths, when to pan or zoom) is C#.

const spaceHeld = new WeakMap();
const touches = new WeakMap(); // scroller -> Map(pointerId -> {x, y}) of the fingers on it

/** True while two fingers are on the panel (a pinch): one-finger panning waits. */
function pinching(scroller) {
    return (touches.get(scroller)?.size ?? 0) >= 2;
}

/**
 * Tracks the Space key on the focused canvas panel, takes over its wheel events and reports touch
 * pinches to `canvas` (a .NET object with a `Pinch(ratio, clientX, clientY)` method). Call once.
 */
export function attach(scroller, canvas) {
    if (!scroller || spaceHeld.has(scroller)) {
        return;
    }
    spaceHeld.set(scroller, false);

    const points = new Map();
    touches.set(scroller, points);
    let spread = 0;
    const measure = () => {
        const [a, b] = [...points.values()];
        return { d: Math.hypot(a.x - b.x, a.y - b.y), x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 };
    };
    // Capture phase: the SVG may hold the pointer capture of a panning finger.
    scroller.addEventListener("pointerdown", e => {
        if (e.pointerType !== "touch") {
            return;
        }
        points.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (points.size === 2) {
            spread = measure().d;
        }
    }, true);
    scroller.addEventListener("pointermove", e => {
        if (!points.has(e.pointerId)) {
            return;
        }
        points.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (points.size === 2 && spread > 0 && canvas) {
            const now = measure();
            if (now.d > 0 && Math.abs(now.d - spread) >= 2) {
                canvas.invokeMethodAsync("Pinch", now.d / spread, now.x, now.y);
                spread = now.d;
            }
        }
    }, true);
    const lift = e => {
        if (points.delete(e.pointerId) && points.size < 2) {
            spread = 0;
        }
    };
    scroller.addEventListener("pointerup", lift, true);
    scroller.addEventListener("pointercancel", lift, true);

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
        if (!pinching(scroller)) {
            scroller.scrollLeft -= e.clientX - x;
            scroller.scrollTop -= e.clientY - y;
        }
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
