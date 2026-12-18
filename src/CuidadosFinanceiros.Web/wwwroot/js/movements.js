(() => {
    const form = document.querySelector("[data-entry-form]");
    if (!form) return;

    const kind = form.querySelector("[data-entry-kind]");
    const status = form.querySelector("[data-entry-status]");
    const fee = form.querySelector("[data-entry-fee] input");
    const category = form.querySelector("[data-entry-category] select");

    function toggle(field, visible, required = false) {
        const section = form.querySelector(field);
        if (!section) return;
        section.hidden = !visible;
        const control = section.querySelector("input, select");
        control.disabled = !visible;
        control.required = visible && required;
    }

    function update() {
        const adjustment = kind.value === "2";
        const transfer = kind.value === "5";
        const hasFee = transfer && fee.value.trim().length > 0 && !/^0(?:,0{1,2})?$/.test(fee.value.trim());
        if (status) {
            if (adjustment) status.value = "2";
            status.options[0].disabled = adjustment;
        }
        const realized = (status?.value ?? form.dataset.existingStatus) === "2";
        toggle("[data-entry-destination]", transfer, transfer);
        toggle("[data-entry-fee]", transfer);
        toggle("[data-entry-category]", !adjustment && (!transfer || hasFee), true);
        toggle("[data-entry-effective]", realized, realized);

        const categoryKind = kind.value === "3" ? "1" : "2";
        for (const option of category.options) {
            if (!option.value) continue;
            option.disabled = option.dataset.categoryKind !== categoryKind;
            option.hidden = option.disabled;
        }
        if (category.selectedOptions[0]?.disabled) category.value = "";
    }

    kind.addEventListener("change", update);
    status?.addEventListener("change", update);
    fee.addEventListener("input", update);
    update();
})();
