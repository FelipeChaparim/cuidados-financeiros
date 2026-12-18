"use strict";

(() => {
    const plots = document.querySelectorAll("[data-dashboard-chart]");
    if (!plots.length || !window.Chart) {
        document.querySelectorAll(".dashboard-chart .chart-data").forEach(details => details.open = true);
        return;
    }

    const money = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
    const ticks = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL", maximumFractionDigits: 1, notation: "compact" });
    const percent = new Intl.NumberFormat("pt-BR", { style: "percent", maximumFractionDigits: 1 });
    const data = Array.from(plots, plot => {
        const canvas = plot.querySelector("canvas");
        return {
            plot, canvas,
            horizontal: canvas.dataset.horizontal === "true",
            stacked: canvas.dataset.stacked === "true",
            percentAxis: canvas.dataset.percent === "true",
            type: canvas.dataset.kind,
            labels: JSON.parse(canvas.dataset.labels),
            series: JSON.parse(canvas.dataset.series)
        };
    });

    function render() {
        const styles = getComputedStyle(document.documentElement);
        const color = name => styles.getPropertyValue(name).trim();
        const text = color("--muted");
        const grid = color("--chart-grid");
        const font = { family: "Inter, sans-serif", size: 11 };
        for (const { plot, canvas, horizontal, stacked, percentAxis, type, labels, series } of data) {
            window.Chart.getChart(canvas)?.destroy();
            plot.hidden = false;
            const line = type === "line";
            const category = {
                stacked,
                grid: { display: false },
                ticks: {
                    color: text, font, autoSkip: !horizontal, maxRotation: 0,
                    callback(index) {
                        const label = this.getLabelForValue(index);
                        const limit = horizontal ? 20 : 16;
                        return label.length > limit ? label.slice(0, limit - 1) + "…" : label;
                    }
                }
            };
            const numeric = {
                stacked, beginAtZero: !line,
                grid: { color: grid, drawTicks: false },
                border: { display: false },
                ticks: { color: text, callback: value => (percentAxis ? percent : ticks).format(value), maxTicksLimit: 5, font, padding: 7 }
            };
            new window.Chart(canvas, {
                type,
                data: {
                    labels,
                    datasets: series.map(entry => ({
                        label: entry.label, data: entry.values,
                        borderColor: color(entry.color), backgroundColor: line ? color("--chart-tint") : color(entry.color),
                        borderWidth: line ? 2 : 0, pointRadius: labels.length === 1 ? 3 : 0, pointHoverRadius: 4,
                        fill: line, borderRadius: 3, maxBarThickness: 46
                    }))
                },
                options: {
                    animation: false, responsive: true, maintainAspectRatio: false, indexAxis: horizontal ? "y" : "x",
                    interaction: { intersect: false, mode: "index", axis: horizontal ? "y" : "x" },
                    scales: { x: horizontal ? numeric : category, y: horizontal ? category : numeric },
                    plugins: {
                        legend: { display: series.length > 1, onClick: () => {}, labels: { color: text, font, boxWidth: 10 } },
                        tooltip: { callbacks: { label: item => `${item.dataset.label} · ${(percentAxis ? percent : money).format(horizontal ? item.parsed.x : item.parsed.y)}` } }
                    }
                }
            });
        }
    }

    render();
    document.addEventListener("cuidados-themechange", render);
    document.fonts?.ready.then(() => data.forEach(({ canvas }) => window.Chart.getChart(canvas)?.update("none")));
})();
