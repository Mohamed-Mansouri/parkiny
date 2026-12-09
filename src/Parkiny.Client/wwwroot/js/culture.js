// UI language choice ("fr" or "en"), read at startup by Program.cs (Localization/UiCulture.cs).
window.parkinyCulture = {
    get: () => {
        try { return window.localStorage.getItem("parkiny.culture"); } catch { return null; }
    },
    set: (value) => {
        try { window.localStorage.setItem("parkiny.culture", value); } catch { /* storage blocked */ }
    },
};

// The page language follows the choice (screen readers, hyphenation); French by default.
document.documentElement.lang = window.parkinyCulture.get() === "en" ? "en" : "fr";
