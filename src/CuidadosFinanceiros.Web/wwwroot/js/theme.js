(() => {
    const key = "cuidados.tema";
    const systemTheme = matchMedia("(prefers-color-scheme: dark)");
    const root = document.documentElement;
    let preference = "system";

    try {
        const saved = localStorage.getItem(key);
        if (saved === "light" || saved === "dark") preference = saved;
    } catch { /* The system preference still works when storage is unavailable. */ }

    function applyTheme() {
        const theme = preference === "system" ? (systemTheme.matches ? "dark" : "light") : preference;
        root.dataset.bsTheme = theme;
        document.querySelectorAll("[data-theme-toggle]").forEach(button => {
            const label = theme === "dark" ? "Ativar tema claro" : "Ativar tema escuro";
            button.hidden = false;
            button.setAttribute("aria-label", label);
            button.title = label;
        });
        document.querySelectorAll("[data-theme-option]").forEach(button => {
            button.setAttribute("aria-pressed", String(button.dataset.themeOption === preference));
        });
        document.dispatchEvent(new Event("cuidados-themechange"));
    }

    function setPreference(value) {
        preference = value;
        try {
            if (value === "system") localStorage.removeItem(key);
            else localStorage.setItem(key, value);
        } catch { /* Keep the selection for the current page. */ }
        applyTheme();
    }

    applyTheme();
    systemTheme.addEventListener("change", applyTheme);
    window.addEventListener("storage", event => {
        if (event.key !== key) return;
        preference = event.newValue === "light" || event.newValue === "dark" ? event.newValue : "system";
        applyTheme();
    });
    document.addEventListener("DOMContentLoaded", () => {
        document.querySelectorAll("[data-theme-toggle]").forEach(button => {
            button.addEventListener("click", () => setPreference(root.dataset.bsTheme === "dark" ? "light" : "dark"));
        });
        document.querySelectorAll("[data-theme-option]").forEach(button => {
            button.addEventListener("click", () => setPreference(button.dataset.themeOption));
        });
        applyTheme();
    });
})();
