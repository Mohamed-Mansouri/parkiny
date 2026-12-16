// 007 US2 (FR-011, FR-012, research.md R9): voice input for the search assistant through the browser's own
// Web Speech API. The browser's speech service (Google in Chrome, Microsoft in Edge) transcribes; Parkiny's
// server never receives audio, only the text the Driver chooses to analyse.

const Recognition = globalThis.SpeechRecognition || globalThis.webkitSpeechRecognition;

let current = null;

/** True when this browser has the Web Speech API (not Firefox, for instance). */
export function isSupported() {
    return typeof Recognition === "function";
}

/**
 * Starts listening in `lang` ("fr-FR" or "en-US"). Calls dotNet.OnTranscript(text, final) while speaking,
 * dotNet.OnEnded() when it stops, dotNet.OnError(code) on an error ("not-allowed" when the microphone is refused).
 */
export function start(lang, dotNet) {
    stop();
    if (!isSupported()) {
        dotNet.invokeMethodAsync("OnError", "not-supported");
        return false;
    }

    const recognition = new Recognition();
    recognition.lang = lang;
    recognition.interimResults = true;
    recognition.continuous = false;
    recognition.maxAlternatives = 1;

    recognition.onresult = (event) => {
        let text = "";
        let final = true;
        for (let i = 0; i < event.results.length; i++) {
            text += event.results[i][0].transcript;
            final = final && event.results[i].isFinal;
        }
        dotNet.invokeMethodAsync("OnTranscript", text, final);
    };
    recognition.onerror = (event) => dotNet.invokeMethodAsync("OnError", event.error || "unknown");
    recognition.onend = () => {
        if (current === recognition) {
            current = null;
        }
        dotNet.invokeMethodAsync("OnEnded");
    };

    current = recognition;
    try {
        recognition.start();
        return true;
    } catch {
        current = null;
        dotNet.invokeMethodAsync("OnError", "start-failed");
        return false;
    }
}

/** Stops listening (the last result still arrives, then OnEnded). */
export function stop() {
    if (current) {
        const recognition = current;
        current = null;
        try {
            recognition.stop();
        } catch {
            // already stopped
        }
    }
}
