// Escenas del video provisional m5_v1 (Hombro, húmero y codo).
// Guion: docs/guiones/provisionales/guion_m5_v1_provisional.md
// Cada escena recibe ctx y s = { t, dur, cue(i), H }. Piezas comunes en lib.js (window.PV).
// Los esquemas son didácticos: muestran la relación entre el ángulo y la imagen, no una anatomía a escala.
(function () {
  const { TAU, deg, monitor, panel, mark, arrow, cover, closing, lines } = window.PV;
  const GRASHEY_DEG = 40; // dentro del rango de 35° a 45°

  // ---------- Radiografía esquemática del hombro (vista frontal) ----------
  // open: 0 = AP simple (cabeza sobre la glena), 1 = AP verdadera (interlínea abierta).
  // calcar: dibuja placa y tornillos; rot: rotación del brazo (-1 a 1) para la punta del tornillo del calcar.
  function shoulder(ctx, H, { cx, cy, r, open = 0, calcar = false, rot = 0, label }) {
    const sc = r / 2.5;
    const P = (x, y) => [cx + x * sc, cy + y * sc];
    const gx = -0.75, gw = H.lerp(0.5, 0.12, open);
    const gap = H.lerp(-0.45, 0.2, open);
    const hx = gx + gw + gap + 1.0, hy = -0.15;
    let tip = null;
    monitor(ctx, H, { cx, cy, r, label }, () => {
      ctx.globalCompositeOperation = 'lighter';
      ctx.fillStyle = 'rgba(150,160,168,0.42)';
      // Clavícula y acromion
      ctx.beginPath(); ctx.moveTo(...P(-3, -2.05)); ctx.quadraticCurveTo(...P(-1.2, -2.25), ...P(0.2, -1.95));
      ctx.lineTo(...P(0.25, -1.68)); ctx.quadraticCurveTo(...P(-1.2, -1.95), ...P(-3, -1.72)); ctx.closePath(); ctx.fill();
      ctx.beginPath(); ctx.moveTo(...P(gx - 1.2, -1.55)); ctx.quadraticCurveTo(...P(gx + 0.6, -1.9), ...P(hx + 0.55, -1.55));
      ctx.lineTo(...P(hx + 0.5, -1.3)); ctx.quadraticCurveTo(...P(gx + 0.6, -1.6), ...P(gx - 1.1, -1.25)); ctx.closePath(); ctx.fill();
      // Escápula y glena
      ctx.beginPath(); ctx.moveTo(...P(gx - 0.05, -0.95)); ctx.lineTo(...P(gx - 0.05, 0.55)); ctx.lineTo(...P(gx - 1.5, 2.9));
      ctx.lineTo(...P(gx - 2.4, 2.5)); ctx.lineTo(...P(gx - 1.3, -1.0)); ctx.closePath(); ctx.fill();
      ctx.beginPath(); ctx.ellipse(...P(gx, -0.2), gw * sc, 0.85 * sc, 0, 0, TAU); ctx.fill();
      // Húmero: cabeza y diáfisis
      ctx.beginPath(); ctx.arc(...P(hx, hy), sc, 0, TAU); ctx.fill();
      ctx.beginPath(); ctx.moveTo(...P(hx - 0.45, 0.55)); ctx.lineTo(...P(hx + 0.9, 0.35)); ctx.lineTo(...P(hx + 0.75, 3.2));
      ctx.lineTo(...P(hx - 0.1, 3.2)); ctx.closePath(); ctx.fill();
      ctx.globalCompositeOperation = 'source-over';
      // Interlínea abierta
      if (open > 0.97 && !calcar) {
        ctx.strokeStyle = H.C.green; ctx.lineWidth = 4;
        ctx.beginPath(); ctx.arc(...P(hx, hy), sc + 0.1 * sc, deg(145), deg(215)); ctx.stroke();
      }
      if (calcar) {
        // Placa lateral y tornillos hacia la cabeza
        ctx.fillStyle = 'rgba(240,248,255,0.92)';
        ctx.beginPath(); ctx.moveTo(...P(hx + 0.88, -0.85)); ctx.lineTo(...P(hx + 1.08, -0.8)); ctx.lineTo(...P(hx + 0.98, 2.6));
        ctx.lineTo(...P(hx + 0.8, 2.6)); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = 'rgba(240,248,255,0.95)'; ctx.lineWidth = 7; ctx.lineCap = 'round';
        const screw = (fromY, angle, d) => {
          const end = P(hx + d * Math.cos(deg(angle)), hy + d * Math.sin(deg(angle)));
          ctx.beginPath(); ctx.moveTo(...P(hx + 0.92, fromY)); ctx.lineTo(...end); ctx.stroke();
          return end;
        };
        screw(-0.55, 200, 0.72); screw(-0.2, 182, 0.74); screw(0.15, 168, 0.72);
        // Tornillo del calcar (inferior e interno): su punta proyectada depende de la rotación.
        const d = 1.1 * Math.cos((rot - 0.55) * 1.25);
        tip = { p: screw(0.95, 148, d), out: d > 1.0 };
        screw(1.6, 0, 0); screw(2.2, 0, 0);
      }
    });
    return { P, tip, hx, hy, sc };
  }

  // ---------- Hombro visto desde arriba (anterior hacia abajo) ----------
  function axialShoulder(ctx, H, { cx, cy, beamDeg }) {
    const { C } = H;
    ctx.save();
    ctx.fillStyle = 'rgba(214,226,236,0.10)'; ctx.strokeStyle = 'rgba(232,244,248,0.6)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.ellipse(cx, cy, 230, 150, 0, 0, TAU); ctx.fill(); ctx.stroke();
    ctx.beginPath(); ctx.arc(cx, cy - 115, 24, 0, TAU); ctx.fillStyle = 'rgba(214,226,236,0.3)'; ctx.fill(); ctx.stroke();
    // Escápula sobre la parrilla costal
    ctx.strokeStyle = 'rgba(232,244,248,0.9)'; ctx.lineWidth = 9; ctx.lineCap = 'round';
    const s0 = [cx + 80, cy - 160], s1 = [cx + 225, cy - 45];
    ctx.beginPath(); ctx.moveTo(...s0); ctx.lineTo(...s1); ctx.stroke();
    // Cabeza del húmero
    const head = [s1[0] + 40, s1[1] + 38];
    ctx.fillStyle = 'rgba(214,226,236,0.35)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.arc(...head, 44, 0, TAU); ctx.fill(); ctx.stroke();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.text; ctx.textAlign = 'center';
    ctx.fillText('Columna', cx, cy - 160);
    ctx.fillText('Escápula', cx + 110, cy - 190);
    ctx.fillText('Cabeza del húmero', head[0] + 40, head[1] + 78);
    ctx.fillStyle = C.muted; ctx.fillText('Adelante (pecho)', cx - 210, cy + 175);
    // Haz: atraviesa la articulación; a 0° es perpendicular al pecho
    const a = deg(beamDeg);
    const dir = [Math.sin(a), -Math.cos(a)];
    const j = [s1[0] + 8, s1[1] + 6];
    const tube = [j[0] - dir[0] * 270, j[1] - dir[1] * 270], det = [j[0] + dir[0] * 250, j[1] + dir[1] * 250];
    ctx.fillStyle = 'rgba(63,208,232,0.12)';
    const nx = -dir[1], ny = dir[0];
    ctx.beginPath(); ctx.moveTo(tube[0] + nx * 8, tube[1] + ny * 8); ctx.lineTo(det[0] + nx * 95, det[1] + ny * 95);
    ctx.lineTo(det[0] - nx * 95, det[1] - ny * 95); ctx.lineTo(tube[0] - nx * 8, tube[1] - ny * 8); ctx.closePath(); ctx.fill();
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 8;
    ctx.beginPath(); ctx.moveTo(det[0] + nx * 105, det[1] + ny * 105); ctx.lineTo(det[0] - nx * 105, det[1] - ny * 105); ctx.stroke();
    ctx.fillStyle = C.cyan; ctx.beginPath(); ctx.arc(...tube, 16, 0, TAU); ctx.fill();
    ctx.font = H.font(22, 600); ctx.fillText('Tubo', tube[0], tube[1] + 44);
    ctx.fillText('Detector', det[0] + dir[0] * 34, det[1] + dir[1] * 34 - 4);
    ctx.restore();
    const ok = Math.abs(beamDeg - GRASHEY_DEG) < 1.5;
    ctx.font = H.font(34, 600); ctx.fillStyle = ok ? C.green : C.text; ctx.textAlign = 'left';
    ctx.fillText(`Inclinación del haz: ${Math.round(beamDeg)}°`, 110, cy + 230);
    ctx.font = H.font(24, 500); ctx.fillStyle = ok ? C.green : C.muted;
    ctx.fillText(ok ? 'Haz paralelo a la superficie de la glena' : 'Haz de frente al pecho', 110, cy + 268);
  }

  // ---------- Torso de frente (escena del tórax) ----------
  function torso(ctx, H, { cx, cy, field, technique, scatter }) {
    const { C } = H;
    ctx.save();
    ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 3; ctx.fillStyle = 'rgba(214,226,236,0.07)';
    ctx.beginPath(); ctx.arc(cx, cy - 250, 70, 0, TAU); ctx.fill(); ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(cx - 40, cy - 182); ctx.lineTo(cx - 40, cy - 150); ctx.quadraticCurveTo(cx - 170, cy - 150, cx - 200, cy - 90);
    ctx.lineTo(cx - 230, cy + 200); ctx.lineTo(cx - 190, cy + 205); ctx.lineTo(cx - 165, cy - 10); ctx.lineTo(cx - 160, cy + 300);
    ctx.lineTo(cx + 160, cy + 300); ctx.lineTo(cx + 165, cy - 10);
    ctx.lineTo(cx + 260, cy + 130); ctx.lineTo(cx + 420, cy + 170); ctx.lineTo(cx + 425, cy + 130); ctx.lineTo(cx + 280, cy + 70);
    ctx.lineTo(cx + 200, cy - 90); ctx.quadraticCurveTo(cx + 170, cy - 150, cx + 40, cy - 150); ctx.lineTo(cx + 40, cy - 182);
    ctx.fill(); ctx.stroke();
    // Campo del haz: del antebrazo al hombro (sobre parte del tórax)
    const fx = H.lerp(cx + 360, cx + 165, field), fy = H.lerp(cy + 150, cy - 70, field);
    const fw = H.lerp(130, 230, field), fh = H.lerp(110, 210, field);
    ctx.fillStyle = 'rgba(63,208,232,0.16)'; ctx.strokeStyle = C.cyan; ctx.lineWidth = 3; ctx.setLineDash([10, 8]);
    ctx.beginPath(); ctx.rect(fx - fw / 2, fy - fh / 2, fw, fh); ctx.fill(); ctx.stroke(); ctx.setLineDash([]);
    ctx.font = H.font(22, 600); ctx.fillStyle = C.cyan; ctx.textAlign = 'center';
    ctx.fillText('Campo del haz', fx, fy - fh / 2 - 14);
    ctx.restore();
    // Medidor de técnica
    const mx = cx + 620, my = cy - 230, mh = 420;
    ctx.fillStyle = 'rgba(143,176,196,0.15)'; H.roundRect(mx, my, 54, mh, 10); ctx.fill();
    const lvl = H.lerp(0.28, 0.85, technique);
    ctx.fillStyle = technique > 0.5 ? C.amber : C.cyan;
    H.roundRect(mx, my + mh * (1 - lvl), 54, mh * lvl, 10); ctx.fill();
    ctx.font = H.font(26, 600); ctx.fillStyle = C.text; ctx.textAlign = 'center';
    ctx.fillText('Técnica', mx + 27, my - 52); ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.fillText('(kV y mA)', mx + 27, my - 22);
    // Dispersión hacia la cabeza de un integrante del equipo
    if (scatter > 0) {
      ctx.save(); ctx.globalAlpha *= scatter;
      const hx = cx + 560, hy = cy + 250;
      ctx.strokeStyle = C.red; ctx.lineWidth = 3; ctx.fillStyle = 'rgba(255,77,94,0.12)';
      ctx.beginPath(); ctx.arc(hx, hy, 52, 0, TAU); ctx.fill(); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(hx - 80, hy + 140); ctx.quadraticCurveTo(hx, hy + 60, hx + 80, hy + 140); ctx.stroke();
      ctx.font = H.font(22, 600); ctx.fillStyle = C.red; ctx.textAlign = 'center';
      ctx.fillText('Cara · ojos · tiroides', hx, hy - 70);
      for (let i = 0; i < 4; i++) {
        const k = (scatter * 2 + i * 0.25) % 1;
        const a0 = [cx + 230 + 40 * i, cy - 20 + 30 * i];
        const a1 = [H.lerp(a0[0], hx - 60, k), H.lerp(a0[1], hy - 10, k)];
        arrow(ctx, a0, a1, 'rgba(255,77,94,0.75)', 3, 12);
      }
      ctx.restore();
    }
  }

  // ---------- Codo ----------
  function elbowCollision(ctx, H, { x, y, rotDeg, hit }) {
    const { C } = H;
    panel(ctx, H, { x, y, w: 760, h: 500, title: 'Girar el arco 90°' });
    const cx = x + 380, cy = y + 300;
    // Mesa auxiliar y su soporte (vista desde los pies del paciente)
    ctx.fillStyle = 'rgba(143,176,196,0.35)'; ctx.fillRect(cx - 40, cy + 8, 330, 16);
    ctx.fillRect(cx + 150, cy + 24, 18, 190);
    ctx.font = H.font(20, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Mesa auxiliar', cx + 140, cy - 12);
    ctx.fillText('Soporte', cx + 225, cy + 150);
    ctx.fillStyle = 'rgba(214,226,236,0.6)'; ctx.beginPath(); ctx.ellipse(cx, cy - 6, 34, 18, 0, 0, TAU); ctx.fill();
    ctx.fillText('Codo', cx - 70, cy - 20);
    // Arco en C girando alrededor del codo
    const a = deg(rotDeg);
    ctx.save(); ctx.translate(cx, cy); ctx.rotate(-a);
    ctx.strokeStyle = hit ? C.red : C.cyan; ctx.lineWidth = 14; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.arc(0, 0, 200, deg(-90), deg(90), true); ctx.stroke();
    ctx.fillStyle = hit ? C.red : C.cyan;
    H.roundRect(-60, -222, 120, 40, 8); ctx.fill();
    H.roundRect(-40, 176, 80, 50, 8); ctx.fill();
    ctx.restore();
    if (hit) {
      ctx.save();
      ctx.strokeStyle = C.red; ctx.lineWidth = 4;
      ctx.beginPath(); ctx.arc(cx + 160, cy + 150, 46, 0, TAU); ctx.stroke();
      ctx.font = H.font(26, 600); ctx.fillStyle = C.red; ctx.textAlign = 'left';
      ctx.fillText('Choque y campo contaminado', x + 30, y + 76);
      ctx.restore();
    }
    ctx.font = H.font(24, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'right';
    ctx.fillText(`Giro: ${Math.round(rotDeg)}°`, x + 740, y + 480);
  }

  function elbowFlex(ctx, H, { x, y, flex, shot }) {
    const { C } = H;
    panel(ctx, H, { x, y, w: 760, h: 500, title: 'Flexionar el codo (vista desde arriba)' });
    const ex = x + 330, ey = y + 360;
    ctx.fillStyle = 'rgba(143,176,196,0.18)'; H.roundRect(x + 40, y + 60, 680, 380, 12); ctx.fill();
    ctx.font = H.font(20, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left'; ctx.fillText('Mesa auxiliar', x + 56, y + 428);
    // Brazo sobre la mesa, el antebrazo gira en el plano de la mesa hasta 90°
    ctx.strokeStyle = 'rgba(232,244,248,0.85)'; ctx.lineWidth = 34; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(x + 60, ey); ctx.lineTo(ex, ey); ctx.stroke();
    const a = deg(90 * flex);
    const hand = [ex + 230 * Math.cos(-a), ey + 230 * Math.sin(-a)];
    ctx.lineWidth = 28; ctx.beginPath(); ctx.moveTo(ex, ey); ctx.lineTo(...hand); ctx.stroke();
    ctx.fillStyle = C.amber; ctx.beginPath(); ctx.arc(hand[0], hand[1], 12, 0, TAU); ctx.fill();
    ctx.font = H.font(20, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'left';
    ctx.fillText('Pulgar al techo', hand[0] + 22, hand[1] + 8);
    // Haz vertical sobre el codo (de arriba hacia abajo)
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 3; ctx.setLineDash([8, 6]);
    ctx.beginPath(); ctx.arc(ex, ey, 80, 0, TAU); ctx.stroke(); ctx.setLineDash([]);
    if (shot > 0) { ctx.fillStyle = `rgba(63,208,232,${0.25 * shot})`; ctx.beginPath(); ctx.arc(ex, ey, 80, 0, TAU); ctx.fill(); }
    ctx.font = H.font(22, 600); ctx.fillStyle = C.cyan; ctx.textAlign = 'right';
    ctx.fillText('Haz vertical: el arco no se mueve', x + 740, y + 480);
    ctx.font = H.font(24, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
    ctx.fillText(`Flexión: ${Math.round(90 * flex)}°`, x + 40, y + 480);
  }

  window.SCENES = {
    portada(ctx, s) {
      cover(ctx, s, { kicker: 'Módulo 5  ·  Video 1', title: 'Hombro y codo', subtitle: 'Húmero proximal, vista de Grashey y lateral de codo' }, (c, p) => {
        shoulder(c, s.H, { cx: 1450, cy: 540, r: 250, open: p, label: p > 0.98 ? 'AP verdadera' : 'Monitor' });
      });
    },

    torax(ctx, s) {
      const { H } = s;
      const field = H.prog(s.t, s.cue(2), s.cue(2) + 1.6);
      const technique = H.prog(s.t, s.cue(3) + 0.4, s.cue(3) + 2.4);
      const scatter = H.prog(s.t, s.cue(4), s.cue(4) + 1.0) * (0.6 + 0.4 * ((s.t * 0.5) % 1));
      torso(ctx, H, { cx: 640, cy: 540, field, technique, scatter: s.t > s.cue(4) ? Math.max(0.05, scatter) : 0 });
    },

    grashey(ctx, s) {
      const { H } = s; const { C } = H;
      const rot = H.prog(s.t, s.cue(3) + 0.5, s.cue(3) + 4.5);
      const yView = H.prog(s.t, s.cue(5) - 0.2, s.cue(5) + 0.8);
      const beamDeg = GRASHEY_DEG * rot;
      if (yView < 1) {
        ctx.save(); ctx.globalAlpha *= 1 - yView;
        axialShoulder(ctx, H, { cx: 560, cy: 560, beamDeg });
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 1);
        ctx.strokeStyle = C.amber; ctx.lineWidth = 2; ctx.setLineDash([8, 6]);
        ctx.beginPath(); ctx.moveTo(560 + 40, 560 - 160 + 32); ctx.lineTo(560 + 300, 560 - 160 + 32); ctx.stroke(); ctx.setLineDash([]);
        ctx.font = H.font(22, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'left';
        ctx.fillText('35°–45°', 560 + 250, 560 - 140);
        ctx.restore();
        ctx.restore();
      }
      if (yView > 0) {
        ctx.save(); ctx.globalAlpha *= yView;
        panel(ctx, H, { x: 190, y: 250, w: 700, h: 600, title: 'Vista en Y de la escápula' });
        const cx = 540, cy = 560;
        ctx.strokeStyle = 'rgba(214,226,236,0.75)'; ctx.lineWidth = 16; ctx.lineCap = 'round';
        ctx.beginPath(); ctx.moveTo(cx, cy); ctx.lineTo(cx, cy + 230); ctx.moveTo(cx, cy); ctx.lineTo(cx - 150, cy - 190);
        ctx.moveTo(cx, cy); ctx.lineTo(cx + 140, cy - 200); ctx.stroke();
        ctx.fillStyle = 'rgba(214,226,236,0.3)'; ctx.beginPath(); ctx.arc(cx, cy - 5, 90, 0, TAU); ctx.fill();
        ctx.font = H.font(22, 500); ctx.fillStyle = C.text; ctx.textAlign = 'center';
        ctx.fillText('Coracoides', cx - 190, cy - 210); ctx.fillText('Acromion', cx + 180, cy - 220); ctx.fillText('Cuerpo de la escápula', cx, cy + 270);
        ctx.fillStyle = C.green; ctx.fillText('Cabeza centrada en la Y', cx + 210, cy + 10);
        ctx.restore();
      }
      shoulder(ctx, H, { cx: 1380, cy: 520, r: 270, open: rot, label: rot > 0.98 ? 'Monitor: AP verdadera (Grashey)' : 'Monitor: AP simple' });
      if (s.t > s.cue(2) && rot < 0.2) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(2), s.cue(2) + 0.8) * (1 - rot * 5);
        ctx.font = H.font(26, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
        ctx.fillText('La cabeza del húmero se monta sobre la glena', 1380, 862);
        ctx.restore();
      }
      if (rot > 0.98 && yView < 1) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
        ctx.font = H.font(26, 600); ctx.fillStyle = C.green; ctx.textAlign = 'center';
        ctx.fillText('Interlínea abierta: franja oscura y limpia', 1380, 862);
        ctx.restore();
      }
    },

    calcar(ctx, s) {
      const { H } = s; const { C } = H;
      // Frase 3: barrido de rotación; frase 4: se detiene donde la punta asoma.
      const sweep = H.prog(s.t, s.cue(2) + 0.6, s.cue(3) - 0.3, (x) => x);
      // 0 -> interna (-0,9) -> 0 -> externa (+0,9); después vuelve a 0,55, donde la punta asoma.
      let rot = -0.9 * Math.sin(2 * Math.PI * 0.75 * sweep);
      if (s.t >= s.cue(3) - 0.3) rot = H.lerp(0.9, 0.55, H.prog(s.t, s.cue(3) - 0.3, s.cue(3) + 0.8));
      const res = shoulder(ctx, H, { cx: 760, cy: 520, r: 300, open: 1, calcar: true, rot, label: 'Monitor' });
      // Indicador de rotación
      const gx = 1260, gy = 380, gw = 480;
      ctx.font = H.font(28, 600); ctx.fillStyle = C.text; ctx.textAlign = 'left';
      ctx.fillText('Rotación del brazo', gx, gy - 30);
      ctx.fillStyle = 'rgba(143,176,196,0.25)'; H.roundRect(gx, gy, gw, 10, 5); ctx.fill();
      ctx.fillStyle = C.cyan; ctx.beginPath(); ctx.arc(gx + gw * (rot + 1) / 2, gy + 5, 16, 0, TAU); ctx.fill();
      ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left'; ctx.fillText('Interna', gx, gy + 46);
      ctx.textAlign = 'right'; ctx.fillText('Externa', gx + gw, gy + 46);
      // Mensajes
      const a1 = H.prog(s.t, s.cue(0) + 1, s.cue(0) + 2);
      ctx.save(); ctx.globalAlpha *= a1 * (1 - H.prog(s.t, s.cue(1), s.cue(1) + 0.5));
      lines(ctx, H, ['Tornillo del calcar:', 'inferior e interno,', 'sostiene la cabeza'], gx, 540, { size: 32, color: C.text });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 0.6) * (1 - H.prog(s.t, s.cue(2), s.cue(2) + 0.5));
      lines(ctx, H, ['En esta imagen parece', 'dentro del hueso...'], gx, 540, { size: 32, color: C.text });
      lines(ctx, H, ['Una sola imagen puede engañar'], gx, 650, { size: 30, weight: 600, color: C.amber });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(2), s.cue(2) + 0.6) * (1 - H.prog(s.t, s.cue(3), s.cue(3) + 0.5));
      lines(ctx, H, ['Disparos cortos mientras', 'se rota el brazo'], gx, 540, { size: 32, color: C.text });
      ctx.restore();
      if (res.tip && res.tip.out) {
        const st = s.t >= s.cue(3) + 0.8;
        ctx.save();
        ctx.strokeStyle = C.amber; ctx.lineWidth = 4;
        ctx.beginPath(); ctx.arc(...res.tip.p, 30, 0, TAU); ctx.stroke();
        if (st) {
          ctx.globalAlpha *= H.prog(s.t, s.cue(3) + 0.8, s.cue(3) + 1.5);
          lines(ctx, H, ['La punta asoma fuera', 'de la cabeza: detenerse', 'y avisar al cirujano'], gx, 540, { size: 32, weight: 600, color: C.amber });
        }
        ctx.restore();
      }
    },

    codo(ctx, s) {
      const { H } = s; const { C } = H;
      const rotDeg = 90 * H.prog(s.t, s.cue(1) + 0.6, s.cue(1) + 3.5);
      const hit = rotDeg > 52;
      const shown = hit ? 52 : rotDeg;
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(0), s.cue(0) + 0.8);
      elbowCollision(ctx, H, { x: 140, y: 250, rotDeg: shown, hit });
      ctx.restore();
      mark(ctx, H, 860, 292, false, 30, hit ? 1 : 0);
      const flex = H.prog(s.t, s.cue(2) + 1.0, s.cue(2) + 4.0);
      const shot = s.t > s.cue(3) ? Math.max(0, 1 - (s.t - s.cue(3)) / 1.2) : 0;
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(2), s.cue(2) + 0.8);
      elbowFlex(ctx, H, { x: 1020, y: 250, flex, shot });
      ctx.restore();
      mark(ctx, H, 1740, 292, true, 30, H.prog(s.t, s.cue(3), s.cue(3) + 0.6));
      if (s.t > s.cue(4)) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
        ctx.fillStyle = 'rgba(3,10,20,0.9)'; ctx.strokeStyle = C.amber; ctx.lineWidth = 2;
        H.roundRect(410, 770, 1100, 80, 14); ctx.fill(); ctx.stroke();
        ctx.font = H.font(28, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
        ctx.fillText('Si el codo no se puede flexionar: primero retirar la mesa, después rotar el arco', 960, 820);
        ctx.restore();
      }
    },

    cierre(ctx, s) {
      closing(ctx, s, {
        steps: [
          { title: 'Grashey', body: 'Angula el arco hasta abrir la interlínea del hombro' },
          { title: 'Calcar', body: 'Rota el húmero y toca el tornillo que asoma' },
          { title: 'Codo', body: 'Toma la lateral sin chocar con la mesa' },
        ],
        firstCue: 1, farewell: 'Nos vemos en el segundo video', farewellCue: 4,
      });
    },
  };
})();
