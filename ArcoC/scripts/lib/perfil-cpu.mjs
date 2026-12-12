// Resumen de un perfil de CPU de Chrome (CDP Profiler.stop o un .cpuprofile guardado).
// Con el build de desarrollo del simulador, que trae los nombres de las funciones del motor, separa el tiempo por
// sistema del PlayerLoop de Unity: cada sistema corre dentro de una función «…Registrator::Forward()».
// También separa los cuadros de Unity y muestra en qué se fue el tiempo de los más largos.
//
//   node scripts/lib/perfil-cpu.mjs <archivo.cpuprofile> [cuántas filas] [cuántos cuadros largos]
import fs from 'fs';
import { pathToFileURL } from 'url';

const nombreDe = (nodo) => (nodo.callFrame.functionName || '(anónima)').replace(/^build\.wasm\./, '');

// Tiempo propio e incluido por nombre de función, en ms. El tiempo de cada muestra es el intervalo hasta la siguiente
export function tiemposPorFuncion(perfil) {
  const porId = new Map(perfil.nodes.map((n) => [n.id, n]));
  const padre = new Map();
  for (const n of perfil.nodes) for (const hijo of n.children || []) padre.set(hijo, n.id);
  const propio = new Map();
  const incluido = new Map();
  let total = 0;
  for (let i = 0; i < perfil.samples.length; i++) {
    const ms = (perfil.timeDeltas[i + 1] ?? 0) / 1000;
    total += ms;
    const hoja = nombreDe(porId.get(perfil.samples[i]));
    propio.set(hoja, (propio.get(hoja) || 0) + ms);
    // Una función recursiva cuenta una sola vez por muestra
    const vistas = new Set();
    for (let id = perfil.samples[i]; id != null; id = padre.get(id)) {
      const nombre = nombreDe(porId.get(id));
      if (vistas.has(nombre)) continue;
      vistas.add(nombre);
      incluido.set(nombre, (incluido.get(nombre) || 0) + ms);
    }
  }
  return { propio, incluido, total };
}

// Cada cuadro de Unity corre en un callback de requestAnimationFrame, dentro de MainLoop_runner (framework.js).
// Un cuadro es un tramo de muestras seguidas con MainLoop_runner en la pila. Una pausa del recolector de JavaScript
// entre dos muestras del mismo tramo se cuenta dentro del cuadro; cualquier otra muestra lo cierra.
export function cuadrosDeUnity(perfil) {
  const porId = new Map(perfil.nodes.map((n) => [n.id, n]));
  const padre = new Map();
  for (const n of perfil.nodes) for (const hijo of n.children || []) padre.set(hijo, n.id);
  const enCuadro = new Map();
  const dentro = (id) => {
    if (!enCuadro.has(id)) {
      let si = false;
      for (let x = id; x != null && !si; x = padre.get(x)) si = porId.get(x).callFrame.functionName === 'MainLoop_runner';
      enCuadro.set(id, si);
    }
    return enCuadro.get(id);
  };
  const cuadros = [];
  let actual = null;
  let pendientes = [];
  let t = perfil.startTime;
  for (let i = 0; i < perfil.samples.length; i++) {
    t += perfil.timeDeltas[i];
    const ms = (perfil.timeDeltas[i + 1] ?? 0) / 1000;
    const id = perfil.samples[i];
    if (dentro(id)) {
      if (!actual) actual = { inicioMs: (t - perfil.startTime) / 1000, ms: 0, muestras: [] };
      for (const p of pendientes) {
        actual.ms += p.ms;
        actual.muestras.push(p.i);
      }
      pendientes = [];
      actual.ms += ms;
      actual.muestras.push(i);
    } else if (actual && porId.get(id).callFrame.functionName === '(garbage collector)') {
      pendientes.push({ i, ms });
    } else if (actual) {
      cuadros.push(actual);
      actual = null;
      pendientes = [];
    }
  }
  if (actual) cuadros.push(actual);
  return { cuadros, porId, padre };
}

// Los cuadros más largos, con su tiempo por sistema del PlayerLoop, por método de C# (IL2CPP los nombra
// «Clase_Metodo_m<hash>») y por función con más tiempo propio
export function cuadrosLargos(perfil, cuantos = 5, filas = 6) {
  const { cuadros, porId, padre } = cuadrosDeUnity(perfil);
  const ordenados = [...cuadros].sort((a, b) => b.ms - a.ms);
  const salida = [];
  if (!cuadros.length) return salida;
  const contar = (umbral) => cuadros.filter((c) => c.ms > umbral).length;
  salida.push(`  Cuadros de Unity en el perfil: ${cuadros.length}; de más de 33 ms: ${contar(33)}, de 50: ${contar(50)}, `
    + `de 100: ${contar(100)}.`);
  const metodoCs = /_m[0-9A-F]{8,}\b/;
  for (const c of ordenados.slice(0, cuantos)) {
    const sistemas = new Map();
    const metodos = new Map();
    const propio = new Map();
    for (const i of c.muestras) {
      const ms = (perfil.timeDeltas[i + 1] ?? 0) / 1000;
      const hoja = nombreDe(porId.get(perfil.samples[i]));
      propio.set(hoja, (propio.get(hoja) || 0) + ms);
      const vistas = new Set();
      for (let id = perfil.samples[i]; id != null; id = padre.get(id)) {
        const nombre = nombreDe(porId.get(id));
        if (vistas.has(nombre)) continue;
        vistas.add(nombre);
        if (/Registrator::Forward\(\)$/.test(nombre)) {
          const sistema = nombre.replace(/^.*::(\w+?)Registrator::Forward\(\)$/, '$1');
          sistemas.set(sistema, (sistemas.get(sistema) || 0) + ms);
        } else if (metodoCs.test(nombre)) {
          const corto = nombre.replace(/_m[0-9A-F]{8,}.*$/, '');
          metodos.set(corto, (metodos.get(corto) || 0) + ms);
        }
      }
    }
    const lista = (mapa) => [...mapa].sort((a, b) => b[1] - a[1]).slice(0, filas)
      .map(([n, ms]) => `${n.slice(0, 70)} ${ms.toFixed(1)}`).join(' · ');
    salida.push(`  Cuadro de ${c.ms.toFixed(1)} ms a los ${(c.inicioMs / 1000).toFixed(2)} s:`);
    salida.push(`    sistemas: ${lista(sistemas)}`);
    if (metodos.size) salida.push(`    C#: ${lista(metodos)}`);
    salida.push(`    propio: ${lista(propio)}`);
  }
  return salida;
}

export function resumirPerfilCpu(perfil, filas = 12, largos = 3) {
  const { propio, incluido, total } = tiemposPorFuncion(perfil);
  const linea = (nombre, ms) => `  ${ms.toFixed(0).padStart(6)} ms ${((100 * ms) / total).toFixed(1).padStart(5)} %  ${nombre.slice(0, 120)}`;
  const mayores = (mapa, filtro = () => true) => [...mapa].filter(([n]) => filtro(n)).sort((a, b) => b[1] - a[1]).slice(0, filas);
  const salida = [`  Muestreado: ${total.toFixed(0)} ms. Sin trabajo (idle): ${(propio.get('(idle)') || 0).toFixed(0)} ms; `
    + `recolector de JavaScript: ${(propio.get('(garbage collector)') || 0).toFixed(0)} ms.`];
  const sistemas = mayores(incluido, (n) => /Registrator::Forward\(\)$/.test(n));
  if (sistemas.length) {
    salida.push('  PlayerLoop de Unity, tiempo incluido por sistema:');
    for (const [n, ms] of sistemas) salida.push(linea(n.replace(/^.*::(\w+?)Registrator::Forward\(\)$/, '$1'), ms));
  }
  salida.push('  Tiempo propio por función:');
  for (const [n, ms] of mayores(propio, (n) => n !== '(idle)')) salida.push(linea(n, ms));
  if (largos > 0) salida.push(...cuadrosLargos(perfil, largos));
  return salida;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [archivo, filas, largos] = process.argv.slice(2);
  if (!archivo) {
    console.error('Uso: node scripts/lib/perfil-cpu.mjs <archivo.cpuprofile> [filas] [cuadros largos]');
    process.exit(2);
  }
  const perfil = JSON.parse(fs.readFileSync(archivo, 'utf8'));
  for (const l of resumirPerfilCpu(perfil, Number(filas) || 12, largos === undefined ? 3 : Number(largos))) console.log(l);
}
