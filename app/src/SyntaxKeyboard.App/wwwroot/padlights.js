// Drives the on-screen pad glow and the lighting thumbnails from the shared W909LightSim (lightsim.js). Razor binds a
// host element with a lighting config; one animation loop then updates every visible host. The glow is an
// approximation of the firmware effect and is never sent to the keyboard.
window.syntaxLights = (() => {
    const targets = new Map(); // element -> { cfg, leds, kind }
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)");
    const canvasInterval = 1000 / 30;
    const startedAt = performance.now();
    let frame = 0, handle = 0, lastCanvas = 0;

    const keyIndex = new Map(W909LightSim.PAD.keys.map((key) => [key.i, key]));
    const rgb = (c) => `${Math.round(c[0])} ${Math.round(c[1])} ${Math.round(c[2])}`;

    function queryLeds(host) {
        return [...host.querySelectorAll("[data-led]")].map((node) => ({ node, led: keyIndex.get(Number(node.dataset.led)) })).filter((x) => x.led);
    }

    function paintStage(host, target, t) {
        let sum = [0, 0, 0];
        for (const { node, led } of target.leds) {
            const c = W909LightSim.sample(target.cfg, t, led);
            sum = [sum[0] + c[0], sum[1] + c[1], sum[2] + c[2]];
            node.style.setProperty("--led-rgb", rgb(c));
            node.style.setProperty("--led-a", target.cfg ? Math.min(1, (c[0] + c[1] + c[2]) / 300).toFixed(2) : "0");
        }
        const n = Math.max(1, target.leds.length);
        const mean = [sum[0] / n, sum[1] / n, sum[2] / n];
        host.style.setProperty("--glow-rgb", rgb(mean));
        host.style.setProperty("--glow-a", target.cfg ? Math.min(1, (mean[0] + mean[1] + mean[2]) / 255).toFixed(2) : "0");
    }

    function paint(host, target, now) {
        const t = (now - startedAt) / 1000;
        if (target.kind === "canvas") {
            if (now - lastCanvas >= canvasInterval - 1) W909LightSim.drawPad(host, target.cfg, t);
        } else {
            paintStage(host, target, t);
        }
    }

    function tick(now) {
        handle = 0;
        frame++;
        for (const [host, target] of targets) {
            if (!host.isConnected) { targets.delete(host); continue; }
            if (host.offsetParent === null) continue; // on a hidden tab
            if (target.kind === "stage" && frame % 45 === 0) target.leds = queryLeds(host);
            paint(host, target, now);
        }
        if (now - lastCanvas >= canvasInterval - 1) lastCanvas = now;
        ensureLoop();
    }

    function ensureLoop() {
        if (!handle && targets.size > 0 && !reduced.matches) handle = requestAnimationFrame(tick);
    }

    // cfg: null (lights off) or { mode, record: int[25] }.
    function bind(host, cfg) {
        if (!host) return;
        const kind = host instanceof HTMLCanvasElement ? "canvas" : "stage";
        const sim = cfg && cfg.record ? W909LightSim.config(cfg.mode, Uint8Array.from(cfg.record)) : null;
        const target = { cfg: sim, kind, leds: kind === "stage" ? queryLeds(host) : [] };
        targets.set(host, target);
        if (reduced.matches) paint(host, target, startedAt + 1200); // one still frame
        else {
            paint(host, target, performance.now());
            ensureLoop();
        }
    }

    function release(host) { targets.delete(host); }

    reduced.addEventListener?.("change", () => {
        if (reduced.matches) { cancelAnimationFrame(handle); handle = 0; } else ensureLoop();
    });
    document.addEventListener("visibilitychange", () => { if (!document.hidden) ensureLoop(); });

    return { bind, release };
})();
