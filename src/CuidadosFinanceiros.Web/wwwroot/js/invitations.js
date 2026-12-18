"use strict";

const shareInvitation = document.querySelector("[data-invitation-share]");
if (shareInvitation && navigator.clipboard) {
    const button = shareInvitation.querySelector("[data-invitation-copy]");
    const link = shareInvitation.querySelector("[data-invitation-link]");
    const status = shareInvitation.querySelector("[data-invitation-status]");
    button.hidden = false;
    button.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(link.value);
            status.textContent = "Link copiado.";
        } catch {
            link.select();
            status.textContent = "Copie o link selecionado.";
        }
    });
}

(() => {
    const review = document.querySelector("[data-invitation-review]");
    if (!review) return;

    const field = review.querySelector("[data-invitation-code]");
    const key = "cuidados-convite";
    const fragment = window.location.hash.slice(1);
    const validCode = code => /^[a-f0-9]{64}$/i.test(code);
    let code = validCode(fragment) ? fragment : "";

    // A link fragment never reaches the server. Carry it only through this tab's sign-in.
    try {
        if (field) {
            code ||= sessionStorage.getItem(key) ?? "";
            sessionStorage.removeItem(key);
        } else if (code) {
            sessionStorage.setItem(key, code);
        }
    } catch {
        // Private browsing restrictions can disable storage. The form also accepts pasted codes.
    }

    if (fragment) window.history.replaceState(null, "", window.location.pathname + window.location.search);
    if (field && validCode(code)) {
        field.value = code;
        field.type = "hidden";
        field.closest("[data-invitation-code-field]").hidden = true;
    }
})();
