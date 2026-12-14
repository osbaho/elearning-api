// Piezas de dibujo comunes a los videos provisionales del módulo 5 en adelante (window.PV).
// build.mjs carga este archivo antes de <id>.scenes.js. El de m4_v3 es anterior y no lo usa.
(function () {
  const TAU = Math.PI * 2;
  const deg = (d) => (d * Math.PI) / 180;

  /** Monitor redondo de fluoroscopia. draw(ctx) dibuja la imagen dentro del círculo (ya recortado). */
  function monitor(ctx, H, { cx, cy, r, label = 'Monitor', labelColor }, draw) {
    ctx.save();
    ctx.fillStyle = '#02070d'; ctx.strokeStyle = 'rgba(63,208,232,0.5)'; ctx.lineWidth = 3;
    H.roundRect(cx - r - 26, cy - r - 26, 2 * r + 52, 2 * r + 52, 22); ctx.fill(); ctx.stroke();
    ctx.beginPath(); ctx.arc(cx, cy, r, 0, TAU); ctx.clip();
    const g = ctx.createRadialGradient(cx, cy, r * 0.2, cx, cy, r);
    g.addColorStop(0, '#2a3138'); g.addColorStop(1, '#0c1014');
    ctx.fillStyle = g; ctx.fillRect(cx - r, cy - r, 2 * r, 2 * r);
    draw(ctx);
    ctx.restore();
    ctx.font = H.font(20, 600); ctx.fillStyle = labelColor || H.C.cyan; ctx.textAlign = 'center';
    ctx.fillText(label, cx, cy + r + 20);
  }

  /** Panel rectangular con título (cortes, esquemas). */
  function panel(ctx, H, { x, y, w, h, title }) {
    ctx.fillStyle = 'rgba(3,8,14,0.85)'; ctx.strokeStyle = 'rgba(63,208,232,0.5)'; ctx.lineWidth = 2;
    H.roundRect(x, y, w, h, 14); ctx.fill(); ctx.stroke();
    if (title) { ctx.font = H.font(24, 600); ctx.fillStyle = H.C.cyan; ctx.textAlign = 'left'; ctx.fillText(title, x + 18, y + 36); }
  }

  /** Marca de correcto (círculo verde con visto) o incorrecto (círculo rojo con X). */
  function mark(ctx, H, x, y, ok, size = 34, alpha = 1) {
    if (alpha <= 0) return;
    ctx.save(); ctx.globalAlpha *= alpha;
    const col = ok ? H.C.green : H.C.red;
    ctx.strokeStyle = col; ctx.lineWidth = 5; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.arc(x, y, size, 0, TAU); ctx.stroke();
    ctx.beginPath();
    if (ok) { ctx.moveTo(x - size * 0.45, y + 2); ctx.lineTo(x - size * 0.1, y + size * 0.38); ctx.lineTo(x + size * 0.5, y - size * 0.35); }
    else { const k = size * 0.4; ctx.moveTo(x - k, y - k); ctx.lineTo(x + k, y + k); ctx.moveTo(x + k, y - k); ctx.lineTo(x - k, y + k); }
    ctx.stroke(); ctx.restore();
  }

  /** Barras horizontales animadas (una por fila). */
  function bars(ctx, H, { x, y, rows, max, width, t0, t, source, step = 92 }) {
    const { C } = H;
    const base = ctx.globalAlpha;
    rows.forEach((row, i) => {
      const p = H.prog(t, t0 + i * 0.35, t0 + i * 0.35 + 0.9);
      const yy = y + i * step;
      ctx.globalAlpha = H.clamp(p * 2) * base;
      ctx.font = H.font(30, 500); ctx.fillStyle = C.text; ctx.textAlign = 'right';
      ctx.fillText(row.label, x - 24, yy + 40);
      ctx.fillStyle = 'rgba(143,176,196,0.15)'; H.roundRect(x, yy + 8, width, 46, 8); ctx.fill();
      const w = width * (row.value / max) * p;
      if (row.value > 0) { ctx.fillStyle = row.color || C.cyan; H.roundRect(x, yy + 8, Math.max(8, w), 46, 8); ctx.fill(); }
      ctx.font = H.font(30, 600); ctx.textAlign = 'left'; ctx.fillStyle = row.value > 0 ? C.text : C.muted;
      ctx.fillText(row.text, x + (row.value > 0 ? w : 0) + 20, yy + 42);
    });
    ctx.globalAlpha = base;
    if (source) {
      ctx.font = H.font(22, 400); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
      H.wrapText(source, 1300).forEach((l, k) => ctx.fillText(l, x - 200, y + rows.length * step + 30 + k * 30));
    }
  }

  /** Nota de fuente al pie del área de contenido. */
  function source(ctx, H, text, x, y, alpha = 1) {
    ctx.save(); ctx.globalAlpha *= alpha;
    ctx.font = H.font(22, 400); ctx.fillStyle = H.C.muted; ctx.textAlign = 'left';
    ctx.fillText(text, x, y); ctx.restore();
  }

  /** Texto con varias líneas (sin partir). */
  function lines(ctx, H, list, x, y, { size = 30, weight = 500, color, lh = 1.4, align = 'left' } = {}) {
    ctx.font = H.font(size, weight); ctx.fillStyle = color || H.C.text; ctx.textAlign = align;
    list.forEach((l, i) => ctx.fillText(l, x, y + i * size * lh));
  }

  /** Portada: rótulo, título y subtítulo a la izquierda; art(ctx, p) dibuja la ilustración. */
  function cover(ctx, s, { kicker, title, subtitle }, art) {
    const { H } = s; const { C } = H;
    const p = H.prog(s.t, 0.2, 1.6, H.easeOut);
    ctx.save(); ctx.globalAlpha *= p;
    ctx.font = H.font(34, 500); ctx.fillStyle = C.cyan; ctx.textAlign = 'left';
    ctx.fillText(kicker, 160, 430);
    ctx.font = H.font(96, 700); ctx.fillStyle = C.text;
    ctx.fillText(title, 160 - 30 * (1 - p), 545);
    ctx.font = H.font(50, 400);
    H.wrapText(subtitle, 820).forEach((l, i) => ctx.fillText(l, 160, 625 + i * 62));
    ctx.restore();
    if (art) { ctx.save(); ctx.globalAlpha *= H.prog(s.t, 0.6, 2.0); art(ctx, H.prog(s.t, 1.0, 3.8)); ctx.restore(); }
  }

  /** Cierre: tarjetas numeradas que aparecen con cada frase y una despedida. */
  function closing(ctx, s, { steps, firstCue = 1, farewell, farewellCue }) {
    const { H } = s; const { C } = H;
    const n = steps.length, cw = n === 3 ? 500 : 400, gap = n === 3 ? 60 : 40;
    const x0 = (1920 - (n * cw + (n - 1) * gap)) / 2;
    steps.forEach((st, i) => {
      const a = H.prog(s.t, s.cue(firstCue + i), s.cue(firstCue + i) + 0.8);
      const x = x0 + i * (cw + gap), y = 340;
      ctx.save(); ctx.globalAlpha *= a;
      ctx.strokeStyle = 'rgba(63,208,232,0.6)'; ctx.lineWidth = 2;
      H.roundRect(x, y + 20 * (1 - a), cw, 330, 18); ctx.stroke();
      ctx.strokeStyle = C.cyan; ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(x + 70, y + 80, 36, 0, TAU); ctx.stroke();
      ctx.font = H.font(40, 700); ctx.fillStyle = C.cyan; ctx.textAlign = 'center'; ctx.fillText(String(i + 1), x + 70, y + 94);
      ctx.textAlign = 'left'; ctx.font = H.font(38, 600); ctx.fillStyle = C.text; ctx.fillText(st.title, x + 130, y + 95);
      ctx.font = H.font(29, 400); ctx.fillStyle = C.muted;
      H.wrapText(st.body, cw - 80).forEach((l, k) => ctx.fillText(l, x + 40, y + 180 + k * 41));
      ctx.restore();
    });
    const e = H.prog(s.t, s.cue(farewellCue), s.cue(farewellCue) + 0.8);
    ctx.save(); ctx.globalAlpha *= e;
    ctx.font = H.font(44, 600); ctx.fillStyle = C.text; ctx.textAlign = 'center';
    ctx.fillText(farewell, 960, 760);
    ctx.font = H.font(24, 400); ctx.fillStyle = C.muted;
    ctx.fillText('Versión preliminar con narración sintética', 960, 804);
    ctx.restore();
  }

  /** Flecha simple de a hacia b. */
  function arrow(ctx, a, b, color, width = 4, head = 16) {
    ctx.save(); ctx.strokeStyle = color; ctx.fillStyle = color; ctx.lineWidth = width; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(...a); ctx.lineTo(...b); ctx.stroke();
    const ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
    ctx.beginPath(); ctx.moveTo(...b);
    ctx.lineTo(b[0] - head * Math.cos(ang - 0.45), b[1] - head * Math.sin(ang - 0.45));
    ctx.lineTo(b[0] - head * Math.cos(ang + 0.45), b[1] - head * Math.sin(ang + 0.45)); ctx.closePath(); ctx.fill();
    ctx.restore();
  }

  window.PV = { TAU, deg, monitor, panel, mark, bars, source, lines, cover, closing, arrow };
})();
