// Escenas del video provisional m5_v2 (Radio distal, escafoides y mini arco en C).
// Guion: docs/guiones/provisionales/guion_m5_v2_provisional.md
// Cada escena recibe ctx y s = { t, dur, cue(i), H }. Piezas comunes en lib.js (window.PV).
// Los esquemas son didácticos: muestran la relación entre el ángulo y la imagen, no una anatomía a escala.
(function () {
  const { TAU, deg, monitor, panel, mark, bars, source, lines, cover, closing } = window.PV;
  const TILT = 11; // inclinación natural de la superficie articular del radio en la lateral (grados)

  // ---------- Corte sagital del radio distal (volar a la izquierda, distal arriba) ----------
  function sagittal(ctx, H, { cx, cy, beamDeg, screwTip }) {
    const { C } = H;
    const sl = Math.tan(deg(TILT));
    const yAt = (x) => cy - 160 + (x - (cx + 100)) * -sl; // superficie articular: el borde volar queda más bajo
    ctx.save();
    // Semilunar
    ctx.fillStyle = 'rgba(214,226,236,0.18)'; ctx.strokeStyle = 'rgba(232,244,248,0.6)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.ellipse(cx, cy - 235, 100, 55, deg(-TILT), 0, TAU); ctx.fill(); ctx.stroke();
    // Radio
    ctx.fillStyle = 'rgba(214,226,236,0.25)';
    ctx.beginPath(); ctx.moveTo(cx - 80, cy + 260); ctx.lineTo(cx - 95, yAt(cx - 95) + 6); ctx.lineTo(cx + 100, yAt(cx + 100));
    ctx.lineTo(cx + 85, cy + 260); ctx.closePath(); ctx.fill(); ctx.stroke();
    ctx.strokeStyle = 'rgba(232,244,248,0.95)'; ctx.lineWidth = 4;
    ctx.beginPath(); ctx.moveTo(cx - 95, yAt(cx - 95) + 6); ctx.lineTo(cx + 100, yAt(cx + 100)); ctx.stroke();
    // Placa volar y tornillos
    ctx.fillStyle = 'rgba(240,248,255,0.92)';
    ctx.beginPath(); ctx.moveTo(cx - 104, cy + 230); ctx.lineTo(cx - 92, cy + 230); ctx.lineTo(cx - 98, cy - 90); ctx.lineTo(cx - 112, cy - 90); ctx.closePath(); ctx.fill();
    ctx.strokeStyle = 'rgba(240,248,255,0.95)'; ctx.lineWidth = 7; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(cx - 100, cy - 40); ctx.lineTo(cx + 60, cy - 90); ctx.stroke();
    const tip = [cx + 30, yAt(cx + 30) - (screwTip ? 10 : -18)];
    ctx.beginPath(); ctx.moveTo(cx - 102, cy - 80); ctx.lineTo(...tip); ctx.stroke();
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Volar', cx - 160, cy + 230); ctx.fillText('Dorsal', cx + 165, cy + 230);
    ctx.fillText('Semilunar', cx, cy - 300);
    ctx.fillStyle = C.text; ctx.fillText('Radio', cx, cy + 150);
    // Rayos: horizontales a 0°; inclinados, paralelos a la superficie articular
    const a = deg(beamDeg);
    ctx.strokeStyle = 'rgba(63,208,232,0.55)'; ctx.lineWidth = 2; ctx.setLineDash([10, 8]);
    for (let k = -2; k <= 2; k++) {
      const y0 = yAt(cx) + k * 26;
      ctx.beginPath(); ctx.moveTo(cx - 260, y0 + 260 * Math.tan(a)); ctx.lineTo(cx + 260, y0 - 260 * Math.tan(a)); ctx.stroke();
    }
    ctx.setLineDash([]);
    ctx.restore();
    return tip;
  }

  // Imagen PA del radio distal: con el haz recto, los bordes dorsal y volar se separan en dos líneas.
  function paImage(ctx, H, { cx, cy, r, tilt01, label }) {

    const sep = (1 - tilt01) * 46;
    const jy = cy - 30;
    let tipY = 0;
    monitor(ctx, H, { cx, cy, r, label }, () => {
      ctx.globalCompositeOperation = 'lighter';
      ctx.fillStyle = 'rgba(150,160,168,0.45)';
      ctx.beginPath(); ctx.moveTo(cx - 180, cy + 300); ctx.lineTo(cx - 200, jy + sep / 2); ctx.lineTo(cx + 140, jy + sep / 2 - 30);
      ctx.lineTo(cx + 90, cy + 300); ctx.closePath(); ctx.fill();
      ctx.fillStyle = 'rgba(150,160,168,0.3)';
      ctx.fillRect(cx - 200, jy - sep / 2 - 26, 340, 26 + sep);
      ctx.fillStyle = 'rgba(150,160,168,0.4)';
      ctx.beginPath(); ctx.ellipse(cx - 70, jy - 110, 90, 58, 0, 0, TAU); ctx.fill();
      ctx.beginPath(); ctx.ellipse(cx + 90, jy - 100, 70, 55, 0, 0, TAU); ctx.fill();
      ctx.globalCompositeOperation = 'source-over';
      ctx.strokeStyle = 'rgba(240,244,248,0.8)'; ctx.lineWidth = 3;
      ctx.beginPath(); ctx.moveTo(cx - 200, jy - sep / 2); ctx.lineTo(cx + 140, jy - sep / 2 - 30); ctx.stroke();
      if (sep > 2) { ctx.beginPath(); ctx.moveTo(cx - 200, jy + sep / 2); ctx.lineTo(cx + 140, jy + sep / 2 - 30); ctx.stroke(); }
      // Tornillo con la punta 2 mm dentro de la articulación
      tipY = jy - 14 - 8;
      ctx.strokeStyle = 'rgba(250,252,255,0.95)'; ctx.lineWidth = 9; ctx.lineCap = 'round';
      ctx.beginPath(); ctx.moveTo(cx - 40, cy + 170); ctx.lineTo(cx - 10, tipY); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(cx + 60, cy + 170); ctx.lineTo(cx + 60, jy + 30); ctx.stroke();
    });
    return [cx - 10, tipY];
  }

  // ---------- Corte axial del radio y el cúbito distales (dorsal arriba, radial a la izquierda) ----------
  function axial(ctx, H, { cx, cy, druj = 0, dorsal = 0, beam = null }) {
    const { C } = H;
    ctx.save();
    ctx.fillStyle = 'rgba(214,226,236,0.22)'; ctx.strokeStyle = 'rgba(232,244,248,0.8)'; ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(cx - 190, cy - 40); ctx.quadraticCurveTo(cx - 180, cy - 95, cx - 80, cy - 100);
    ctx.quadraticCurveTo(cx - 40, cy - 102, cx - 25, cy - 138); ctx.quadraticCurveTo(cx - 10, cy - 104, cx + 20, cy - 100);
    ctx.lineTo(cx + 150, cy - 85); ctx.quadraticCurveTo(cx + 185, cy - 75, cx + 175, cy - 40);
    ctx.quadraticCurveTo(cx + 140, cy, cx + 178, cy + 45);
    ctx.quadraticCurveTo(cx + 170, cy + 100, cx + 80, cy + 100); ctx.lineTo(cx - 140, cy + 100);
    ctx.quadraticCurveTo(cx - 200, cy + 90, cx - 190, cy - 40); ctx.closePath(); ctx.fill(); ctx.stroke();
    // Cúbito
    ctx.beginPath(); ctx.arc(cx + 250, cy, 68, 0, TAU); ctx.fill(); ctx.stroke();
    // Tendones dorsales; el EPL junto al tubérculo de Lister
    for (const [x, y, r] of [[cx - 130, cy - 118, 12], [cx - 90, cy - 120, 12], [cx + 90, cy - 104, 11], [cx + 125, cy - 100, 11]]) {
      ctx.fillStyle = 'rgba(245,176,65,0.25)'; ctx.beginPath(); ctx.arc(x, y, r, 0, TAU); ctx.fill();
    }
    ctx.fillStyle = 'rgba(245,176,65,0.75)'; ctx.beginPath(); ctx.arc(cx + 28, cy - 122, 15, 0, TAU); ctx.fill();
    // Placa volar y tornillos
    ctx.fillStyle = 'rgba(240,248,255,0.92)'; ctx.fillRect(cx - 150, cy + 100, 290, 12);
    ctx.strokeStyle = 'rgba(240,248,255,0.95)'; ctx.lineWidth = 7; ctx.lineCap = 'round';
    for (const x of [cx - 110, cx - 40]) { ctx.beginPath(); ctx.moveTo(x, cy + 100); ctx.lineTo(x + 4, cy - 70); ctx.stroke(); }
    ctx.beginPath(); ctx.moveTo(cx + 30, cy + 100); ctx.lineTo(cx + 30, cy - 105 - 10 * dorsal); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(cx + 105, cy + 100); ctx.lineTo(cx + 150 + 45 * druj, cy - 10); ctx.stroke();
    ctx.font = H.font(22, 500); ctx.textAlign = 'center';
    ctx.fillStyle = C.text; ctx.fillText('Radio', cx - 90, cy + 30); ctx.fillText('Cúbito', cx + 250, cy + 8);
    ctx.fillStyle = C.amber; ctx.fillText('EPL', cx + 28, cy - 152);
    ctx.fillStyle = C.muted; ctx.fillText('Lister', cx - 60, cy - 150);
    ctx.fillText('Dorsal', cx - 300, cy - 100); ctx.fillText('Volar', cx - 300, cy + 110);
    if (druj > 0.95) { ctx.strokeStyle = C.red; ctx.lineWidth = 4; ctx.beginPath(); ctx.arc(cx + 195, cy - 10, 30, 0, TAU); ctx.stroke(); }
    if (dorsal > 0.95) { ctx.strokeStyle = C.amber; ctx.lineWidth = 4; ctx.beginPath(); ctx.arc(cx + 30, cy - 116, 30, 0, TAU); ctx.stroke(); }
    if (beam) {
      ctx.save(); ctx.globalAlpha *= beam.a;
      const a = deg(beam.deg), dir = [Math.cos(a), Math.sin(a)], nx = -dir[1], ny = dir[0];
      const c0 = [cx + 195, cy - 10];
      ctx.strokeStyle = 'rgba(63,208,232,0.6)'; ctx.lineWidth = 2; ctx.setLineDash([10, 8]);
      for (let k = -3; k <= 3; k++) {
        const o = [c0[0] + nx * k * 22, c0[1] + ny * k * 22];
        ctx.beginPath(); ctx.moveTo(o[0] - dir[0] * 300, o[1] - dir[1] * 300); ctx.lineTo(o[0] + dir[0] * 240, o[1] + dir[1] * 240); ctx.stroke();
      }
      ctx.setLineDash([]);
      ctx.restore();
    }
    ctx.restore();
  }

  // ---------- Mano en PA (escafoides) ----------
  function hand(ctx, H, { cx, cy, dev, tilt, colli }) {
    const { C } = H;
    ctx.save();
    ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 3; ctx.fillStyle = 'rgba(214,226,236,0.18)';
    // Radio y cúbito
    ctx.beginPath(); ctx.moveTo(cx - 150, cy + 300); ctx.lineTo(cx - 160, cy + 40); ctx.lineTo(cx + 10, cy + 30); ctx.lineTo(cx - 20, cy + 300); ctx.closePath(); ctx.fill(); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(cx + 40, cy + 300); ctx.lineTo(cx + 40, cy + 60); ctx.quadraticCurveTo(cx + 80, cy + 30, cx + 110, cy + 60); ctx.lineTo(cx + 100, cy + 300); ctx.closePath(); ctx.fill(); ctx.stroke();
    // Mano: gira hacia el cúbito
    ctx.translate(cx - 20, cy + 20); ctx.rotate(deg(22 * dev));
    ctx.fillStyle = 'rgba(214,226,236,0.2)';
    for (const [x, y, rx, ry] of [[40, -50, 40, 32], [110, -40, 34, 30], [0, -120, 36, 30], [70, -125, 36, 30], [130, -110, 30, 28]]) {
      ctx.beginPath(); ctx.ellipse(x, y, rx, ry, 0, 0, TAU); ctx.fill(); ctx.stroke();
    }
    ctx.lineWidth = 12; ctx.lineCap = 'round'; ctx.strokeStyle = 'rgba(214,226,236,0.45)';
    for (const [x0, x1] of [[-10, -40], [40, 40], [85, 100], [125, 150], [160, 200]]) {
      ctx.beginPath(); ctx.moveTo(x0, -150); ctx.lineTo(x1, -330); ctx.stroke();
    }
    ctx.beginPath(); ctx.moveTo(-70, -90); ctx.lineTo(-170, -230); ctx.stroke();
    // Escafoides: se alarga con la desviación y la inclinación
    const L = 34 + 22 * dev + 26 * tilt;
    ctx.fillStyle = 'rgba(245,176,65,0.55)'; ctx.strokeStyle = C.amber; ctx.lineWidth = 3;
    ctx.beginPath(); ctx.ellipse(-50, -60, L, 24, deg(-55 - 10 * dev), 0, TAU); ctx.fill(); ctx.stroke();
    ctx.restore();
    ctx.font = H.font(24, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'right';
    ctx.fillText('Escafoides', cx - 140, cy - 60);
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Pulgar', cx - 270, cy - 230); ctx.fillText('Meñique', cx + 300, cy - 260);
    if (colli > 0) {
      const w = H.lerp(760, 220, colli), h = H.lerp(640, 200, colli);
      const ox = cx - 70, oy = cy - 40;
      ctx.strokeStyle = C.cyan; ctx.lineWidth = 3; ctx.setLineDash([12, 8]);
      ctx.strokeRect(ox - w / 2, oy - h / 2, w, h); ctx.setLineDash([]);
    }
  }

  // ---------- Mini arco en C ----------
  function miniSetup(ctx, H, { cx, cy, a }) {
    const { C } = H;
    ctx.save(); ctx.globalAlpha *= a;
    // Columna y C pequeña: tubo arriba, detector abajo como apoyo
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 14; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.arc(cx - 120, cy - 40, 170, deg(-70), deg(70), true); ctx.stroke();
    ctx.fillStyle = C.cyan;
    H.roundRect(cx - 110, cy - 225, 120, 46, 8); ctx.fill();
    H.roundRect(cx - 170, cy + 120, 260, 30, 8); ctx.fill();
    ctx.font = H.font(22, 600); ctx.fillStyle = '#04121f'; ctx.textAlign = 'center';
    ctx.fillText('Tubo', cx - 50, cy - 195); ctx.fillText('Detector', cx - 40, cy + 143);
    // Haz
    ctx.fillStyle = 'rgba(63,208,232,0.12)';
    ctx.beginPath(); ctx.moveTo(cx - 60, cy - 178); ctx.lineTo(cx - 40, cy - 178); ctx.lineTo(cx + 40, cy + 118); ctx.lineTo(cx - 140, cy + 118); ctx.closePath(); ctx.fill();
    // Mano del paciente sobre el detector
    ctx.fillStyle = 'rgba(214,226,236,0.55)';
    ctx.beginPath(); ctx.ellipse(cx - 50, cy + 100, 110, 20, 0, 0, TAU); ctx.fill();
    ctx.restore();
  }

  window.SCENES = {
    portada(ctx, s) {
      cover(ctx, s, { kicker: 'Módulo 5  ·  Video 2', title: 'Muñeca y mano', subtitle: 'Radio distal, escafoides y mini arco en C' }, (c, p) => {
        paImage(c, s.H, { cx: 1450, cy: 540, r: 250, tilt01: p, label: p > 0.98 ? 'PA inclinada' : 'Monitor' });
      });
    },

    articular(ctx, s) {
      const { H } = s; const { C } = H;
      const tilt = H.prog(s.t, s.cue(4) + 0.4, s.cue(4) + 3.4);
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 1);
      sagittal(ctx, H, { cx: 600, cy: 610, beamDeg: TILT * tilt, screwTip: true });
      ctx.font = H.font(32, 600); ctx.fillStyle = tilt > 0.98 ? C.green : C.text; ctx.textAlign = 'left';
      ctx.fillText(`Inclinación del haz: ${Math.round(TILT * tilt)}°`, 140, 300);
      ctx.restore();
      const tip = paImage(ctx, H, { cx: 1380, cy: 510, r: 270, tilt01: tilt, label: tilt > 0.98 ? 'Monitor: PA inclinada ~11°' : 'Monitor: PA recta' });
      if (s.t > s.cue(3) && tilt < 0.3) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(3), s.cue(3) + 0.8) * (1 - tilt / 0.3);
        ctx.font = H.font(26, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
        ctx.fillText('Dos bordes: la punta se esconde entre ellos', 1380, 846);
        ctx.restore();
      }
      if (tilt > 0.98) {
        ctx.strokeStyle = C.amber; ctx.lineWidth = 4; ctx.beginPath(); ctx.arc(...tip, 30, 0, TAU); ctx.stroke();
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(5), s.cue(5) + 0.8);
        ctx.font = H.font(26, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'center';
        ctx.fillText('Una sola línea: la punta que la cruza se ve', 1380, 846);
        ctx.restore();
      }
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
      ctx.font = H.font(26, 600); ctx.textAlign = 'left'; ctx.fillStyle = C.cyan;
      ctx.fillText('PA inclinada ~11°  ·  Lateral inclinada ~22°', 140, 250);
      ctx.restore();
    },

    dorsal(ctx, s) {
      const { H } = s; const { C } = H;
      const phaseB = H.prog(s.t, s.cue(2) - 0.3, s.cue(2) + 0.5);
      const druj = H.prog(s.t, s.cue(0) + 1.5, s.cue(0) + 3);
      const dorsal = H.prog(s.t, s.cue(3) + 0.5, s.cue(3) + 2.5);
      axial(ctx, H, { cx: 560, cy: 560, druj: druj * (1 - phaseB) + 0, dorsal, beam: { deg: -45, a: H.prog(s.t, s.cue(1), s.cue(1) + 0.8) * (1 - phaseB) } });
      ctx.font = H.font(24, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
      ctx.fillText('Corte transversal de la muñeca', 560, 790);
      // A: DRUJ
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 0.8) * (1 - phaseB);
      lines(ctx, H, ['Oblicua a 45°:', 'la articulación radiocubital', 'distal se ve de perfil'], 1150, 420, { size: 34, color: C.text });
      lines(ctx, H, ['Tornillo dentro: bloquea el giro', 'del antebrazo'], 1150, 600, { size: 30, weight: 600, color: C.red });
      ctx.restore();
      // B: lateral frente a tangencial dorsal
      if (phaseB > 0) {
        ctx.save(); ctx.globalAlpha *= phaseB;
        const showLat = H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
        panel(ctx, H, { x: 1020, y: 250, w: 380, h: 500, title: 'Tangencial dorsal' });
        // El dorso del radio de perfil, como en el corte: la punta sobresale
        ctx.save(); ctx.translate(1210, 560); ctx.scale(0.5, 0.5); ctx.translate(-560, -560);
        axial(ctx, H, { cx: 560, cy: 560, dorsal });
        ctx.restore();
        lines(ctx, H, ['Mira el dorso de punta:', 'la punta sobresale'], 1045, 700, { size: 24, color: C.text });
        ctx.globalAlpha *= showLat;
        panel(ctx, H, { x: 1430, y: 250, w: 380, h: 500, title: 'Lateral' });
        // Proyección lateral: la sombra del hueso llega hasta el tubérculo de Lister
        ctx.fillStyle = 'rgba(170,180,188,0.55)';
        ctx.beginPath(); ctx.moveTo(1520, 690); ctx.lineTo(1520, 420); ctx.quadraticCurveTo(1560, 370, 1640, 360); ctx.lineTo(1700, 380); ctx.lineTo(1720, 690); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = 'rgba(250,252,255,0.95)'; ctx.lineWidth = 7; ctx.lineCap = 'round';
        ctx.beginPath(); ctx.moveTo(1560, 640); ctx.lineTo(1630, 400); ctx.stroke();
        lines(ctx, H, ['La punta queda dentro', 'de la sombra del hueso'], 1455, 700, { size: 24, color: C.text });
        ctx.restore();
        mark(ctx, H, 1370, 290, true, 24, showLat);
        mark(ctx, H, 1780, 290, false, 24, showLat);
      }
    },

    escafoides(ctx, s) {
      const { H } = s; const { C } = H;
      const dev = H.prog(s.t, s.cue(1) + 0.5, s.cue(1) + 3);
      const tilt = H.prog(s.t, s.cue(2) + 0.8, s.cue(2) + 3.5);
      const colli = H.prog(s.t, s.cue(3) + 0.3, s.cue(3) + 2);
      hand(ctx, H, { cx: 640, cy: 560, dev, tilt, colli });
      const items = [
        { n: '1', title: 'Desviación cubital', body: 'La muñeca hacia el meñique', a: H.prog(s.t, s.cue(1), s.cue(1) + 0.8) },
        { n: '2', title: 'Inclinación de 15° a 30°', body: 'Extender la muñeca o angular el haz hacia el codo', a: H.prog(s.t, s.cue(2), s.cue(2) + 0.8) },
        { n: '3', title: 'Colimar', body: 'Cerrar el campo sobre el escafoides', a: H.prog(s.t, s.cue(3), s.cue(3) + 0.8) },
      ];
      items.forEach((it, i) => {
        const y = 330 + i * 160;
        ctx.save(); ctx.globalAlpha *= it.a;
        ctx.strokeStyle = C.amber; ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(1140, y, 30, 0, TAU); ctx.stroke();
        ctx.font = H.font(32, 700); ctx.fillStyle = C.amber; ctx.textAlign = 'center'; ctx.fillText(it.n, 1140, y + 11);
        ctx.textAlign = 'left'; ctx.font = H.font(34, 600); ctx.fillStyle = C.text; ctx.fillText(it.title, 1200, y - 4);
        ctx.font = H.font(27, 400); ctx.fillStyle = C.muted; ctx.fillText(it.body, 1200, y + 38);
        ctx.restore();
      });
      source(ctx, H, 'Rangos de técnica radiográfica; por confirmar con el equipo clínico.', 1110, 820, H.prog(s.t, s.cue(2), s.cue(2) + 1));
    },

    miniarco(ctx, s) {
      const { H } = s; const { C } = H;
      const phaseB = H.prog(s.t, s.cue(2) - 0.3, s.cue(2) + 0.5);
      const phaseC = H.prog(s.t, s.cue(5) - 0.3, s.cue(5) + 0.5);
      // A: los dos equipos
      if (phaseB < 1) {
        ctx.save(); ctx.globalAlpha *= 1 - phaseB;
        ctx.strokeStyle = C.cyan; ctx.lineCap = 'round';
        ctx.lineWidth = 22; ctx.beginPath(); ctx.arc(640, 540, 240, deg(-90), deg(90), true); ctx.stroke();
        ctx.lineWidth = 12; ctx.beginPath(); ctx.arc(1340, 600, 120, deg(-90), deg(90), true); ctx.stroke();
        ctx.font = H.font(32, 600); ctx.fillStyle = C.text; ctx.textAlign = 'center';
        ctx.fillText('Arco en C', 640, 850); ctx.fillText('Mini arco en C', 1340, 800);
        ctx.globalAlpha *= H.prog(s.t, s.cue(1) + 2, s.cue(1) + 3);
        ctx.font = H.font(34, 600); ctx.fillStyle = C.amber; ctx.fillText('«Es pequeño, casi no irradia»', 1340, 400);
        ctx.restore();
      }
      // B: datos de Vosbikian 2014
      if (phaseB > 0 && phaseC < 1) {
        ctx.save(); ctx.globalAlpha *= phaseB * (1 - phaseC);
        ctx.font = H.font(28, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
        ctx.fillText('Salida que mostró el equipo por caso (mediana)', 420, 300);
        bars(ctx, H, {
          x: 620, y: 320, width: 760, max: 11, t0: s.cue(3) + 0.2, t: s.t, step: 76,
          rows: [
            { label: 'Arco grande', value: 0.7, text: '0,7 mGy' },
            { label: 'Mini arco', value: 10, text: '10 mGy', color: C.amber },
          ],
        });
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 0.6);
        ctx.font = H.font(28, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'left';
        ctx.fillText('Dosímetro de anillo en la mano del cirujano, por caso', 420, 530);
        ctx.restore();
        bars(ctx, H, {
          x: 620, y: 550, width: 760, max: 12, t0: s.cue(4) + 0.2, t: s.t, step: 76,
          rows: [
            { label: 'Arco grande', value: 5.4, text: '≈ 5 mrem (380 en 71 casos)' },
            { label: 'Mini arco', value: 11.2, text: '≈ 11 mrem (1000 en 89)', color: C.red },
          ],
        });
        source(ctx, H, 'Vosbikian et al., J Hand Surg Am 2014;39:1805–1809. 160 casos, dos cirujanos, un equipo cada uno.', 420, 760);
        ctx.restore();
      }
      // C: dónde van las manos
      if (phaseC > 0) {
        ctx.save(); ctx.globalAlpha *= phaseC;
        miniSetup(ctx, H, { cx: 640, cy: 560, a: 1 });
        // Mano del cirujano junto al tubo (mal) y del lado del detector con pinza (bien)
        const late = H.prog(s.t, s.cue(7), s.cue(7) + 0.8);
        ctx.fillStyle = 'rgba(255,77,94,0.5)'; ctx.beginPath(); ctx.ellipse(700, 360, 60, 22, deg(-20), 0, TAU); ctx.fill();
        mark(ctx, H, 820, 330, false, 26, late);
        ctx.fillStyle = 'rgba(91,214,138,0.5)'; ctx.beginPath(); ctx.ellipse(960, 690, 60, 22, 0, 0, TAU); ctx.fill();
        ctx.strokeStyle = 'rgba(232,244,248,0.9)'; ctx.lineWidth = 5; ctx.beginPath(); ctx.moveTo(905, 685); ctx.lineTo(650, 655); ctx.stroke();
        mark(ctx, H, 1060, 690, true, 26, late);
        ctx.save(); ctx.globalAlpha *= late;
        ctx.font = H.font(22, 600); ctx.textAlign = 'left';
        ctx.fillStyle = C.red; ctx.fillText('Manos del equipo junto al tubo o en el haz', 620, 290);
        ctx.fillStyle = C.green; ctx.fillText('Del lado del detector, con pinza larga', 760, 760);
        ctx.fillStyle = C.text; ctx.fillText('Mano del paciente sobre el detector: correcto', 300, 820);
        ctx.restore();
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(6), s.cue(6) + 0.8);
        panel(ctx, H, { x: 1200, y: 300, w: 600, h: 240, title: 'Posición del equipo' });
        lines(ctx, H, ['Mini arco horizontal: la mano', 'recibió muchísimo más que con', 'el equipo vertical'], 1225, 390, { size: 28, color: C.text });
        source(ctx, H, 'Estudio de configuraciones del mini arco (PMC6917351).', 1200, 580);
        ctx.restore();
        ctx.restore();
      }
    },

    guante(ctx, s) {
      const { H } = s; const { C } = H;
      const glove = H.prog(s.t, s.cue(1) - 0.2, s.cue(1) + 1.2);
      const fix = H.prog(s.t, s.cue(3) + 0.3, s.cue(3) + 1.6);
      const tech = glove * (1 - fix);
      monitor(ctx, H, { cx: 760, cy: 520, r: 290, label: fix > 0.98 ? 'Pinza larga: manos fuera del haz' : 'Monitor' }, () => {
        ctx.globalCompositeOperation = 'lighter';
        ctx.fillStyle = 'rgba(150,160,168,0.45)';
        ctx.fillRect(660, 600, 90, 260); ctx.fillRect(780, 620, 60, 240);
        for (let i = 0; i < 4; i++) ctx.fillRect(640 + i * 50, 380, 26, 180);
        ctx.globalCompositeOperation = 'source-over';
        // Guante plomado (zona muy densa) que entra desde la derecha
        if (glove > 0 && fix < 1) {
          const gx = H.lerp(1150, 880, glove) + 400 * fix;
          ctx.fillStyle = 'rgba(240,246,250,0.95)';
          ctx.beginPath(); ctx.ellipse(gx, 470, 120, 70, 0, 0, TAU); ctx.fill();
          for (let i = 0; i < 3; i++) { ctx.beginPath(); ctx.ellipse(gx - 120, 430 + i * 40, 60, 16, 0, 0, TAU); ctx.fill(); }
        }
        if (fix > 0) {
          ctx.save(); ctx.globalAlpha *= fix;
          ctx.strokeStyle = 'rgba(250,252,255,0.95)'; ctx.lineWidth = 7;
          ctx.beginPath(); ctx.moveTo(1100, 300); ctx.lineTo(820, 470); ctx.moveTo(1100, 320); ctx.lineTo(830, 490); ctx.stroke();
          ctx.restore();
        }
      });
      // Medidor de técnica
      const mx = 1260, my = 320, mh = 400;
      ctx.fillStyle = 'rgba(143,176,196,0.15)'; H.roundRect(mx, my, 54, mh, 10); ctx.fill();
      const lvl = H.lerp(0.3, 0.92, tech);
      ctx.fillStyle = tech > 0.5 ? C.red : C.cyan;
      H.roundRect(mx, my + mh * (1 - lvl), 54, mh * lvl, 10); ctx.fill();
      ctx.font = H.font(26, 600); ctx.fillStyle = C.text; ctx.textAlign = 'left';
      ctx.fillText('Técnica del control', mx + 80, my + 30); ctx.fillText('automático de brillo', mx + 80, my + 64);
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(2), s.cue(2) + 0.8) * (1 - fix);
      lines(ctx, H, ['Más dosis para el paciente', 'y para la mano sin cubrir'], mx + 80, my + 200, { size: 30, weight: 600, color: C.red });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= fix;
      lines(ctx, H, ['Manos fuera del haz primario', 'Pinzas largas o sujetadores', 'radiolúcidos'], mx + 80, my + 200, { size: 30, weight: 600, color: C.green });
      ctx.restore();
      source(ctx, H, 'Wagner y Mulhern, Radiology 1996 (guantes atenuadores en el haz).', mx - 160, 850, H.prog(s.t, s.cue(1), s.cue(1) + 1));
    },

    cierre(ctx, s) {
      closing(ctx, s, {
        steps: [
          { title: 'Radio distal', body: 'Elige la proyección para cada pregunta y toca el tornillo' },
          { title: 'Escafoides', body: 'Desviación cubital e inclinación para alargarlo' },
          { title: 'Mini arco', body: 'Lado del detector, pinza larga, sin guante en el haz' },
        ],
        firstCue: 1, farewell: 'Nos vemos en el último video del curso', farewellCue: 4,
      });
    },
  };
})();
