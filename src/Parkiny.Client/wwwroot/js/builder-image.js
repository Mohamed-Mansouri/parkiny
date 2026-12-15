// Level image helpers of the builder (003 US1, research.md R9). Every /api call needs the X-CSRF
// header, so an <image href="/api/..."> can't load the picture: C# fetches the bytes with the app's
// HttpClient and this module turns them into a blob URL the SVG can show.

/** A blob URL for the image bytes (a Uint8Array from .NET) of the given content type. */
export function objectUrl(bytes, contentType) {
    return URL.createObjectURL(new Blob([bytes], { type: contentType }));
}

/** Frees a blob URL made by objectUrl. */
export function revoke(url) {
    if (url) {
        URL.revokeObjectURL(url);
    }
}

/**
 * The detection copy (003 research.md R10): the shown image (a blob URL) drawn with its EXIF orientation
 * applied, at most longSide pixels on its long side, as a JPEG of at most maxBytes (the quality goes down
 * if needed). Returns { bytes, width, height }.
 */
export async function makeDetectionCopy(url, longSide, maxBytes) {
    const blob = await (await fetch(url)).blob();
    const bitmap = await createImageBitmap(blob, { imageOrientation: "from-image" });
    const scale = Math.min(1, longSide / Math.max(bitmap.width, bitmap.height));
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    context.fillStyle = "#ffffff"; // a PNG's transparent parts would turn black in a JPEG
    context.fillRect(0, 0, width, height);
    context.drawImage(bitmap, 0, 0, width, height);
    if (bitmap.close) {
        bitmap.close();
    }

    let quality = 0.9;
    let jpeg = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", quality));
    while (jpeg && jpeg.size > maxBytes && quality > 0.4) {
        quality -= 0.15;
        jpeg = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", quality));
    }

    return { bytes: new Uint8Array(await jpeg.arrayBuffer()), width, height };
}

const leaveGuard = event => {
    event.preventDefault();
    event.returnValue = ""; // the browser shows its own "leave this page?" text (FR-022)
};

/** Turns the browser's "leave this page?" prompt on while suggestions wait (FR-022), off otherwise. */
export function setLeaveGuard(on) {
    window.removeEventListener("beforeunload", leaveGuard);
    if (on) {
        window.addEventListener("beforeunload", leaveGuard);
    }
}

/** Opens the file picker of an <input type="file"> (the visible button is a real button, for the keyboard). */
export function openPicker(input) {
    if (input) {
        input.value = ""; // choosing the same file again still raises a change
        input.click();
    }
}
