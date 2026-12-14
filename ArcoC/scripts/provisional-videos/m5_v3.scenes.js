// Escenas del video provisional m5_v3 (Columna vertebral y cierre del curso).
// Guion: docs/guiones/provisionales/guion_m5_v3_provisional.md
// Cada escena recibe ctx y s = { t, dur, cue(i), H }. Piezas comunes en lib.js (window.PV).
// Los esquemas son didácticos: muestran la relación entre la geometría y la imagen, no una anatomía a escala.
(function () {
  const { TAU, deg, monitor, panel, mark, source, lines, arrow, cover, closing } = window.PV;
  const GOLD = '#e8c66a';

  // ---------- Vértebra en la imagen (AP) ----------
  // dbl: separación del contorno doble de los platillos (px). rot: rotación (-1 a 1), corre la espinosa.
  function vertebraAP(ctx, H, { cx, cy, r, dbl = 0, rot = 0, label, measure = 0 }) {
    const { C } = H;
    monitor(ctx, H, { cx, cy, r, label }, () => {
      ctx.globalCompositeOperation = 'lighter';
      ctx.fillStyle = 'rgba(150,160,168,0.4)';
      for (const dy of [-190, 190]) { H.roundRect(cx - 120, cy + dy - 55, 240, 110, 16); ctx.fill(); }
      H.roundRect(cx - 130, cy - 100, 260, 200, 18); ctx.fill();
      ctx.globalCompositeOperation = 'source-over';
      // Platillos: una línea, o dos si el haz los cruza en diagonal
      ctx.strokeStyle = 'rgba(240,244,248,0.85)'; ctx.lineWidth = 3;
      for (const y of [cy - 100, cy + 100]) {
        ctx.beginPath(); ctx.moveTo(cx - 128, y - dbl / 2); ctx.lineTo(cx + 128, y - dbl / 2); ctx.stroke();
        if (dbl > 1.5) { ctx.beginPath(); ctx.moveTo(cx - 128, y + dbl / 2); ctx.lineTo(cx + 128, y + dbl / 2); ctx.stroke(); }
      }
      // Pedículos y espinosa
      const sx = cx + rot * 55;
      ctx.strokeStyle = 'rgba(240,244,248,0.75)'; ctx.lineWidth = 3;
      ctx.beginPath(); ctx.ellipse(cx - 78 + rot * 20, cy - 40, 22 - rot * 6, 34, 0, 0, TAU); ctx.stroke();
      ctx.beginPath(); ctx.ellipse(cx + 78 + rot * 20, cy - 40, 22 + rot * 6, 34, 0, 0, TAU); ctx.stroke();
      ctx.fillStyle = 'rgba(240,244,248,0.55)';
      ctx.beginPath(); ctx.ellipse(sx, cy + 10, 14, 30, 0, 0, TAU); ctx.fill();
      if (measure > 0) {
        ctx.save(); ctx.globalAlpha *= measure;
        const ok = Math.abs(rot) < 0.05;
        ctx.strokeStyle = ok ? C.green : C.amber; ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(cx - 78 + rot * 20, cy + 50); ctx.lineTo(sx, cy + 50); ctx.moveTo(sx, cy + 50); ctx.lineTo(cx + 78 + rot * 20, cy + 50); ctx.stroke();
        for (const x of [cx - 78 + rot * 20, sx, cx + 78 + rot * 20]) { ctx.beginPath(); ctx.moveTo(x, cy + 40); ctx.lineTo(x, cy + 60); ctx.stroke(); }
        ctx.restore();
      }
    });
  }

  // ---------- Paralelaje: haz en cono y columna (paciente acostado, vista lateral) ----------
  function parallax(ctx, H, { cx, cy, shift }) {
    const { C } = H;
    const tube = [cx, cy + 300], detY = cy - 230;
    ctx.save();
    ctx.fillStyle = 'rgba(63,208,232,0.08)';
    ctx.beginPath(); ctx.moveTo(...tube); ctx.lineTo(cx - 330, detY); ctx.lineTo(cx + 330, detY); ctx.closePath(); ctx.fill();
    ctx.strokeStyle = C.cyan; ctx.lineWidth = 8; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(cx - 340, detY); ctx.lineTo(cx + 340, detY); ctx.stroke();
    ctx.fillStyle = C.cyan; ctx.beginPath(); ctx.arc(...tube, 16, 0, TAU); ctx.fill();
    ctx.font = H.font(22, 600); ctx.textAlign = 'center';
    ctx.fillText('Detector', cx, detY - 22); ctx.fillText('Tubo', cx + 60, tube[1] + 8);
    // Vértebras; la que se opera, en ámbar
    const target = 3;
    for (let i = 0; i < 7; i++) {
      const x = cx - 330 + i * 120 - shift;
      if (x < cx - 360 || x > cx + 360) continue;
      const isT = i === target;
      ctx.fillStyle = isT ? 'rgba(245,176,65,0.35)' : 'rgba(214,226,236,0.18)';
      ctx.strokeStyle = isT ? C.amber : 'rgba(232,244,248,0.6)'; ctx.lineWidth = isT ? 3 : 2;
      ctx.beginPath(); ctx.rect(x - 42, cy - 40, 84, 80); ctx.fill(); ctx.stroke();
      if (isT) {
        // Rayo que pasa por el platillo: recto en el centro, en diagonal hacia el borde
        ctx.strokeStyle = 'rgba(245,176,65,0.9)'; ctx.lineWidth = 2; ctx.setLineDash([8, 6]);
        for (const ex of [x - 42, x + 42]) {
          const k = (detY - tube[1]) / (cy - tube[1]);
          ctx.beginPath(); ctx.moveTo(...tube); ctx.lineTo(tube[0] + (ex - tube[0]) * k, detY); ctx.stroke();
        }
        ctx.setLineDash([]);
      }
    }
    ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
    ctx.fillText('Columna', cx - 420, cy + 80);
    ctx.restore();
  }

  // ---------- Lateral cervicotorácica ----------
  function cervicothoracic(ctx, H, { x, y, traction }) {
    const { C } = H;
    panel(ctx, H, { x, y, w: 620, h: 560, title: 'Lateral de C7–T1' });
    const cx = x + 310;
    const names = ['C5', 'C6', 'C7', 'T1', 'T2'];
    names.forEach((n, i) => {
      const yy = y + 90 + i * 88;
      ctx.fillStyle = i === 2 || i === 3 ? 'rgba(245,176,65,0.35)' : 'rgba(214,226,236,0.25)';
      ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 2;
      ctx.beginPath(); ctx.rect(cx - 50 + i * 12, yy, 100, 64); ctx.fill(); ctx.stroke();
      ctx.font = H.font(22, 600); ctx.fillStyle = C.text; ctx.textAlign = 'left'; ctx.fillText(n, cx + 70 + i * 12, yy + 40);
    });
    // Sombra de los hombros: baja con la tracción
    const sy = H.lerp(y + 250, y + 540, traction);
    ctx.save();
    ctx.beginPath(); ctx.rect(x, y, 620, 560); ctx.clip();
    ctx.fillStyle = 'rgba(200,210,218,0.55)';
    ctx.beginPath(); ctx.ellipse(cx + 20, sy + 120, 300, 120, 0, 0, TAU); ctx.fill();
    ctx.font = H.font(24, 600); ctx.fillStyle = '#0b1a28'; ctx.textAlign = 'center'; ctx.fillText('Hombros', cx + 20, sy + 130);
    ctx.restore();
    if (traction > 0.05) arrow(ctx, [x + 560, y + 230], [x + 560, y + 230 + 120 * traction + 20], C.cyan, 4, 14);
    if (traction > 0.98) { ctx.font = H.font(24, 600); ctx.fillStyle = C.green; ctx.textAlign = 'right'; ctx.fillText('C7–T1 a la vista', x + 600, y + 36); }
  }

  // ---------- Cirujano (dosimetría) ----------
  function surgeon(ctx, H, { cx, cy, organs, turn, shield }) {
    const { C } = H;
    ctx.save();
    ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 3; ctx.fillStyle = 'rgba(214,226,236,0.07)';
    ctx.beginPath(); ctx.arc(cx, cy - 250, 62, 0, TAU); ctx.fill(); ctx.stroke();
    // Nariz: indica hacia dónde mira (al paciente, a la izquierda, o girada)
    const a = deg(H.lerp(180, 300, turn));
    ctx.fillStyle = 'rgba(232,244,248,0.8)';
    ctx.beginPath(); ctx.arc(cx + 70 * Math.cos(a), cy - 250 + 70 * Math.sin(a) * 0.4, 12, 0, TAU); ctx.fill();
    ctx.fillStyle = 'rgba(214,226,236,0.07)';
    ctx.beginPath();
    ctx.moveTo(cx - 30, cy - 188); ctx.lineTo(cx - 30, cy - 165); ctx.quadraticCurveTo(cx - 140, cy - 160, cx - 150, cy - 90);
    ctx.lineTo(cx - 150, cy + 220); ctx.lineTo(cx + 150, cy + 220); ctx.lineTo(cx + 150, cy - 90);
    ctx.quadraticCurveTo(cx + 140, cy - 160, cx + 30, cy - 165); ctx.lineTo(cx + 30, cy - 188);
    ctx.fill(); ctx.stroke();
    if (shield > 0) {
      ctx.save(); ctx.globalAlpha *= shield;
      ctx.fillStyle = 'rgba(91,214,138,0.45)'; H.roundRect(cx - 46, cy - 190, 92, 30, 10); ctx.fill();
      ctx.restore();
    }
    ctx.restore();
    const pts = {
      ojos: [cx - 25, cy - 262], tiroides: [cx, cy - 172], mama: [cx - 70, cy - 60], gonadas: [cx, cy + 190],
    };
    for (const [k, p] of Object.entries(pts)) {
      const o = organs[k] || 0;
      if (o <= 0) continue;
      ctx.save(); ctx.globalAlpha *= o;
      ctx.fillStyle = k === 'mama' ? C.red : k === 'gonadas' ? C.green : C.amber;
      ctx.beginPath(); ctx.arc(...p, 11, 0, TAU); ctx.fill();
      ctx.restore();
    }
    return pts;
  }

  // ---------- Corte axial de la vértebra con tornillos pediculares ----------
  function axialVertebra(ctx, H, { cx, cy, breach, fixed }) {
    const { C } = H;
    ctx.save();
    ctx.fillStyle = 'rgba(170,180,188,0.45)'; ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.ellipse(cx, cy - 80, 150, 115, 0, 0, TAU); ctx.fill(); ctx.stroke();
    // Arco posterior: pedículos, láminas y espinosa
    ctx.beginPath();
    ctx.moveTo(cx - 110, cy + 0); ctx.lineTo(cx - 70, cy + 20); ctx.quadraticCurveTo(cx - 75, cy + 120, cx - 20, cy + 150);
    ctx.lineTo(cx - 12, cy + 250); ctx.lineTo(cx + 12, cy + 250); ctx.lineTo(cx + 20, cy + 150);
    ctx.quadraticCurveTo(cx + 75, cy + 120, cx + 70, cy + 20); ctx.lineTo(cx + 110, cy + 0);
    ctx.lineTo(cx + 150, cy + 110); ctx.lineTo(cx + 95, cy + 150); ctx.quadraticCurveTo(cx, cy + 205, cx - 95, cy + 150);
    ctx.lineTo(cx - 150, cy + 110); ctx.closePath(); ctx.fill(); ctx.stroke();
    // Canal medular
    ctx.fillStyle = '#05101a'; ctx.beginPath(); ctx.ellipse(cx, cy + 80, 58, 52, 0, 0, TAU); ctx.fill();
    ctx.font = H.font(20, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center'; ctx.fillText('Canal', cx, cy + 87);
    // Tornillos
    ctx.strokeStyle = 'rgba(250,252,255,0.95)'; ctx.lineWidth = 11; ctx.lineCap = 'round';
    ctx.beginPath(); ctx.moveTo(cx - 150, cy + 200); ctx.lineTo(cx - 45, cy - 110); ctx.stroke();
    const end = [H.lerp(cx - 30, cx + 45, fixed), cy - 110];
    const start = [H.lerp(cx + 105, cx + 150, fixed), cy + 200];
    ctx.beginPath(); ctx.moveTo(...start); ctx.lineTo(...end); ctx.stroke();
    ctx.restore();
    if (breach > 0 && fixed < 0.5) {
      ctx.strokeStyle = C.amber; ctx.lineWidth = 4; ctx.globalAlpha *= breach;
      ctx.beginPath(); ctx.arc(cx + 38, cy + 75, 40, 0, TAU); ctx.stroke(); ctx.globalAlpha /= breach;
    }
  }

  window.SCENES = {
    portada(ctx, s) {
      cover(ctx, s, { kicker: 'Módulo 5  ·  Video 3', title: 'Columna vertebral', subtitle: 'Paralelaje, dosis, control 3D y cierre del curso' }, (c, p) => {
        vertebraAP(c, s.H, { cx: 1450, cy: 540, r: 250, dbl: 24 * (1 - p), label: p > 0.98 ? 'AP verdadera' : 'Monitor' });
      });
    },

    paralaje(ctx, s) {
      const { H } = s;
      const show = H.prog(s.t, s.cue(2), s.cue(2) + 1);
      const center = H.prog(s.t, s.cue(4) + 0.3, s.cue(4) + 2.8);
      const shift = H.lerp(-200, 0, center); // la vértebra objetivo empieza cerca del borde
      ctx.save(); ctx.globalAlpha *= show;
      parallax(ctx, H, { cx: 560, cy: 520, shift: s.t < s.cue(3) ? 0 : shift });
      ctx.restore();
      const dbl = s.t < s.cue(3) ? 0 : Math.abs(shift) / 200 * 30;
      ctx.save(); ctx.globalAlpha *= show;
      vertebraAP(ctx, H, { cx: 1400, cy: 510, r: 270, dbl, label: dbl > 2 ? 'Vértebra en el borde: platillos dobles' : 'Vértebra en el centro: una sola línea', });
      ctx.restore();
      if (s.t < s.cue(2)) {
        ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 1) * (1 - show);
        lines(ctx, H, ['Unos milímetros de desvío', 'pueden comprometer', 'la médula o una raíz'], 960, 460, { size: 44, weight: 600, align: 'center' });
        ctx.restore();
      }
    },

    ap(ctx, s) {
      const { H } = s; const { C } = H;
      const lat = H.prog(s.t, s.cue(3) - 0.3, s.cue(3) + 0.6);
      const rotIn = H.prog(s.t, s.cue(2) + 0.3, s.cue(2) + 1.5), rotOut = H.prog(s.t, s.cue(2) + 3.5, s.cue(2) + 5.5);
      const rot = 0.8 * rotIn * (1 - rotOut);
      if (lat < 1) {
        ctx.save(); ctx.globalAlpha *= 1 - lat;
        vertebraAP(ctx, H, { cx: 700, cy: 520, r: 290, rot, measure: H.prog(s.t, s.cue(1), s.cue(1) + 0.8), label: 'Monitor: AP' });
        const items = [
          { text: 'Platillos: una sola línea', a: H.prog(s.t, s.cue(0), s.cue(0) + 0.8), ok: true },
          { text: 'Espinosa en el centro, entre los pedículos', a: H.prog(s.t, s.cue(1), s.cue(1) + 0.8), ok: true },
          { text: rot > 0.1 ? 'Espinosa corrida: la vértebra se ve rotada' : 'Se ajusta el arco antes de seguir', a: H.prog(s.t, s.cue(2), s.cue(2) + 0.8), ok: rot <= 0.1 },
        ];
        items.forEach((it, i) => {
          const y = 360 + i * 130;
          mark(ctx, H, 1150, y - 10, it.ok, 26, it.a);
          ctx.save(); ctx.globalAlpha *= it.a;
          ctx.font = H.font(32, 600); ctx.fillStyle = it.ok ? C.text : C.amber; ctx.textAlign = 'left';
          ctx.fillText(it.text, 1200, y);
          ctx.restore();
        });
        ctx.restore();
      }
      if (lat > 0) {
        ctx.save(); ctx.globalAlpha *= lat;
        cervicothoracic(ctx, H, { x: 650, y: 250, traction: H.prog(s.t, s.cue(4) + 0.5, s.cue(4) + 3) });
        ctx.restore();
      }
    },

    dosis(ctx, s) {
      const { H } = s; const { C } = H;
      const organs = { mama: H.prog(s.t, s.cue(2), s.cue(2) + 0.8), gonadas: H.prog(s.t, s.cue(2) + 2.5, s.cue(2) + 3.3),
        ojos: H.prog(s.t, s.cue(4), s.cue(4) + 0.8), tiroides: H.prog(s.t, s.cue(4), s.cue(4) + 0.8) };
      const turn = H.prog(s.t, s.cue(4) + 3.5, s.cue(4) + 4.5);
      const shieldA = H.prog(s.t, s.cue(4) + 1.5, s.cue(4) + 2.3);
      const intro = H.prog(s.t, s.cue(1), s.cue(1) + 0.8);
      ctx.save(); ctx.globalAlpha *= intro;
      const pts = surgeon(ctx, H, { cx: 420, cy: 560, organs, turn, shield: shieldA });
      ctx.font = H.font(22, 500); ctx.fillStyle = C.muted; ctx.textAlign = 'center';
      ctx.fillText('Cirujano junto a la mesa', 420, 820);
      if (organs.mama > 0) { ctx.save(); ctx.globalAlpha *= organs.mama; ctx.font = H.font(24, 600); ctx.fillStyle = C.red; ctx.textAlign = 'right'; ctx.fillText('Mama: la que más', 420 - 170, pts.mama[1] + 8); ctx.restore(); }
      if (organs.gonadas > 0) { ctx.save(); ctx.globalAlpha *= organs.gonadas; ctx.font = H.font(24, 600); ctx.fillStyle = C.green; ctx.textAlign = 'left'; ctx.fillText('Gónadas: la que menos', 420 + 170, pts.gonadas[1] + 8); ctx.restore(); }
      ctx.restore();
      // Columna de hallazgos
      const x = 900;
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(0), s.cue(0) + 0.8);
      lines(ctx, H, ['Lateral de columna: mucho tejido,', 'disparos frecuentes, dispersión alta'], x, 290, { size: 30, color: C.text });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(3), s.cue(3) + 0.8);
      ctx.font = H.font(64, 700); ctx.fillStyle = C.red; ctx.textAlign = 'left'; ctx.fillText('≥ 20 ×', x, 460);
      lines(ctx, H, ['dosis del haz directo frente a la', 'dispersa: las manos, nunca en el haz'], x + 240, 425, { size: 28, color: C.text });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(4), s.cue(4) + 0.8);
      lines(ctx, H, ['Protector de tiroides y girar la cabeza', 'al disparar: menos dosis en ojos y tiroides'], x, 560, { size: 30, weight: 600, color: C.green });
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(5), s.cue(5) + 0.8);
      lines(ctx, H, ['Más distancia al paciente, menos dispersión'], x, 690, { size: 30, weight: 600, color: C.cyan });
      ctx.restore();
      source(ctx, H, 'Lee et al., Spine 2012;37:1240–1244. Medición con maniquí antropomórfico.', x, 790, intro);
    },

    cbct(ctx, s) {
      const { H } = s; const { C } = H;
      const sweep = (s.t * 0.6) % 1;
      const show3d = H.prog(s.t, s.cue(2) - 0.3, s.cue(2) + 0.6);
      // Anillo que gira alrededor del paciente
      ctx.save(); ctx.globalAlpha *= 1 - show3d * 0.65;
      const cx = 520, cy = 540;
      ctx.strokeStyle = 'rgba(63,208,232,0.35)'; ctx.lineWidth = 46;
      ctx.beginPath(); ctx.arc(cx, cy, 230, 0, TAU); ctx.stroke();
      ctx.fillStyle = 'rgba(214,226,236,0.2)'; ctx.strokeStyle = 'rgba(232,244,248,0.7)'; ctx.lineWidth = 2;
      ctx.beginPath(); ctx.ellipse(cx, cy, 150, 90, 0, 0, TAU); ctx.fill(); ctx.stroke();
      ctx.font = H.font(22, 500); ctx.fillStyle = C.text; ctx.textAlign = 'center'; ctx.fillText('Paciente', cx, cy + 8);
      const a = sweep * TAU;
      ctx.fillStyle = C.cyan;
      ctx.beginPath(); ctx.arc(cx + 230 * Math.cos(a), cy + 230 * Math.sin(a), 22, 0, TAU); ctx.fill();
      ctx.save(); ctx.translate(cx - 230 * Math.cos(a), cy - 230 * Math.sin(a)); ctx.rotate(a + Math.PI / 2); ctx.fillRect(-70, -12, 140, 24); ctx.restore();
      ctx.restore();
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(1), s.cue(1) + 0.8) * (1 - show3d);
      lines(ctx, H, ['CBCT', 'Cone-Beam Computed Tomography'], 1000, 420, { size: 34, weight: 600 });
      lines(ctx, H, ['Tomografía de haz cónico con el arco en C'], 1000, 520, { size: 28, color: C.muted });
      lines(ctx, H, ['O-Arm', 'Anillo cerrado que gira alrededor del paciente'], 1000, 620, { size: 30, weight: 600 });
      ctx.restore();
      if (show3d > 0) {
        ctx.save(); ctx.globalAlpha *= show3d;
        panel(ctx, H, { x: 960, y: 230, w: 760, h: 620, title: 'Corte axial' });
        const breach = H.prog(s.t, s.cue(2) + 2.5, s.cue(2) + 3.3);
        const fixed = H.prog(s.t, s.cue(3) + 0.6, s.cue(3) + 2.2);
        axialVertebra(ctx, H, { cx: 1340, cy: 520, breach, fixed });
        if (breach > 0 && fixed < 0.5) { ctx.font = H.font(24, 600); ctx.fillStyle = C.amber; ctx.textAlign = 'left'; ctx.globalAlpha *= breach; ctx.fillText('Rompe la pared interna: entra al canal', 990, 830); }
        if (fixed > 0.98) { ctx.font = H.font(24, 600); ctx.fillStyle = C.green; ctx.textAlign = 'left'; ctx.fillText('Corregido antes de cerrar', 990, 830); }
        ctx.restore();
      }
    },

    recorrido(ctx, s) {
      const { H } = s; const { C } = H;
      const mods = [
        { n: 1, title: 'Fundamentos', body: 'Física y pilares S.E.R.', cue: 1 },
        { n: 2, title: 'Riesgos y dosis', body: 'ALARA, blindaje y dispersión', cue: 2 },
        { n: 3, title: 'El equipo', body: 'Consola y movimientos del arco', cue: 2 },
        { n: 4, title: 'Miembro inferior', body: 'Pelvis, cadera, rodilla y tobillo', cue: 3 },
        { n: 5, title: 'Miembro superior', body: 'Hombro, muñeca y columna', cue: 3 },
      ];
      const cw = 300, gap = 30, x0 = (1920 - (5 * cw + 4 * gap)) / 2, y = 360;
      const all = H.prog(s.t, s.cue(4), s.cue(4) + 1);
      mods.forEach((m, i) => {
        const a = H.prog(s.t, s.cue(m.cue) + (i % 2) * 0.6, s.cue(m.cue) + (i % 2) * 0.6 + 0.8);
        const x = x0 + i * (cw + gap);
        ctx.save();
        ctx.globalAlpha *= 0.25 + 0.75 * a;
        ctx.strokeStyle = all > 0 ? GOLD : C.cyan; ctx.lineWidth = 2 + all;
        H.roundRect(x, y, cw, 260, 16); ctx.stroke();
        ctx.font = H.font(26, 600); ctx.fillStyle = all > 0 ? GOLD : C.cyan; ctx.textAlign = 'left';
        ctx.fillText(`Módulo ${m.n}`, x + 28, y + 52);
        ctx.font = H.font(30, 600); ctx.fillStyle = C.text; ctx.fillText(m.title, x + 28, y + 110);
        ctx.font = H.font(24, 400); ctx.fillStyle = C.muted;
        H.wrapText(m.body, cw - 56).forEach((l, k) => ctx.fillText(l, x + 28, y + 160 + k * 34));
        ctx.restore();
      });
      ctx.save(); ctx.globalAlpha *= all;
      ctx.font = H.font(40, 600); ctx.fillStyle = GOLD; ctx.textAlign = 'center';
      ctx.fillText('Cuidar al paciente y a los compañeros que trabajan a su lado', 960, 730);
      ctx.restore();
    },

    cierre(ctx, s) {
      const cues = [s.cue(0), s.cue(1), s.cue(1) + 3.5, s.cue(1) + 7, s.cue(2)];
      closing(ctx, { ...s, cue: (i) => cues[Math.min(i, cues.length - 1)] }, {
        steps: [
          { title: 'Paralelaje', body: 'Centra la vértebra hasta ver una sola línea' },
          { title: 'Giro de cabeza', body: 'Sostenlo mientras disparas la lateral' },
          { title: 'Corte axial', body: 'Toca el tornillo que entra al canal' },
        ],
        firstCue: 1, farewell: 'Examen final: 90 % para obtener el certificado', farewellCue: 4,
      });
      const { H } = s;
      ctx.save(); ctx.globalAlpha *= H.prog(s.t, s.cue(3), s.cue(3) + 0.8);
      ctx.font = H.font(34, 600); ctx.fillStyle = GOLD; ctx.textAlign = 'center';
      ctx.fillText('Mucho éxito, y nos vemos en el quirófano', 960, 290);
      ctx.restore();
    },
  };
})();
