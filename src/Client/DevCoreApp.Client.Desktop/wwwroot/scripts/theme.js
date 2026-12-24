"use strict";

(function () {
    const STORAGE_KEY = "theme-preference";
    // Set only for a product theme: the Bootstrap mode it builds on.
    const MODE_KEY = "theme-bootstrap-mode";

    function getSystemTheme() {
        return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
    }

    function applyTheme(preference) {
        var resolved;
        if (!preference || preference === "System") {
            resolved = getSystemTheme();
        } else {
            resolved = preference.toLowerCase();
        }
        var mode = localStorage.getItem(MODE_KEY);
        if (mode) {
            document.documentElement.setAttribute("data-app-theme", resolved);
            resolved = mode;
        } else {
            document.documentElement.removeAttribute("data-app-theme");
        }
        document.documentElement.setAttribute("data-bs-theme", resolved);
    }

    function setTheme(preference, bootstrapMode) {
        localStorage.setItem(STORAGE_KEY, preference);
        if (bootstrapMode) localStorage.setItem(MODE_KEY, bootstrapMode);
        else localStorage.removeItem(MODE_KEY);
        applyTheme(preference);
    }

    // Listen for OS theme changes — re-apply if current preference is "System"
    window.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", function () {
        var stored = localStorage.getItem(STORAGE_KEY);
        if (!stored || stored === "System") {
            applyTheme("System");
        }
    });

    // Expose to Blazor JS interop
    window.themeInterop = {
        setTheme: setTheme,
        getSystemTheme: getSystemTheme,
        applyTheme: applyTheme,
        getStoredPreference: function () {
            return localStorage.getItem(STORAGE_KEY);
        }
    };
})();
