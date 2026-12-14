'use client';
import { useCallback, useEffect, useId, useRef, useState } from 'react';

/**
 * Arco en C en 3D para la portada, dibujado a mano en un <canvas> 2D (sin bibliotecas 3D):
 * puntos en 3D, rotaciones y proyección en perspectiva. Se mueve como el equipo real:
 *   - órbita: el arco se desliza dentro de su carro y gira en su propio plano;
 *   - angulación: el arco completo gira alrededor del brazo horizontal.
 * El tubo de rayos X va abajo y el detector arriba, con el haz entre los dos.
 * Se controla arrastrando sobre el dibujo o con los dos deslizadores (teclado y pantallas táctiles).
 * Solo se redibuja cuando algo cambia. Con «reducir movimiento» no hay barrido inicial.
 */

const ORBIT_LIMIT = 90;
const ANGLE_LIMIT = 90;
// target: punto al que mira la cámara (el centro del conjunto: equipo, mesa y paciente)
const CAMERA = { yaw: -0.55, pitch: 0.3, distance: 9, target: [-0.75, -0.45, 0] };

const COLORS = {
  arc: [0, 212, 255],      // cian de la plataforma
  frame: [138, 160, 200],  // carro, columna y mesa
  floor: [74, 144, 226],
  beam: [255, 179, 0],     // ámbar: la luz de disparo de los equipos reales
};

// Niveles de transparencia por profundidad (ver stroke en draw)
const DEPTH_LEVELS = 8;

const clamp = (v, min, max) => Math.min(max, Math.max(min, v));
const rad = (deg) => (deg * Math.PI) / 180;

function rotX([x, y, z], a) {
  const c = Math.cos(a); const s = Math.sin(a);
  return [x, y * c - z * s, y * s + z * c];
}
function rotY([x, y, z], a) {
  const c = Math.cos(a); const s = Math.sin(a);
  return [x * c + z * s, y, -x * s + z * c];
}
function rotZ([x, y, z], a) {
  const c = Math.cos(a); const s = Math.sin(a);
  return [x * c - y * s, x * s + y * c, z];
}

/** Las 12 aristas de una caja alineada a los ejes, como pares de puntos. */
function box([x0, y0, z0], [x1, y1, z1]) {
  const p = [
    [x0, y0, z0], [x1, y0, z0], [x1, y1, z0], [x0, y1, z0],
    [x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1],
  ];
  const e = [[0, 1], [1, 2], [2, 3], [3, 0], [4, 5], [5, 6], [6, 7], [7, 4], [0, 4], [1, 5], [2, 6], [3, 7]];
  return e.map(([a, b]) => [p[a], p[b]]);
}

/** Cilindro a lo largo de z (para el cuerpo del paciente), en segmentos. */
function cylinderZ(cx, cy, r, z0, z1, sides = 14, rings = 5) {
  const segs = [];
  for (let k = 0; k <= rings; k += 1) {
    const z = z0 + ((z1 - z0) * k) / rings;
    for (let i = 0; i < sides; i += 1) {
      const a0 = (i / sides) * Math.PI * 2; const a1 = ((i + 1) / sides) * Math.PI * 2;
      segs.push([[cx + r * Math.cos(a0), cy + r * 0.62 * Math.sin(a0), z], [cx + r * Math.cos(a1), cy + r * 0.62 * Math.sin(a1), z]]);
    }
  }
  for (let i = 0; i < sides; i += 2) {
    const a = (i / sides) * Math.PI * 2;
    segs.push([[cx + r * Math.cos(a), cy + r * 0.62 * Math.sin(a), z0], [cx + r * Math.cos(a), cy + r * 0.62 * Math.sin(a), z1]]);
  }
  return segs;
}

/** Geometría fija: el arco (que se mueve) y el resto del equipo (que no). Radio del arco = 1. */
function buildGeometry() {
  const arc = [];
  const R = 1; const t = 0.07; const w = 0.09;
  const steps = 36;
  // Semicírculo de arriba (90°) a abajo (270°) pasando por atrás (−x), con sección rectangular
  for (let i = 0; i < steps; i += 1) {
    const a0 = rad(90 + (180 * i) / steps); const a1 = rad(90 + (180 * (i + 1)) / steps);
    for (const [dr, dz] of [[-t, -w], [-t, w], [t, -w], [t, w]]) {
      arc.push([[(R + dr) * Math.cos(a0), (R + dr) * Math.sin(a0), dz], [(R + dr) * Math.cos(a1), (R + dr) * Math.sin(a1), dz]]);
    }
    if (i % 4 === 0) {
      const c = Math.cos(a0); const s = Math.sin(a0);
      const corners = [[-t, -w], [t, -w], [t, w], [-t, w]].map(([dr, dz]) => [(R + dr) * c, (R + dr) * s, dz]);
      for (let k = 0; k < 4; k += 1) arc.push([corners[k], corners[(k + 1) % 4]]);
    }
  }
  // Detector (panel plano) arriba y tubo de rayos X abajo, colgados de los extremos del arco
  arc.push(...box([-0.27, 0.56, -0.27], [0.27, 0.72, 0.27]));
  arc.push([[0, 0.72, 0], [0, R - t, 0]]);
  arc.push(...box([-0.16, -0.86, -0.16], [0.16, -0.62, 0.16]));
  arc.push([[0, -0.86, 0], [0, -R + t, 0]]);

  // Haz colimado: del foco a las esquinas del detector
  const focus = [0, -0.62, 0];
  const field = [[-0.2, 0.56, -0.2], [0.2, 0.56, -0.2], [0.2, 0.56, 0.2], [-0.2, 0.56, 0.2]];
  const beam = field.map((corner) => [focus, corner]);
  for (let k = 0; k < 4; k += 1) beam.push([field[k], field[(k + 1) % 4]]);

  // El carro que sostiene el arco gira con la angulación, pero no con la órbita
  const carriage = box([-1.32, -0.16, -0.16], [-1.08, 0.16, 0.16]);

  const frame = [
    ...box([-2.25, -0.08, -0.1], [-1.32, 0.08, 0.1]),    // brazo horizontal
    ...box([-2.45, -1.45, -0.14], [-2.17, 0.14, 0.14]),  // columna
    ...box([-2.95, -1.8, -0.55], [-1.75, -1.45, 0.55]),  // carro con ruedas
    ...box([-0.42, -0.3, -2.3], [0.42, -0.24, 2.0]),     // mesa del paciente
    ...box([-0.12, -1.8, 1.25], [0.12, -0.3, 1.5]),      // pedestal de la mesa
    ...cylinderZ(0, -0.1, 0.24, -1.5, 1.1),              // paciente
  ];

  const floor = [];
  for (let i = -6; i <= 6; i += 1) {
    floor.push([[i * 0.5, -1.8, -3], [i * 0.5, -1.8, 3]]);
    floor.push([[-3, -1.8, i * 0.5], [3, -1.8, i * 0.5]]);
  }
  return { arc, beam, carriage, frame, floor };
}

const GEOMETRY = buildGeometry();

function draw(canvas, orbit, angle) {
  const ctx = canvas.getContext('2d');
  const { width, height } = canvas;
  ctx.clearRect(0, 0, width, height);
  const scale = Math.min(width * 0.3, height * 0.43);
  const cx = width * 0.5; const cy = height * 0.5;

  const project = (p) => {
    let q = rotY([p[0] - CAMERA.target[0], p[1] - CAMERA.target[1], p[2] - CAMERA.target[2]], CAMERA.yaw);
    q = rotX(q, CAMERA.pitch);
    const z = q[2] + CAMERA.distance;
    const f = CAMERA.distance / z;
    return [cx + q[0] * scale * f, cy - q[1] * scale * f, z];
  };

  // Los segmentos se agrupan por profundidad en DEPTH_LEVELS trazos: un stroke() por nivel y no por
  // segmento (unos 40 por cuadro en vez de 600; en un teléfono el barrido inicial bloqueaba la página)
  const stroke = (segments, rgb, alpha, lineWidth, transform = (p) => p) => {
    ctx.lineWidth = lineWidth;
    const levels = Array.from({ length: DEPTH_LEVELS }, () => []);
    for (const [a, b] of segments) {
      const pa = project(transform(a)); const pb = project(transform(b));
      // Más tenue cuanto más lejos: da profundidad sin relleno
      const depth = clamp(1.35 - ((pa[2] + pb[2]) / 2 - CAMERA.distance + 3) / 6, 0.35, 1);
      levels[Math.round(((depth - 0.35) / 0.65) * (DEPTH_LEVELS - 1))].push(pa, pb);
    }
    levels.forEach((points, level) => {
      if (!points.length) return;
      const depth = 0.35 + (0.65 * level) / (DEPTH_LEVELS - 1);
      ctx.strokeStyle = `rgba(${rgb[0]}, ${rgb[1]}, ${rgb[2]}, ${alpha * depth})`;
      ctx.beginPath();
      for (let i = 0; i < points.length; i += 2) {
        ctx.moveTo(points[i][0], points[i][1]);
        ctx.lineTo(points[i + 1][0], points[i + 1][1]);
      }
      ctx.stroke();
    });
  };

  const dpr = canvas.width / (canvas.clientWidth || canvas.width);
  const armMove = (p) => rotX(rotZ(p, rad(orbit)), rad(angle));
  const carriageMove = (p) => rotX(p, rad(angle));

  stroke(GEOMETRY.floor, COLORS.floor, 0.16, 1 * dpr);
  stroke(GEOMETRY.frame, COLORS.frame, 0.55, 1.1 * dpr);
  stroke(GEOMETRY.carriage, COLORS.frame, 0.8, 1.2 * dpr, carriageMove);
  stroke(GEOMETRY.beam, COLORS.beam, 0.75, 1.2 * dpr, armMove);
  stroke(GEOMETRY.arc, COLORS.arc, 0.95, 1.4 * dpr, armMove);

  // Isocentro: el punto por donde siempre pasa el haz, gire como gire el arco
  const iso = project([0, 0, 0]);
  ctx.fillStyle = 'rgba(255, 179, 0, 0.95)';
  ctx.beginPath();
  ctx.arc(iso[0], iso[1], 3.2 * dpr, 0, Math.PI * 2);
  ctx.fill();
}

const formatDeg = (v) => `${v > 0 ? '+' : v < 0 ? '−' : ''}${Math.abs(Math.round(v))}°`;

export default function CArmScene() {
  const canvasRef = useRef(null);
  const pose = useRef({ orbit: 0, angle: 0 });
  const frame = useRef(0);
  const drag = useRef(null);
  // Cuando el usuario toma el control, el barrido inicial se detiene
  const touched = useRef(false);
  const [orbit, setOrbit] = useState(-55);
  const [angle, setAngle] = useState(25);
  const ids = useId();

  const render = useCallback(() => {
    cancelAnimationFrame(frame.current);
    frame.current = requestAnimationFrame(() => {
      const canvas = canvasRef.current;
      if (canvas) draw(canvas, pose.current.orbit, pose.current.angle);
    });
  }, []);

  useEffect(() => {
    pose.current = { orbit, angle };
    render();
  }, [orbit, angle, render]);

  // Tamaño del lienzo según su caja y la densidad de la pantalla (hasta 2, para no gastar de más)
  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return undefined;
    const resize = () => {
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      canvas.width = Math.round(canvas.clientWidth * dpr);
      canvas.height = Math.round(canvas.clientHeight * dpr);
      render();
    };
    resize();
    const observer = new ResizeObserver(resize);
    observer.observe(canvas);
    return () => {
      observer.disconnect();
      cancelAnimationFrame(frame.current);
    };
  }, [render]);

  // Un solo momento de movimiento: al abrir, el arco barre hasta quedar centrado
  useEffect(() => {
    // Con «reducir movimiento», el arco aparece ya centrado (duración 0)
    const duration = window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 1800;
    const start = performance.now();
    let raf = 0;
    const step = (now) => {
      if (touched.current) return;
      const k = duration > 0 ? clamp((now - start) / duration, 0, 1) : 1;
      const ease = 1 - (1 - k) ** 3;
      setOrbit(-55 * (1 - ease));
      setAngle(25 * (1 - ease));
      if (k < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, []);

  const onPointerDown = (e) => {
    touched.current = true;
    drag.current = { x: e.clientX, y: e.clientY, orbit: pose.current.orbit, angle: pose.current.angle };
    e.currentTarget.setPointerCapture(e.pointerId);
  };
  const onPointerMove = (e) => {
    const d = drag.current;
    if (!d) return;
    const box = e.currentTarget.getBoundingClientRect();
    setOrbit(clamp(d.orbit + ((e.clientX - d.x) / box.width) * 180, -ORBIT_LIMIT, ORBIT_LIMIT));
    // En pantallas táctiles el gesto vertical desplaza la página (touch-action: pan-y)
    if (e.pointerType === 'mouse') {
      setAngle(clamp(d.angle - ((e.clientY - d.y) / box.height) * 180, -ANGLE_LIMIT, ANGLE_LIMIT));
    }
  };
  const onPointerUp = () => { drag.current = null; };

  const orbitId = `${ids}-orbita`;
  const angleId = `${ids}-angulacion`;

  return (
    <figure className="carm-scene">
      <canvas
        ref={canvasRef}
        className="carm-canvas"
        role="img"
        aria-label={`Arco en C en 3D con órbita ${formatDeg(orbit)} y angulación ${formatDeg(angle)}. El haz va del tubo, abajo, al detector, arriba, y siempre pasa por el isocentro.`}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
      />
      <figcaption className="carm-console">
        <div className="carm-control">
          <label htmlFor={orbitId}>Órbita</label>
          <input
            id={orbitId}
            type="range"
            min={-ORBIT_LIMIT}
            max={ORBIT_LIMIT}
            value={Math.round(orbit)}
            onChange={(e) => { touched.current = true; setOrbit(Number(e.target.value)); }}
          />
          <output htmlFor={orbitId}>{formatDeg(orbit)}</output>
        </div>
        <div className="carm-control">
          <label htmlFor={angleId}>Angulación</label>
          <input
            id={angleId}
            type="range"
            min={-ANGLE_LIMIT}
            max={ANGLE_LIMIT}
            value={Math.round(angle)}
            onChange={(e) => { touched.current = true; setAngle(Number(e.target.value)); }}
          />
          <output htmlFor={angleId}>{formatDeg(angle)}</output>
        </div>
        <p className="carm-hint">Arrastra el equipo o usa los controles. Gire como gire, el haz pasa por el isocentro (el punto ámbar).</p>
      </figcaption>
    </figure>
  );
}
