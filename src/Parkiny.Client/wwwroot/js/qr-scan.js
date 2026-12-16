// Camera QR reader of the Owner's « Scanner » (004 US4, FR-018, D2): qr-scanner 1.4.2 (MIT) served from
// wwwroot/lib/qr-scanner, loaded only on this page; it finds its worker next to itself. Decoding runs in
// the browser, nothing is sent anywhere. Any failure (no camera, permission refused, unsupported browser)
// is reported to Blazor; the typed code always works.

const LIBRARY = "lib/qr-scanner/qr-scanner.umd.min.js";
let loading = null;

function load() {
    if (globalThis.QrScanner) {
        return Promise.resolve(globalThis.QrScanner);
    }

    loading ??= new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = LIBRARY;
        script.onload = () => (globalThis.QrScanner ? resolve(globalThis.QrScanner) : reject(new Error("qr-scanner missing")));
        script.onerror = () => {
            loading = null;
            reject(new Error("qr-scanner failed to load"));
        };
        document.head.appendChild(script);
    });
    return loading;
}

function reason(error) {
    const text = String(error?.name ?? "") + " " + String(error?.message ?? error ?? "");
    return /NotAllowed|denied|Permission/i.test(text) ? "refused" : "unavailable";
}

/**
 * Starts the camera in `video`; each decoded text goes to `dotNet.OnScannedJs(text)`, after which
 * scanning pauses until `resume()`. Returns { pause, resume, stop } or null after calling
 * `dotNet.OnCameraFailedJs("refused" | "unavailable")`.
 */
export async function start(video, dotNet) {
    let scanner = null;
    try {
        const QrScanner = await load();
        if (!(await QrScanner.hasCamera())) {
            dotNet.invokeMethodAsync("OnCameraFailedJs", "unavailable");
            return null;
        }

        scanner = new QrScanner(
            video,
            (result) => {
                scanner.pause();
                dotNet.invokeMethodAsync("OnScannedJs", result?.data ?? String(result ?? ""));
            },
            { returnDetailedScanResult: true, highlightScanRegion: true, maxScansPerSecond: 5, preferredCamera: "environment" });
        await scanner.start();

        return {
            pause() {
                scanner.pause();
            },
            resume() {
                return scanner.start();
            },
            stop() {
                scanner.stop();
                scanner.destroy();
            },
        };
    } catch (error) {
        try {
            scanner?.destroy();
        } catch {
            // already gone
        }
        dotNet.invokeMethodAsync("OnCameraFailedJs", reason(error));
        return null;
    }
}
