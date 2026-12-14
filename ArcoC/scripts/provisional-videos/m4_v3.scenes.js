// Escenas del video provisional m4_v3 (Tobillo: mortaja y control 3D).
// Guion: docs/guiones/provisionales/guion_m4_v3_provisional.md
// Cada escena recibe ctx y s = { t (segundos dentro de la escena), dur, cue(i) (inicio de la frase i), H (utilidades) }.
// Los esquemas son didácticos: muestran la relación entre la rotación y la imagen, no una anatomía a escala.
(function () {
  const TAU = Math.PI * 2;
  const deg = (d) => (d * Math.PI) / 180;
  const MORTISE_DEG = 17; // dentro del rango de 15° a 20°

  // ---------- Radiografía esquemática del tobillo (vista coronal) ----------
  // u: unidades del esquema. mortise01: 0 = AP simple, 1 = mortaja.
  function tibiaPath(ctx, P) {
    ctx.beginPath();
    ctx.moveTo(...P(-1.05, -4)); ctx.lineTo(...P(-1.15, -1.6)); ctx.lineTo(...P(-1.55, -0.6));
    ctx.lineTo(...P(-1.55, 0.5)); ctx.quadraticCurveTo(...P(-1.5, 0.95), ...P(-1.25, 0.95));
    ctx.quadraticCurveTo(...P(-1.02, 0.9), ...P(-1.0, 0.6)); ctx.lineTo(...P(-1.0, -0.05));
    ctx.quadraticCurveTo(...P(0.15, -0.28), ...P(1.25, -0.15));
    ctx.lineTo(...P(1.32, -0.6)); ctx.lineTo(...P(1.02, -1.6)); ctx.lineTo(...P(1.0, -4)); ctx.closePath();
  }
  function talusPath(ctx, P) {
    ctx.beginPath();
    ctx.moveTo(...P(-0.82, 0.85)); ctx.lineTo(...P(-0.82, 0.2));
    ctx.quadraticCurveTo(...P(-0.8, 0.02), ...P(-0.5, 0.0));
    ctx.quadraticCurveTo(...P(0.15, -0.12), ...P(0.85, 0.0));
    ctx.quadraticCurveTo(...P(1.12, 0.05), ...P(1.12, 0.3)); ctx.lineTo(...P(1.12, 0.95));
    ctx.quadraticCurveTo(...P(1.0, 1.5), ...P(0.3, 1.55)); ctx.quadraticCurveTo(...P(-0.7, 1.5), ...P(-0.82, 0.85));
    ctx.closePath();
  }
  function fibulaPath(ctx, P, fx) {
    ctx.beginPath();
    ctx.moveTo(...P(fx - 0.26, -4)); ctx.lineTo(...P(fx - 0.3, -1.2)); ctx.lineTo(...P(fx - 0.38, -0.5));
    ctx.lineTo(...P(fx - 0.38, 0.55)); ctx.quadraticCurveTo(...P(fx - 0.3, 1.2), ...P(fx, 1.28));
    ctx.quadraticCurveTo(...P(fx + 0.36, 1.1), ...P(fx + 0.33, 0.5)); ctx.lineTo(...P(fx + 0.3, -0.6));
    ctx.lineTo(...P(fx + 0.24, -4)); ctx.closePath();
  }
  const fibulaX = (m) => 1.13 + (1.70 - 1.13) * m;

  /** Monitor redondo de fluoroscopia con el tobillo. Devuelve el mapeo P para dibujar encima. */
  function drawXray(ctx, H, { cx, cy, r, scale, mortise, highlightOverlap = 0, screws = 0, label = 'Monitor' }) {
    const { C } = H;
    const ox = cx - 0.15 * scale, oy = cy + 0.25 * scale;
    const P = (x, y) => [ox + x * scale, oy + y * scale];
    ctx.save();
    // Marco del monitor
    ctx.fillStyle = '#02070d'; ctx.strokeStyle = 'rgba(63,208,232,0.5)'; ctx.lineWidth = 3;
    H.roundRect(cx - r - 26, cy - r - 26, 2 * r + 52, 2 * r + 52, 22); ctx.fill(); ctx.stroke();
    ctx.beginPath(); ctx.arc(cx, cy, r, 0, TAU); ctx.clip();
    const g = ctx.createRadialGradient(cx, cy, r * 0.2, cx, cy, r);
    g.addColorStop(0, '#2a3138'); g.addColorStop(1, '#0c1014');
    ctx.fillStyle = g; ctx.fillRect(cx - r, cy - r, 2 * r, 2 * r);
    // Huesos con mezcla aditiva: donde se superponen se ven más claros, como en la placa real.
    ctx.globalCompositeOperation = 'lighter';
    ctx.fillStyle = 'rgba(150,160,168,0.55)';
    tibiaPath(ctx, P); ctx.fill();
    talusPath(ctx, P); ctx.fill();
    const fx = fibulaX(mortise);
    fibulaPath(ctx, P, fx); ctx.fill();
    ctx.globalCompositeOperation = 'source-over';
    // Borde de la escotadura peronea de la tibia (referencia del espacio claro tibioperoneo)
    ctx.strokeStyle = 'rgba(230,236,240,0.35)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.moveTo(...P(1.12, -1.35)); ctx.quadraticCurveTo(...P(1.1, -0.85), ...P(1.2, -0.42)); ctx.stroke();
    if (highlightOverlap > 0) {
      ctx.save();
      fibulaPath(ctx, P, fx); ctx.clip();
      ctx.fillStyle = `rgba(245,176,65,${0.42 * highlightOverlap})`;
      tibiaPath(ctx, P); ctx.fill(); talusPath(ctx, P); ctx.fill();
      ctx.restore();
    }
    if (screws > 0) drawPlateAndScrews(ctx, P, screws);
    ctx.restore();
    ctx.font = H.font(20, 600); ctx.fillStyle = C.cyan; ctx.textAlign = 'center';
    ctx.fillText(label, cx, cy + r + 20);
    return P;
  }

  // Placa medial con tornillos (para la escena del CBCT): en 2D, todos parecen quedar sobre la línea articular.
  function drawPlateAndScrews(ctx, P, alpha) {
    ctx.save();
    ctx.globalAlpha *= alpha;
    ctx.fillStyle = 'rgba(240,248,255,0.92)';
    ctx.beginPath(); ctx.moveTo(...P(-1.72, -2.6)); ctx.lineTo(...P(-1.6, -2.6)); ctx.lineTo(...P(-1.66, 0.55));
    ctx.lineTo(...P(-1.8, 0.55)); ctx.closePath(); ctx.fill();
    ctx.strokeStyle = 'rgba(240,248,255,0.95)'; ctx.lineWidth = 7; ctx.lineCap = 'round';
    for (const [y, len] of [[-2.2, 1.9], [-1.5, 2.1], [-0.85, 2.2], [-0.38, 2.0]]) {
      ctx.beginPath(); ctx.moveTo(...P(-1.7, y)); ctx.lineTo(...P(-1.7 + len, y + 0.12)); ctx.stroke();
    }
    ctx.restore();
  }

  // ---------- Corte axial del tobillo visto desde arriba (anterior hacia arriba) ----------
  function drawAxial(ctx, H, { cx, cy, scale, legDeg, armDeg = 0, showLine = 1, showAngle = 1 }) {
    const { C } = H;
    const a = deg(legDeg);
    const R = (x, y) => [cx + scale * (x * Math.cos(a) + y * Math.sin(a)), cy + scale * (-x * Math.sin(a) + y * Math.cos(a))];
    // Hacia dónde apuntan los dedos (gira con la pierna)
    ctx.save();
    ctx.strokeStyle = 'rgba(143,176,196,0.8)'; ctx.fillStyle = 'rgba(143,176,196,0.8)'; ctx.lineWidth = 3;
    const t0 = R(0, -1.35), t1 = R(0, -2.7);
    ctx.beginPath(); ctx.moveTo(...t0); ctx.lineTo(...t1); ctx.stroke();
    const ang = Math.atan2(t1[1] - t0[1], t1[0] - t0[0]);
    ctx.beginPath(); ctx.moveTo(...t1);
    ctx.lineTo(t1[0] - 16 * Math.cos(ang - 0.45), t1[1] - 16 * Math.sin(ang - 0.45));
    ctx.lineTo(t1[0] - 16 * Math.cos(ang + 0.45), t1[1] - 16 * Math.sin(ang + 0.45)); ctx.closePath(); ctx.fill();
    ctx.font = H.font(22, 500); ctx.textAlign = 'center'; ctx.fillText('Dedos', ...R(0.55, -2.55));
    // Huesos
    const bone = (x, y, rx, ry, fill) => {
      ctx.beginPath();
      for (let i = 0; i <= 48; i++) {
        const th = (i / 48) * TAU;
        const p = R(x + rx * Math.cos(th), y + ry * Math.sin(th));
        if (i === 0) ctx.moveTo(...p); else ctx.lineTo(...p);
      }
      ctx.fillStyle = fill; ctx.fill(); ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 2; ctx.stroke();
    };
    bone(0, 0, 0.95, 1.2, 'rgba(214,226,236,0.22)');
    bone(-1.25, -0.15, 0.32, 0.36, 'rgba(214,226,236,0.32)');
    bone(1.3, 0.62, 0.34, 0.36, 'rgba(214,226,236,0.32)');
    ctx.font = H.font(22, 500); ctx.fillStyle = C.text; ctx.textAlign = 'center';
    ctx.fillText('Astrágalo', ...R(0, 0.12));
    ctx.fillText('Maléolo int.', ...R(-1.25, -0.75));
    ctx.fillText('Peroné', ...R(1.35, 1.35));
    // Línea bimaleolar
    if (showLine > 0) {
      ctx.globalAlpha *= showLine;
      ctx.strokeStyle = C.amber; ctx.lineWidth = 3; ctx.setLineDash([12, 8]);
      ctx.beginPath(); ctx.moveTo(...R(-2.1, -0.43)); ctx.lineTo(...R(2.2, 0.96)); ctx.stroke(); ctx.setLineDash([]);
      ctx.globalAlpha /= showLine;
    }
    ctx.restore();
    // Haz y detector (el arco puede girar para compensar)
    const b = deg(armDeg);
    const BR = (x, y) => [cx + scale * (x * Math.cos(b) + y * Math.sin(b)), cy + scale * (-x * Math.sin(b) + y * Math.cos(b))];
    ctx.save();
    ctx.fillStyle = 'rgba(63,208,232,0.10)';
    ctx.beginPath(); ctx.moveTo(...BR(-0.25, -3.6)); ctx.lineTo(...BR(0.25, -3.6)); ctx.lineTo(...BR(2.6, 2.7)); ctx.lineTo(...BR(-2.6, 2.7)); ctx.closePath(); ctx.fill();
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 8; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(...BR(-2.8, 2.9)); ctx.lineTo(...BR(2.8, 2.9)); ctx.stroke();
    ctx.fillStyle = C.cyan; ctx.beginPath(); ctx.arc(...BR(0, -3.75), 14, 0, TAU); ctx.fill();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.cyan; ctx.textAlign = 'center';
    ctx.fillText('Tubo', ...BR(0, -4.15));
    ctx.fillText('Detector', ...BR(0, 3.45));
    ctx.restore();
    // Ángulo entre la línea bimaleolar y el detector
    if (showAngle > 0) {
      const lineAngle = 16.8 - legDeg - armDeg; // ángulo residual respecto del detector
      const shown = Math.max(0, Math.round(16.8 - lineAngle));
      ctx.save(); ctx.globalAlpha *= showAngle;
      ctx.font = H.font(34, 600); ctx.textAlign = 'left';
      const ok = Math.abs(lineAngle) < 1.5;
      ctx.fillStyle = ok ? C.green : C.text;
      ctx.fillText(`Rotación: ${shown}°`, cx - scale * 2.9, cy + scale * 4.35);
      ctx.font = H.font(24, 500); ctx.fillStyle = ok ? C.green : C.muted;
      ctx.fillText(ok ? 'Línea bimaleolar paralela al detector' : 'Línea bimaleolar inclinada', cx - scale * 2.9, cy + scale * 4.35 + 38);
      ctx.restore();
    }
  }

  function caliper(ctx, H, a, b, text, align = 'left', alpha = 1) {
    const { C } = H;
    ctx.save(); ctx.globalAlpha *= alpha;
    ctx.strokeStyle = C.amber; ctx.fillStyle = C.amber; ctx.lineWidth = 3;
    ctx.beginPath(); ctx.moveTo(...a); ctx.lineTo(...b); ctx.stroke();
    const dx = b[0] - a[0], dy = b[1] - a[1], L = Math.hypot(dx, dy) || 1;
    const nx = -dy / L * 10, ny = dx / L * 10;
    for (const p of [a, b]) { ctx.beginPath(); ctx.moveTo(p[0] - nx, p[1] - ny); ctx.lineTo(p[0] + nx, p[1] + ny); ctx.stroke(); }
    ctx.font = H.font(26, 600); ctx.textAlign = align;
    const mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2;
    ctx.fillText(text, mx + (align === 'left' ? 30 : align === 'right' ? -30 : 0), my + (align === 'center' ? -22 : 9));
    ctx.restore();
  }

  function bars(ctx, H, { x, y, rows, max, width, t0, t, source }) {
    const { C } = H;
    rows.forEach((row, i) => {
      const p = H.prog(t, t0 + i * 0.35, t0 + i * 0.35 + 0.9);
      const yy = y + i * 92;
      ctx.globalAlpha = H.clamp(p * 2) * (ctx.globalAlpha || 1);
      ctx.font = H.font(32, 500); ctx.fillStyle = C.text; ctx.textAlign = 'right';
      ctx.fillText(row.label, x - 24, yy + 40);
      ctx.fillStyle = 'rgba(143,176,196,0.15)'; H.roundRect(x, yy + 8, width, 46, 8); ctx.fill();
      const w = width * (row.value / max) * p;
      if (row.value > 0) { ctx.fillStyle = row.color || C.cyan; H.roundRect(x, yy + 8, Math.max(8, w), 46, 8); ctx.fill(); }
      ctx.font = H.font(32, 600); ctx.textAlign = 'left'; ctx.fillStyle = row.value > 0 ? C.text : C.muted;
      ctx.fillText(row.text, x + (row.value > 0 ? w : 0) + 20, yy + 42);
      ctx.globalAlpha = 1;
    });
    if (source) {
      ctx.font = H.font(22, 400); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
      ctx.fillText(source, x - 200, y + rows.length * 92 + 30);
    }
  }

  // ---------- Arco en C de perfil (escena del láser) ----------
  function drawCArmSide(ctx, H, { cx, cy, s, laser }) {
    const { C } = H;
    // Mesa y pierna
    ctx.fillStyle = 'rgba(143,176,196,0.18)'; ctx.fillRect(cx - 560, cy + 40, 900, 22);
    ctx.strokeStyle = 'rgba(232,244,248,0.75)'; ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(cx - 560, cy - 24); ctx.quadraticCurveTo(cx - 250, cy - 44, cx - 60, cy - 30);
    ctx.quadraticCurveTo(cx + 10, cy - 30, cx + 30, cy - 90); ctx.lineTo(cx + 55, cy - 210);
    ctx.quadraticCurveTo(cx + 75, cy - 235, cx + 100, cy - 215); ctx.lineTo(cx + 105, cy - 60);
    ctx.quadraticCurveTo(cx + 110, cy + 36, cx + 50, cy + 38); ctx.lineTo(cx - 560, cy + 38);
    ctx.stroke();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Pierna sobre la mesa', cx - 330, cy + 100);
    // Arco en C (de perfil): detector arriba, tubo abajo
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 16; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.arc(cx - 15, cy - 20, s, deg(-90), deg(90), true); ctx.stroke();
    ctx.fillStyle = C.cyan;
    H.roundRect(cx - 95, cy - 20 - s - 20, 160, 46, 8); ctx.fill();
    H.roundRect(cx - 65, cy - 20 + s - 30, 100, 54, 8); ctx.fill();
    ctx.font = H.font(22, 600); ctx.fillStyle = '#04121f'; ctx.textAlign = 'center';
    ctx.fillText('Detector', cx - 15, cy - 20 - s + 10);
    ctx.fillText('Tubo', cx - 15, cy - 20 + s + 5);
    // Láser
    if (laser > 0) {
      ctx.save(); ctx.globalAlpha *= laser;
      ctx.strokeStyle = C.red; ctx.lineWidth = 3; ctx.shadowColor = C.red; ctx.shadowBlur = 14;
      ctx.beginPath(); ctx.moveTo(cx - 15, cy - 20 - s + 26); ctx.lineTo(cx - 15, cy - 32); ctx.stroke();
      ctx.restore();
    }
  }

  // Tobillo visto de frente con los dos maléolos y la cruz del láser
  function drawLaserTarget(ctx, H, { cx, cy, p }) {
    const { C } = H;
    ctx.strokeStyle = 'rgba(232,244,248,0.75)'; ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(cx - 110, cy - 260); ctx.lineTo(cx - 120, cy - 40);
    ctx.quadraticCurveTo(cx - 175, cy + 10, cx - 140, cy + 70); // maléolo interno
    ctx.quadraticCurveTo(cx - 120, cy + 140, cx - 130, cy + 230);
    ctx.moveTo(cx + 105, cy - 260); ctx.lineTo(cx + 115, cy - 20);
    ctx.quadraticCurveTo(cx + 175, cy + 50, cx + 140, cy + 120); // maléolo externo, más bajo
    ctx.quadraticCurveTo(cx + 120, cy + 170, cx + 130, cy + 230);
    ctx.stroke();
    ctx.fillStyle = 'rgba(245,176,65,0.9)';
    ctx.beginPath(); ctx.arc(cx - 148, cy + 25, 9, 0, TAU); ctx.fill();
    ctx.beginPath(); ctx.arc(cx + 150, cy + 70, 9, 0, TAU); ctx.fill();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
    ctx.fillText('Maléolo interno', cx - 230, cy - 20);
    ctx.fillText('Maléolo externo', cx + 240, cy + 140);
    // Cruz del láser: viaja desde fuera de centro hasta el punto medio entre los maléolos
    const tx = cx + 1, ty = cy + 47;
    const lx = H.lerp(cx + 150, tx, p), ly = H.lerp(cy - 170, ty, p);
    ctx.save();
    ctx.strokeStyle = C.red; ctx.lineWidth = 3; ctx.shadowColor = C.red; ctx.shadowBlur = 16;
    ctx.beginPath(); ctx.moveTo(lx - 260, ly); ctx.lineTo(lx + 260, ly); ctx.moveTo(lx, ly - 260); ctx.lineTo(lx, ly + 220); ctx.stroke();
    ctx.restore();
    if (p > 0.98) {
      ctx.strokeStyle = C.green; ctx.lineWidth = 3;
      ctx.beginPath(); ctx.arc(tx, ty, 26, 0, TAU); ctx.stroke();
      ctx.font = H.font(24, 600); ctx.fillStyle = C.green; ctx.textAlign = 'left';
      ctx.fillText('Centrado entre los maléolos', tx + 40, ty - 34);
    }
  }

  // ---------- CBCT: arco girando alrededor del tobillo (vista axial) ----------
  function drawSweep(ctx, H, { cx, cy, clear, sweep }) {
    const { C } = H;
    const R = 210;
    ctx.save();
    ctx.strokeStyle = 'rgba(63,208,232,0.35)'; ctx.setLineDash([10, 10]); ctx.lineWidth = 2;
    ctx.beginPath(); ctx.arc(cx, cy, R + 60, 0, TAU); ctx.stroke(); ctx.setLineDash([]);
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Radio de giro del arco', cx, cy - R - 80);
    // Tobillo
    ctx.fillStyle = 'rgba(214,226,236,0.25)'; ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.ellipse(cx, cy, 80, 100, 0, 0, TAU); ctx.fill(); ctx.stroke();
    ctx.fillStyle = C.text; ctx.fillText('Tobillo', cx, cy + 8);
    // Obstáculos que hay que sacar del recorrido
    const obstacles = [
      { label: 'Cable', x: cx + 120, y: cy - 150, w: 130, h: 34, ox: 1, oy: -1 },
      { label: 'Soporte', x: cx - 250, y: cy + 90, w: 120, h: 56, ox: -1, oy: 1 },
    ];
    for (const o of obstacles) {
      const xx = H.lerp(o.x, o.x + Math.sign(o.ox) * 210, clear), yy = H.lerp(o.y, o.y + Math.sign(o.oy) * 60, clear);
      ctx.fillStyle = clear > 0.99 ? 'rgba(91,214,138,0.25)' : 'rgba(245,176,65,0.3)';
      ctx.strokeStyle = clear > 0.99 ? C.green : C.amber; ctx.lineWidth = 3;
      H.roundRect(xx, yy, o.w, o.h, 8); ctx.fill(); ctx.stroke();
      ctx.font = H.font(22, 600); ctx.fillStyle = clear > 0.99 ? C.green : C.amber; ctx.textAlign = 'center';
      ctx.fillText(o.label, xx + o.w / 2, yy + o.h / 2 + 8);
    }
    // Recorrido ya barrido (~190°)
    const start = deg(-95), cur = start + deg(190) * sweep;
    if (sweep > 0) {
      ctx.strokeStyle = 'rgba(63,208,232,0.35)'; ctx.lineWidth = 30;
      ctx.beginPath(); ctx.arc(cx, cy, R, start, cur); ctx.stroke();
    }
    // Arco: tubo y detector opuestos, unidos por la C
    const tube = [cx + R * Math.cos(cur), cy + R * Math.sin(cur)];
    const det = [cx - (R - 40) * Math.cos(cur), cy - (R - 40) * Math.sin(cur)];
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 12;
    ctx.beginPath(); ctx.arc(cx, cy, R + 20, cur, cur + Math.PI, false); ctx.stroke();
    ctx.fillStyle = 'rgba(63,208,232,0.12)';
    ctx.beginPath(); ctx.moveTo(...tube);
    const px = -Math.sin(cur), py = Math.cos(cur);
    ctx.lineTo(det[0] + px * 120, det[1] + py * 120); ctx.lineTo(det[0] - px * 120, det[1] - py * 120); ctx.closePath(); ctx.fill();
    ctx.fillStyle = C.cyan;
    ctx.beginPath(); ctx.arc(...tube, 20, 0, TAU); ctx.fill();
    ctx.save(); ctx.translate(...det); ctx.rotate(cur + Math.PI / 2); ctx.fillRect(-120, -12, 240, 24); ctx.restore();
    ctx.font = H.font(28, 600); ctx.fillStyle = C.text; ctx.textAlign = 'center';
    ctx.fillText(`Barrido: ${Math.round(190 * sweep)}°`, cx, cy + R + 125);
    ctx.restore();
  }

  // Cortes MPR esquemáticos: el coronal muestra la punta de un tornillo cruzando la línea articular.
  function drawMPR(ctx, H, { x, y, slice }) {
    const { C } = H;
    const pw = 440, ph = 440, gap = 40;
    const names = ['Axial', 'Coronal', 'Sagital'];
    for (let i = 0; i < 3; i++) {
      const px = x + i * (pw + gap);
      ctx.fillStyle = '#03080e'; ctx.strokeStyle = 'rgba(63,208,232,0.5)'; ctx.lineWidth = 2;
      H.roundRect(px, y, pw, ph, 14); ctx.fill(); ctx.stroke();
      ctx.font = H.font(24, 600); ctx.fillStyle = C.cyan; ctx.textAlign = 'left';
      ctx.fillText(names[i], px + 18, y + 36);
      ctx.save(); H.roundRect(px, y, pw, ph, 14); ctx.clip();
      const cx = px + pw / 2, cy = y + ph / 2 + 20;
      ctx.fillStyle = 'rgba(170,180,188,0.5)';
      if (i === 0) {
        ctx.beginPath(); ctx.ellipse(cx - 20, cy, 120, 95, 0, 0, TAU); ctx.fill();
        ctx.beginPath(); ctx.ellipse(cx + 125, cy + 30, 38, 40, 0, 0, TAU); ctx.fill();
        // tornillos en corte axial
        ctx.strokeStyle = 'rgba(245,250,255,0.95)'; ctx.lineWidth = 8;
        ctx.beginPath(); ctx.moveTo(cx - 140, cy - 30); ctx.lineTo(cx + 60, cy - 18); ctx.stroke();
        // línea del corte coronal actual
        const sy = H.lerp(cy - 90, cy + 90, slice);
        ctx.strokeStyle = C.amber; ctx.lineWidth = 2; ctx.setLineDash([8, 6]);
        ctx.beginPath(); ctx.moveTo(px + 20, sy); ctx.lineTo(px + pw - 20, sy); ctx.stroke(); ctx.setLineDash([]);
      } else if (i === 1) {
        // tibia distal, línea articular y astrágalo
        ctx.beginPath(); ctx.moveTo(cx - 120, y + 50); ctx.lineTo(cx - 135, cy - 20); ctx.lineTo(cx - 140, cy + 40);
        ctx.lineTo(cx - 110, cy + 40); ctx.lineTo(cx - 100, cy - 10); ctx.quadraticCurveTo(cx, cy - 30, cx + 110, cy - 14);
        ctx.lineTo(cx + 120, y + 50); ctx.closePath(); ctx.fill();
        ctx.beginPath(); ctx.moveTo(cx - 95, cy + 70); ctx.quadraticCurveTo(cx - 92, cy - 2, cx, cy - 6); ctx.quadraticCurveTo(cx + 100, cy, cx + 100, cy + 70);
        ctx.lineTo(cx + 80, cy + 150); ctx.lineTo(cx - 80, cy + 150); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = 'rgba(232,244,248,0.35)'; ctx.lineWidth = 2;
        ctx.beginPath(); ctx.moveTo(cx - 100, cy - 13); ctx.quadraticCurveTo(cx, cy - 26, cx + 110, cy - 12); ctx.stroke();
        // tornillo: según el corte, su punta baja más que la línea articular
        const depth = H.clamp((slice - 0.35) / 0.3);
        const tipY = H.lerp(cy - 40, cy + 6, depth);
        ctx.strokeStyle = 'rgba(245,250,255,0.95)'; ctx.lineWidth = 9; ctx.lineCap = 'round';
        ctx.beginPath(); ctx.moveTo(cx - 150, cy - 80); ctx.lineTo(cx + 30, tipY); ctx.stroke();
        if (depth > 0.85) {
          ctx.strokeStyle = C.amber; ctx.lineWidth = 4;
          ctx.beginPath(); ctx.arc(cx + 30, tipY, 30, 0, TAU); ctx.stroke();
        }
      } else {
        ctx.beginPath(); ctx.moveTo(cx - 60, y + 50); ctx.lineTo(cx - 80, cy - 16); ctx.quadraticCurveTo(cx, cy - 34, cx + 80, cy - 16);
        ctx.lineTo(cx + 60, y + 50); ctx.closePath(); ctx.fill();
        ctx.beginPath(); ctx.ellipse(cx, cy + 60, 95, 70, 0, Math.PI, TAU); ctx.lineTo(cx + 95, cy + 150); ctx.lineTo(cx - 95, cy + 150); ctx.closePath(); ctx.fill();
      }
      ctx.restore();
    }
    // Deslizador de cortes
    const sx = x + pw + gap, sw = pw, syy = y + ph + 34;
    ctx.fillStyle = 'rgba(143,176,196,0.25)'; H.roundRect(sx, syy, sw, 10, 5); ctx.fill();
    ctx.fillStyle = C.cyan; ctx.beginPath(); ctx.arc(sx + sw * slice, syy + 5, 16, 0, TAU); ctx.fill();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.textAlign = 'right'; ctx.fillText('Recorrer los cortes', sx - 24, syy + 12);
  }

  window.SCENES = {
    portada(ctx, s) {
      const { H } = s; const { C } = H;
      const p = H.prog(s.t, 0.2, 1.6, H.easeOut);
      ctx.globalAlpha *= p;
      ctx.font = H.font(34, 500); ctx.fillStyle = C.cyan; ctx.textAlign = 'left';
      ctx.fillText('Módulo 4  ·  Video 3', 160, 430);
      ctx.font = H.font(104, 700); ctx.fillStyle = C.text;
      ctx.fillText('Tobillo', 160 - 30 * (1 - p), 550);
      ctx.font = H.font(54, 400); ctx.fillStyle = C.text;
      ctx.fillText('Proyección de mortaja y control 3D', 160, 630);
      drawXray(ctx, H, { cx: 1450, cy: 540, r: 250, scale: 92, mortise: H.prog(s.t, 1.0, 3.6), label: 'Mortaja' });
    },

    ap(ctx, s) {
      const { H } = s;
      const hl = H.prog(s.t, s.cue(3), s.cue(3) + 1.2);
      drawAxial(ctx, H, { cx: 560, cy: 500, scale: 56, legDeg: 0, showLine: H.prog(s.t, s.cue(2), s.cue(2) + 1), showAngle: 0 });
      drawXray(ctx, H, { cx: 1380, cy: 500, r: 260, scale: 95, mortise: 0, highlightOverlap: hl, label: 'Monitor: AP simple' });
      if (hl > 0) {
        ctx.save(); ctx.globalAlpha *= hl;
        ctx.font = H.font(26, 600); ctx.fillStyle = H.C.amber; ctx.textAlign = 'left';
        ctx.textAlign = 'center'; ctx.fillText('Superposición: el peroné tapa el borde externo del astrágalo', 1380, 832);
        ctx.restore();
      }
    },

    mortaja(ctx, s) {
      const { H } = s;
      // Frase 3: se gira la pierna. Frase 4: alternativa, la pierna vuelve y gira el arco.
      const rotLeg = H.prog(s.t, s.cue(2) + 1.0, s.cue(2) + 4.5);
      const back = H.prog(s.t, s.cue(3) + 0.2, s.cue(3) + 1.6);
      const arm = H.prog(s.t, s.cue(3) + 1.8, s.cue(3) + 3.6);
      const legDeg = MORTISE_DEG * rotLeg * (1 - back);
      const armDeg = MORTISE_DEG * arm;
      const total = legDeg + armDeg;
      drawAxial(ctx, H, { cx: 560, cy: 500, scale: 56, legDeg, armDeg, showLine: 1, showAngle: 1 });
      ctx.font = H.font(26, 600); ctx.fillStyle = H.C.cyan; ctx.textAlign = 'left';
      const mode = s.t >= s.cue(3) + 0.2 ? 'Pierna fija: gira el arco' : 'Gira la pierna hacia adentro';
      ctx.fillText(mode, 110, 330);
      const m = H.clamp(total / MORTISE_DEG);
      drawXray(ctx, H, { cx: 1380, cy: 500, r: 260, scale: 95, mortise: m, highlightOverlap: 1 - m, label: m > 0.98 ? 'Monitor: mortaja' : 'Monitor' });
      if (s.t > s.cue(4)) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 1);
        ctx.font = H.font(26, 600); ctx.fillStyle = H.C.green; ctx.textAlign = 'left';
        ctx.textAlign = 'center'; ctx.fillText('Espacio articular continuo: por dentro, arriba y por fuera', 1380, 832);
        ctx.restore();
      }
    },

    medidas(ctx, s) {
      const { H } = s; const { C } = H;
      const P = drawXray(ctx, H, { cx: 640, cy: 520, r: 300, scale: 125, mortise: 1, label: 'Mortaja' });
      const a1 = H.prog(s.t, s.cue(1), s.cue(1) + 0.8);
      const a2 = H.prog(s.t, s.cue(2), s.cue(2) + 0.8);
      const a3 = H.prog(s.t, s.cue(3), s.cue(3) + 0.8);
      caliper(ctx, H, P(-1.0, 0.42), P(-0.82, 0.42), '', 'left', a1);
      caliper(ctx, H, P(0.15, -0.2), P(0.15, -0.07), '', 'left', a1);
      if (a2 > 0) {
        ctx.save(); ctx.globalAlpha *= a2; ctx.strokeStyle = C.green; ctx.lineWidth = 4;
        ctx.beginPath(); ctx.moveTo(...P(-0.91, 0.8)); ctx.lineTo(...P(-0.91, 0.1)); ctx.quadraticCurveTo(...P(0.15, -0.3), ...P(1.21, 0.1)); ctx.lineTo(...P(1.21, 0.8)); ctx.stroke();
        ctx.restore();
      }
      caliper(ctx, H, P(1.12, -0.85), P(1.32, -0.85), '', 'left', a3);
      const items = [
        { n: '1', title: 'Espacio claro medial', body: '≤ 4 mm y no mayor que el superior', a: a1 },
        { n: '2', title: 'Espacio articular', body: 'Parejo en todo su recorrido', a: a2 },
        { n: '3', title: 'Espacio claro tibioperoneo', body: '< 6 mm (si es mayor: sospechar sindesmosis)', a: a3 },
      ];
      items.forEach((it, i) => {
        const y = 330 + i * 170;
        ctx.save(); ctx.globalAlpha *= it.a;
        ctx.strokeStyle = C.amber; ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(1130, y, 30, 0, TAU); ctx.stroke();
        ctx.font = H.font(32, 700); ctx.fillStyle = C.amber; ctx.textAlign = 'center'; ctx.fillText(it.n, 1130, y + 11);
        ctx.textAlign = 'left'; ctx.font = H.font(36, 600); ctx.fillStyle = C.text; ctx.fillText(it.title, 1190, y - 4);
        ctx.font = H.font(30, 400); ctx.fillStyle = C.muted; ctx.fillText(it.body, 1190, y + 40);
        ctx.restore();
      });
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 1);
      ctx.font = H.font(24, 400); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
      ctx.fillText('Valores de referencia clásicos (Harper y Keller, Foot Ankle 1989).', 1100, 850);
      ctx.fillText('Se interpretan con el paciente y con el tobillo sano.', 1100, 886);
      ctx.restore();
    },

    laser(ctx, s) {
      const { H } = s; const { C } = H;
      const toBars = H.prog(s.t, s.cue(2) - 0.2, s.cue(2) + 0.6);
      ctx.save(); ctx.globalAlpha *= 1 - toBars;
      drawCArmSide(ctx, H, { cx: 640, cy: 600, s: 230, laser: H.prog(s.t, s.cue(1), s.cue(1) + 0.6) });
      drawLaserTarget(ctx, H, { cx: 1440, cy: 560, p: H.prog(s.t, s.cue(1) + 1.0, s.cue(1) + 4.0) });
      ctx.restore();
      if (toBars > 0) {
        ctx.save(); ctx.globalAlpha *= toBars;
        ctx.font = H.font(30, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
        ctx.fillText('Reducción del tiempo de fluoroscopia con el láser', 520, 330);
        bars(ctx, H, {
          x: 720, y: 380, width: 820, max: 45, t0: s.cue(2) + 0.3, t: s.t,
          rows: [
            { label: 'Total', value: 19, text: '−19 %' },
            { label: 'Rodilla', value: 39, text: '−39 %' },
            { label: 'Tobillo', value: 29, text: '−29 %', color: C.amber },
            { label: 'Cadera', value: 0, text: 'sin beneficio' },
          ],
          source: 'Shuler et al., J Orthop Trauma 2013;27:e97–e102. Estudio en cadáveres con un OEC 9900 Elite.',
        });
        const c = H.prog(s.t, s.cue(3), s.cue(3) + 0.8);
        ctx.globalAlpha *= c;
        ctx.font = H.font(28, 600); ctx.fillStyle = C.green; ctx.textAlign = 'left';
        ctx.fillText('Más imágenes centradas en rodilla y tobillo', 720, 820);
        ctx.restore();
      }
    },

    cbct(ctx, s) {
      const { H } = s; const { C } = H;
      const phaseB = H.prog(s.t, s.cue(2) - 0.3, s.cue(2) + 0.5);
      const phaseC = H.prog(s.t, s.cue(4) - 0.3, s.cue(4) + 0.5);
      const phaseD = H.prog(s.t, s.cue(5) - 0.3, s.cue(5) + 0.5);
      // A: en 2D el tornillo parece estar bien
      if (phaseB < 1) {
        ctx.save(); ctx.globalAlpha *= 1 - phaseB;
        drawXray(ctx, H, { cx: 760, cy: 510, r: 270, scale: 95, mortise: 1, screws: 1, label: 'Imagen plana (2D)' });
        const q = H.prog(s.t, s.cue(1), s.cue(1) + 0.8);
        ctx.globalAlpha *= q;
        ctx.font = H.font(34, 600); ctx.fillStyle = C.text; ctx.textAlign = 'left';
        ctx.fillText('En 2D, los tornillos parecen', 1200, 500);
        ctx.fillText('quedar fuera de la articulación.', 1200, 545);
        ctx.font = H.font(30, 500); ctx.fillStyle = C.amber;
        ctx.fillText('¿Y si uno la está cruzando?', 1200, 610);
        ctx.restore();
      }
      // B: despejar y barrer
      if (phaseB > 0 && phaseC < 1) {
        ctx.save(); ctx.globalAlpha *= phaseB * (1 - phaseC);
        const clear = H.prog(s.t, s.cue(3) + 0.8, s.cue(3) + 2.6);
        const sweep = H.prog(s.t, s.cue(3) + 3.0, s.cue(4) - 0.2, (x) => x);
        drawSweep(ctx, H, { cx: 760, cy: 520, clear, sweep });
        ctx.font = H.font(30, 600); ctx.textAlign = 'left';
        ctx.fillStyle = C.text; ctx.fillText('Cone-Beam Computed Tomography', 1250, 470);
        ctx.font = H.font(28, 400); ctx.fillStyle = C.muted; ctx.fillText('Tomografía de haz cónico con el arco en C', 1250, 512);
        ctx.font = H.font(28, 600); ctx.fillStyle = clear > 0.99 ? C.green : C.amber;
        ctx.fillText(clear > 0.99 ? 'Recorrido despejado' : 'Primero: despejar el recorrido', 1250, 600);
        ctx.restore();
      }
      // C: cortes en tres planos
      if (phaseC > 0 && phaseD < 1) {
        ctx.save(); ctx.globalAlpha *= phaseC * (1 - phaseD);
        const slice = H.lerp(0.1, 0.72, H.prog(s.t, s.cue(4) + 0.6, s.cue(5) - 0.6));
        drawMPR(ctx, H, { x: 260, y: 250, slice });
        if (slice > 0.66) {
          ctx.font = H.font(28, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
          ctx.fillText('Punta del tornillo dentro de la articulación', 960, 832);
        }
        ctx.restore();
      }
      // D: datos de Keil 2023
      if (phaseD > 0) {
        ctx.save(); ctx.globalAlpha *= phaseD;
        ctx.font = H.font(30, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
        ctx.fillText('Cirugías en las que el control 3D llevó a corregir algo en el mismo acto', 520, 330);
        bars(ctx, H, {
          x: 720, y: 380, width: 820, max: 45, t0: s.cue(5) + 0.4, t: s.t,
          rows: [
            { label: 'Todas', value: 19.1, text: '19,1 %' },
            { label: 'Tobillo', value: 22.3, text: '22,3 %', color: C.amber },
            { label: 'Calcáneo', value: 36.0, text: '36,0 %' },
          ],
          source: 'Keil et al., Eur J Trauma Emerg Surg 2023;49:373–381. Serie de 4721 pacientes.',
        });
        ctx.restore();
      }
    },

    cierre(ctx, s) {
      const { H } = s; const { C } = H;
      const steps = [
        { title: 'Mortaja', body: 'Gira el tobillo hasta que se abra el espacio claro' },
        { title: 'Despeje', body: 'Saca cables y soportes del recorrido del arco' },
        { title: 'Cortes 3D', body: 'Recorre los cortes y toca el tornillo que cruza la articulación' },
      ];
      steps.forEach((st, i) => {
        const a = H.prog(s.t, s.cue(i + 1), s.cue(i + 1) + 0.8);
        const x = 150 + i * 560, y = 360;
        ctx.save(); ctx.globalAlpha *= a;
        ctx.strokeStyle = 'rgba(63,208,232,0.6)'; ctx.lineWidth = 2;
        H.roundRect(x, y + 20 * (1 - a), 500, 330, 18); ctx.stroke();
        ctx.strokeStyle = C.cyan; ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(x + 70, y + 80, 36, 0, TAU); ctx.stroke();
        ctx.font = H.font(40, 700); ctx.fillStyle = C.cyan; ctx.textAlign = 'center'; ctx.fillText(String(i + 1), x + 70, y + 94);
        ctx.textAlign = 'left'; ctx.font = H.font(40, 600); ctx.fillStyle = C.text; ctx.fillText(st.title, x + 130, y + 95);
        ctx.font = H.font(30, 400); ctx.fillStyle = C.muted;
        H.wrapText(st.body, 420).forEach((l, k) => ctx.fillText(l, x + 40, y + 180 + k * 42));
        ctx.restore();
      });
      const e = H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
      ctx.save(); ctx.globalAlpha *= e;
      ctx.font = H.font(44, 600); ctx.fillStyle = C.text; ctx.textAlign = 'center';
      ctx.fillText('Nos vemos en el módulo 5', 960, 790);
      ctx.font = H.font(24, 400); ctx.fillStyle = C.muted;
      ctx.fillText('Versión preliminar con narración sintética', 960, 834);
      ctx.restore();
    },
  };
})();
