(() => {
    const buttons = document.querySelectorAll("[data-dialog-open]");
    buttons.forEach(button => {
        button.addEventListener("click", () => {
            const dialog = document.getElementById(button.dataset.dialogOpen);
            if (dialog instanceof HTMLDialogElement && !dialog.open) dialog.showModal();
        });
    });

    document.querySelectorAll("dialog").forEach(dialog => {
        dialog.querySelectorAll("[data-dialog-close]").forEach(button => {
            button.addEventListener("click", () => dialog.close());
        });
        dialog.addEventListener("click", event => {
            if (event.target !== dialog) return;
            const rect = dialog.getBoundingClientRect();
            if (event.clientX < rect.left || event.clientX > rect.right ||
                event.clientY < rect.top || event.clientY > rect.bottom) dialog.close();
        });
    });

    const drawer = document.querySelector(".nav-drawer");
    matchMedia("(min-width: 1100px)").addEventListener("change", event => {
        if (event.matches && drawer?.open) drawer.close();
    });

    document.querySelectorAll(".filter-menu").forEach(menu => {
        document.addEventListener("pointerdown", event => {
            if (menu.open && !menu.contains(event.target)) menu.open = false;
        });
        menu.addEventListener("keydown", event => {
            if (event.key !== "Escape" || !menu.open) return;
            menu.open = false;
            menu.querySelector("summary").focus();
        });
    });

    const filterForm = document.querySelector("[data-filter-form]");
    filterForm?.addEventListener("submit", () => {
        filterForm.setAttribute("aria-busy", "true");
        filterForm.querySelector("button[type='submit']").textContent = "Aplicando…";
    });
    window.addEventListener("pageshow", () => {
        if (!filterForm) return;
        filterForm.removeAttribute("aria-busy");
        filterForm.querySelector("button[type='submit']").textContent = "Aplicar filtros";
    });

    const plot = document.querySelector("[data-demo-chart]");
    if (plot && window.Chart) {
        const canvas = plot.querySelector("canvas");
        const formatter = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
        const rounded = new Intl.NumberFormat("pt-BR", {
            style: "currency", currency: "BRL", maximumFractionDigits: 0
        });

        function renderChart() {
            const styles = getComputedStyle(document.documentElement);
            const color = name => styles.getPropertyValue(name).trim();
            const tickColor = color("--muted");
            const stroke = color("--chart-stroke");
            window.Chart.getChart(canvas)?.destroy();

            plot.hidden = false;
            new window.Chart(canvas, {
                type: "line",
                data: {
                    labels: JSON.parse(canvas.dataset.labels),
                    datasets: [{
                        data: JSON.parse(canvas.dataset.values),
                        borderColor: stroke,
                        backgroundColor: color("--chart-tint"),
                        borderWidth: 2.5,
                        pointBackgroundColor: color("--surface"),
                        pointBorderColor: stroke,
                        pointBorderWidth: 2,
                        pointRadius: 3,
                        pointHoverRadius: 5,
                        tension: .37,
                        fill: true
                    }]
                },
                options: {
                    animation: false,
                    responsive: true,
                    maintainAspectRatio: false,
                    interaction: { intersect: false, mode: "index" },
                    layout: { padding: { top: 5, right: 8 } },
                    plugins: {
                        legend: { display: false },
                        tooltip: { callbacks: { label: item => formatter.format(item.parsed.y) } }
                    },
                    scales: {
                        x: {
                            grid: { display: false },
                            border: { color: color("--chart-grid") },
                            ticks: { color: tickColor, maxRotation: 0, font: { family: "Inter, sans-serif", size: 10 } }
                        },
                        y: {
                            grid: { color: color("--chart-grid"), drawTicks: false },
                            border: { display: false },
                            ticks: {
                                callback: tick => rounded.format(tick),
                                color: tickColor,
                                maxTicksLimit: 5,
                                padding: 8,
                                font: { family: "Inter, sans-serif", size: 10 }
                            }
                        }
                    }
                }
            });
        }

        renderChart();
        document.addEventListener("cuidados-themechange", renderChart);
        document.fonts?.ready.then(() => window.Chart.getChart(canvas)?.update("none"));
    }

    const rows = document.querySelector("[data-movement-rows]");
    if (!rows) return;

    const movementTable = document.querySelector("[data-movement-table]");
    const empty = document.querySelector("[data-demo-empty]");
    const feedback = document.querySelector("[data-demo-feedback]");
    const originalCount = rows.children.length;
    const pagination = document.querySelector("[data-pagination-count]");
    let feedbackTimer;

    function updateRows() {
        movementTable.hidden = rows.children.length === 0;
        empty.hidden = rows.children.length !== 0;
        if (pagination) {
            const first = Number(pagination.dataset.first);
            const count = Number(pagination.dataset.count) + rows.children.length - originalCount;
            pagination.textContent = rows.children.length
                ? `${first}–${first + rows.children.length - 1} de ${count} ${pagination.dataset.itemLabel}`
                : `0 de ${count} ${pagination.dataset.itemLabel} nesta página`;
        }
    }

    function announce(message) {
        clearTimeout(feedbackTimer);
        feedback.textContent = message;
        feedbackTimer = setTimeout(() => { feedback.textContent = ""; }, 4200);
    }

    let pendingDeletion;
    const deleteDialog = document.querySelector("#delete-movement");
    rows.addEventListener("click", event => {
        const button = event.target.closest("[data-demo-delete]");
        if (!button || !deleteDialog) return;
        pendingDeletion = button.closest("tr");
        deleteDialog.querySelector("[data-delete-name]").textContent = pendingDeletion.querySelector("[data-movement-name]").textContent;
        deleteDialog.showModal();
    });
    deleteDialog?.addEventListener("close", () => { pendingDeletion = null; });
    deleteDialog?.querySelector("[data-demo-confirm-delete]")?.addEventListener("click", () => {
        if (!pendingDeletion) return;
        const row = pendingDeletion;
        const nextFocus = row.nextElementSibling ?? row.previousElementSibling;
        deleteDialog.close();
        row.remove();
        updateRows();
        (nextFocus?.querySelector("[data-demo-delete]") ?? document.querySelector("[data-dialog-open='new-movement']")).focus();
        announce("Exemplo excluído desta página.");
    });

    const create = document.querySelector("[data-demo-create]");
    create?.addEventListener("submit", async event => {
        event.preventDefault();
        const button = create.querySelector("button[type='submit']");
        if (button.disabled) return;

        const name = create.elements.description.value.trim();
        const error = create.querySelector("[data-demo-form-error]");
        if (!name) {
            error.textContent = "Informe uma descrição para o lançamento.";
            error.hidden = false;
            create.elements.description.setAttribute("aria-invalid", "true");
            create.elements.description.focus();
            return;
        }

        error.hidden = true;
        create.elements.description.removeAttribute("aria-invalid");
        const income = create.elements.kind.value === "receita";
        const amount = create.elements.amount.valueAsNumber;
        const dialog = create.closest("dialog");
        const indicator = create.querySelector(".loading-indicator");
        const label = create.querySelector("[data-submit-label]");
        button.disabled = true;
        indicator.hidden = false;
        label.textContent = "Adicionando…";
        create.setAttribute("aria-busy", "true");
        await new Promise(resolve => setTimeout(resolve, 220));

        if (dialog.open) {
            const row = document.querySelector("#movement-template").content.firstElementChild.cloneNode(true);
            const cell = key => row.querySelector(`[data-cell='${key}']`);
            const date = create.dataset.date;
            const category = income ? "Receita" : "Outras despesas";
            const price = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" }).format(amount);
            row.querySelector("[data-movement-name]").textContent = name;
            cell("mobile").textContent = `${category} · ${date}`;
            cell("category").textContent = category;
            cell("account").textContent = "Conta principal";
            cell("date").textContent = date;
            cell("amount").textContent = `${income ? "+" : "−"}${price}`;
            cell("amount").classList.add(income ? "text-positive" : "text-negative");
            row.querySelector("[data-demo-delete]")?.setAttribute("aria-label", `Excluir ${name}`);
            rows.prepend(row);
            updateRows();
            create.reset();
            dialog.close();
            announce("Exemplo adicionado nesta página.");
        }

        create.removeAttribute("aria-busy");
        button.disabled = false;
        indicator.hidden = true;
        label.textContent = "Adicionar exemplo";
    });

    const description = create?.elements.description;
    description?.addEventListener("input", () => {
        create.querySelector("[data-demo-form-error]").hidden = true;
        description.removeAttribute("aria-invalid");
    });
})();
