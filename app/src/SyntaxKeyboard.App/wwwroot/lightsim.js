// On-screen approximations of the W909's built-in lighting effects, informed by hardware observations. The real
// animations run in firmware; palette handling and motion can still vary by firmware version.
//
// Used only by the desktop app (padlights.js). Colors are [r, g, b] in 0..255.

const W909LightSim = (() => {
  const TAU = Math.PI * 2;
  const frac = (v) => v - Math.floor(v);
  const clamp = (v, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, v));
  const smooth = (k) => k * k * (3 - 2 * k);
  const mix = (a, b, k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k];
  const scale = (c, k) => [c[0] * k, c[1] * k, c[2] * k];
  const hsv = (h) => {
    const f = (n) => { const k = (n + frac(h) * 6) % 6; return 255 * (1 - Math.max(0, Math.min(k, 4 - k, 1))); };
    return [f(5), f(3), f(1)];
  };
  const AMBER = [255, 140, 0];

  // Top-down plan of the pad in key units (1 u = one key), measured like the 3D board: the case, the 15 key LEDs
  // (id = matrix index) and the knob and joystick caps. Used by drawPad() and to place the glow under each key.
  const PAD = {
    w: 8.7, h: 5.7,
    keys: [
      ...[[40, 2.7], [32, 3.7], [24, 4.7], [16, 5.7], [8, 6.7], [0, 7.7]].map(([i, x]) => ({ i, x, y: 1.75, w: 1 })),
      ...[[41, 1.7], [33, 2.7], [25, 3.7], [17, 4.7], [9, 5.7]].map(([i, x]) => ({ i, x, y: 2.95, w: 1 })),
      { i: 1, x: 7.2, y: 2.95, w: 2 },
      { i: 10, x: 1.825, y: 4.15, w: 1.25 }, { i: 18, x: 3.075, y: 4.15, w: 1.25 }, { i: 26, x: 5.075, y: 4.15, w: 2.75 },
    ],
    knob: { x: 1.2, y: 1.75, r: 0.7 },
    joystick: { x: 7.325, y: 4.15, r: 0.6 },
  };
  PAD.keys.forEach((k) => { k.nx = k.x / PAD.w; k.ny = k.y / PAD.h; });
  const KEY_ORDER = new Map(PAD.keys.map((key, index) => [key.i, index]));

  // rec = the 25-byte mode record [speed 0-7, direction (1 = reverse), brightness 0-5 stored inverted (0 = brightest),
  // color mask, 7 x (R, G, B)]. Returns null for LED off (mode 9) and anything else that isn't an effect. No enabled
  // colors means a rainbow fallback for palette-based effects; Constant shows color 1.
  function config(mode, rec) {
    if (!rec || rec.length < 25 || mode < 1 || mode > 8) return null;
    const colors = [];
    for (let i = 0; i < 7; i++) if (rec[3] & (1 << i)) colors.push([rec[4 + i * 3], rec[5 + i * 3], rec[6 + i * 3]]);
    const level = 0.3 + (0.7 * (5 - Math.min(5, rec[2]))) / 5;
    if (mode === 1) {
      const first = colors[0] || [rec[4], rec[5], rec[6]]; // Constant shows the lowest enabled color
      return { mode, level, rate: 0, speed: 0, dir: 0, colors: [first] };
    }
    return { mode, level, rate: 0.12 + Math.min(7, rec[0]) * 0.11, speed: Math.min(7, rec[0]), dir: rec[1] === 1 ? 1 : 0, colors };
  }

  const palette = (c, pos) => {
    const n = c.colors.length;
    if (!n) return hsv(pos);
    if (n === 1) return c.colors[0];
    const p = frac(pos) * n, i = Math.floor(p);
    return mix(c.colors[i % n], c.colors[(i + 1) % n], smooth(p - i));
  };
  const breath = (ph) => 0.08 + 0.92 * (0.5 - 0.5 * Math.cos(TAU * ph));

  // Color of one key at time t (seconds): led = { i: matrix index, nx, ny: 0..1 across the case }.
  function sample(c, t, led) {
    if (!c) return [0, 0, 0];
    const x = led.nx ?? led.x ?? 0.5, y = led.ny ?? led.y ?? 0.5, id = led.i ?? 0;
    const ph = t * c.rate, s = c.dir ? -1 : 1, order = KEY_ORDER.get(id) ?? 0;
    let col = AMBER, k = 1;
    switch (c.mode) {
      case 1: col = c.colors[0]; break;
      case 2: { // firmware fills keys in physical order, then clears them in reverse
        const count = PAD.keys.length, stepDuration = 0.24 - Math.min(7, c.speed) * 0.014;
        const phase = (t / stepDuration) % (count * 2), step = Math.floor(phase), fraction = phase - step;
        const litCount = step < count ? step + 1 : count - (step - count + 1);
        const sequenceOrder = c.dir ? count - 1 - order : order;
        col = palette(c, ph * 0.8 + s * order / Math.max(1, count - 1));
        if (sequenceOrder < litCount) k = 1;
        else if (sequenceOrder === litCount) k = step < count ? smooth(fraction) : 1 - smooth(fraction);
        else k = 0;
        break;
      }
      case 3: // the firmware generates a moving spectrum and ignores the stored palette
        col = hsv(ph * 0.45 + s * x);
        break;
      case 4: col = c.colors[0] || AMBER; k = breath(ph); break;
      case 5: { // cycle breathing: the next palette color on every breath
        const cycle = Math.floor(ph);
        col = c.colors.length ? c.colors[cycle % c.colors.length] : hsv(cycle * 0.17);
        k = breath(ph);
        break;
      }
      case 6: { // enraptured: fill in key order, clear in reverse, then advance the palette
        const count = PAD.keys.length, stepDuration = 0.24 - Math.min(7, c.speed) * 0.014;
        const phase = t / stepDuration, cycle = Math.floor(phase / (count * 2));
        const stepPhase = phase % (count * 2), step = Math.floor(stepPhase), fraction = stepPhase - step;
        const litCount = step < count ? step + 1 : count - (step - count + 1);
        col = c.colors.length ? c.colors[cycle % c.colors.length] : hsv(cycle * 0.17);
        if (order < litCount) k = 1;
        else if (order === litCount) k = step < count ? smooth(fraction) : 1 - smooth(fraction);
        else k = 0;
        break;
      }
      case 7: // neon cycles its own spectrum without the brightness dip of a breathing effect
        col = hsv(s * ph * 0.2);
        break;
      case 8: col = hsv(ph * 0.12 + s * (x * 0.4 + y * 0.2)); break; // ambilight: a slow firmware-generated spectrum wash
    }
    return scale(col, clamp(c.level * k, 0, 1));
  }

  const css = (c, a = 1) => `rgba(${Math.round(c[0])},${Math.round(c[1])},${Math.round(c[2])},${a})`;
  const average = (c, t) => {
    const sum = PAD.keys.reduce((s, key) => { const v = sample(c, t, key); return [s[0] + v[0], s[1] + v[1], s[2] + v[2]]; }, [0, 0, 0]);
    return scale(sum, 1 / PAD.keys.length);
  };

  const round = (ctx, x, y, w, h, r) => { ctx.beginPath(); ctx.roundRect(x, y, w, h, r); };

  // Draws the pad top-down into a canvas; cfg null = lights off.
  function drawPad(canvas, cfg, t) {
    const ctx = canvas.getContext("2d");
    const cw = canvas.width, ch = canvas.height;
    ctx.clearRect(0, 0, cw, ch);
    const s = Math.min(cw / PAD.w, ch / PAD.h);
    ctx.save();
    ctx.translate((cw - PAD.w * s) / 2, (ch - PAD.h * s) / 2);
    ctx.scale(s, s);
    round(ctx, 0, 0, PAD.w, PAD.h, 0.45);
    ctx.fillStyle = "#1d1e20";
    ctx.fill();
    const lit = PAD.keys.map((key) => ({ key, c: sample(cfg, t, key) }));
    ctx.globalCompositeOperation = "lighter";
    for (const { key, c } of lit) {
      if (c[0] + c[1] + c[2] < 8) continue;
      const g = ctx.createRadialGradient(key.x, key.y, 0, key.x, key.y, key.w * 0.5 + 0.95);
      g.addColorStop(0, css(c, 0.6));
      g.addColorStop(1, css(c, 0));
      ctx.fillStyle = g;
      ctx.fillRect(key.x - key.w * 0.5 - 1, key.y - 1.5, key.w + 2, 3);
    }
    ctx.globalCompositeOperation = "source-over";
    for (const { key, c } of lit) {
      round(ctx, key.x - key.w / 2 + 0.07, key.y - 0.43, key.w - 0.14, 0.86, 0.14);
      ctx.fillStyle = "#26272b";
      ctx.fill();
      round(ctx, key.x - key.w / 2 + 0.07, key.y - 0.43, key.w - 0.14, 0.86, 0.14);
      ctx.fillStyle = css(c, 0.28);
      ctx.fill();
    }
    for (const part of [PAD.knob, PAD.joystick]) {
      ctx.beginPath();
      ctx.arc(part.x, part.y, part.r * 0.86, 0, TAU);
      ctx.fillStyle = "#2c2d31";
      ctx.fill();
    }
    ctx.restore();
  }

  return { PAD, config, sample, average, drawPad, css, hsv };
})();
