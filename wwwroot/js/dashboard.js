(() => {
    "use strict";

    const colors = ["#0f766e", "#4f46e5", "#b45309", "#be123c", "#0369a1"];

    function readData(id) {
        const element = document.getElementById(id);
        if (!element) return [];

        try {
            return JSON.parse(element.textContent || "[]");
        } catch {
            return [];
        }
    }

    function prepareCanvas(canvas) {
        const ratio = window.devicePixelRatio || 1;
        const width = Math.max(canvas.clientWidth, 320);
        const height = Math.max(canvas.clientHeight, 250);
        canvas.width = width * ratio;
        canvas.height = height * ratio;
        const context = canvas.getContext("2d");
        context.scale(ratio, ratio);
        return { context, width, height };
    }

    function drawAxes(context, width, height, maximum) {
        const area = { left: 48, top: 18, right: width - 16, bottom: height - 44 };
        context.font = "12px Segoe UI, sans-serif";
        context.textAlign = "right";
        context.textBaseline = "middle";

        for (let step = 0; step <= 4; step++) {
            const value = maximum * step / 4;
            const y = area.bottom - (area.bottom - area.top) * step / 4;
            context.strokeStyle = "#e2e8f0";
            context.lineWidth = 1;
            context.beginPath();
            context.moveTo(area.left, y);
            context.lineTo(area.right, y);
            context.stroke();
            context.fillStyle = "#64748b";
            context.fillText(Math.round(value).toString(), area.left - 8, y);
        }

        return area;
    }

    function drawLineChart(canvasId, dataId) {
        const canvas = document.getElementById(canvasId);
        const points = readData(dataId);
        if (!canvas || points.length === 0) return;

        const { context, width, height } = prepareCanvas(canvas);
        const area = drawAxes(context, width, height, 100);
        const spacing = points.length === 1 ? 0 : (area.right - area.left) / (points.length - 1);

        context.strokeStyle = colors[0];
        context.lineWidth = 3;
        context.beginPath();
        points.forEach((point, index) => {
            const x = points.length === 1 ? (area.left + area.right) / 2 : area.left + spacing * index;
            const y = area.bottom - (area.bottom - area.top) * Math.min(Math.max(point.Value, 0), 100) / 100;
            if (index === 0) context.moveTo(x, y); else context.lineTo(x, y);
        });
        context.stroke();

        points.forEach((point, index) => {
            const x = points.length === 1 ? (area.left + area.right) / 2 : area.left + spacing * index;
            const y = area.bottom - (area.bottom - area.top) * Math.min(Math.max(point.Value, 0), 100) / 100;
            context.fillStyle = colors[0];
            context.beginPath();
            context.arc(x, y, 4, 0, Math.PI * 2);
            context.fill();
            context.fillStyle = "#475569";
            context.textAlign = "center";
            context.textBaseline = "top";
            context.fillText(point.Label, x, area.bottom + 10);
        });
    }

    function drawBarChart(canvasId, dataId) {
        const canvas = document.getElementById(canvasId);
        const points = readData(dataId);
        if (!canvas || points.length === 0) return;

        const { context, width, height } = prepareCanvas(canvas);
        const maximum = Math.max(4, ...points.map(point => Number(point.Value) || 0));
        const area = drawAxes(context, width, height, maximum);
        const slot = (area.right - area.left) / points.length;
        const barWidth = Math.min(64, slot * 0.58);

        points.forEach((point, index) => {
            const value = Math.max(Number(point.Value) || 0, 0);
            const barHeight = (area.bottom - area.top) * value / maximum;
            const x = area.left + slot * index + (slot - barWidth) / 2;
            const y = area.bottom - barHeight;
            context.fillStyle = colors[index % colors.length];
            context.fillRect(x, y, barWidth, barHeight);
            context.fillStyle = "#475569";
            context.textAlign = "center";
            context.textBaseline = "top";
            context.fillText(point.Label, x + barWidth / 2, area.bottom + 10);
        });
    }

    function render() {
        drawLineChart("studentProgressChart", "student-progress-data");
        drawLineChart("adminScoreChart", "admin-score-data");
        drawBarChart("adminRoleChart", "admin-role-data");
        drawBarChart("adminContentChart", "admin-content-data");
    }

    render();
    let resizeTimer;
    window.addEventListener("resize", () => {
        window.clearTimeout(resizeTimer);
        resizeTimer = window.setTimeout(render, 150);
    });
})();
