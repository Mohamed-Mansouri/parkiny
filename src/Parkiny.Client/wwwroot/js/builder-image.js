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

/** Opens the file picker of an <input type="file"> (the visible button is a real button, for the keyboard). */
export function openPicker(input) {
    if (input) {
        input.value = ""; // choosing the same file again still raises a change
        input.click();
    }
}
