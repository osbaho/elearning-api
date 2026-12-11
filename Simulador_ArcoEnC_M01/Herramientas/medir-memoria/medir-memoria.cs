// Plantilla de medir-memoria.sh (se evalúa con `unity command eval_file` y la escena Simulador en Play).
// Lanza el paso __PASO__ desde el menú de pruebas, lo hace jugar por PuenteDePruebas y graba con el Profiler cada
// GC.Alloc del hilo principal con su pila administrada (modo GCAlloc). Agrupa por el método que pide la memoria y
// los dos primeros métodos del juego (Assembly-CSharp) que lo llaman; ignora lo que pide el propio puente.
// Escribe __SALIDA__ cada segundo y al salir de Play.
string paso = "__PASO__";
string salida = @"__SALIDA__";
var cascaron = UnityEngine.Object.FindAnyObjectByType<ArcoC.Simulador.Nucleo.Cascaron>();
var puente = UnityEngine.Object.FindAnyObjectByType<ArcoC.Simulador.Nucleo.PuenteDePruebas>();
var entrada = ArcoC.Simulador.Nucleo.RegistroDeJuegos.Buscar(paso);
if (cascaron == null || puente == null || entrada == null) return "falta cascaron/puente/entrada";

UnityEditorInternal.ProfilerDriver.enabled = false;
UnityEditorInternal.ProfilerDriver.ClearAllFrames();
UnityEditorInternal.ProfilerDriver.memoryRecordMode = UnityEditorInternal.ProfilerMemoryRecordMode.GCAlloc;
UnityEditorInternal.ProfilerDriver.enabled = true;
typeof(ArcoC.Simulador.Nucleo.Cascaron)
    .GetMethod("Lanzar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
    .Invoke(cascaron, new object[] { entrada });

var porClave = new System.Collections.Generic.Dictionary<string, long[]>(); // cuadros, bytes, veces
var nombres = new System.Collections.Generic.Dictionary<ulong, string>();
var tocadas = new System.Collections.Generic.HashSet<string>();
var direcciones = new System.Collections.Generic.List<ulong>();
long cuadros = 0, cuadrosConGcDelJuego = 0;
int siguiente = -1, perdidos = 0;
double proximaEscritura = 0;
bool terminado = false;

System.Action escribir = () =>
{
    var sb = new System.Text.StringBuilder();
    sb.AppendLine($"paso={paso} cuadros={cuadros} cuadrosConGcDelJuego={cuadrosConGcDelJuego} perdidos={perdidos} terminado={terminado}");
    var claves = new System.Collections.Generic.List<string>(porClave.Keys);
    claves.Sort((a, b) => porClave[b][0] != porClave[a][0] ? porClave[b][0].CompareTo(porClave[a][0]) : porClave[b][1].CompareTo(porClave[a][1]));
    foreach (var k in claves) sb.AppendLine($"{porClave[k][0]}\t{porClave[k][1]}\t{porClave[k][2]}\t{k}");
    System.IO.File.WriteAllText(salida, sb.ToString());
};

UnityEditor.EditorApplication.CallbackFunction cb = null;
cb = () =>
{
    int primero = UnityEditorInternal.ProfilerDriver.firstFrameIndex;
    int ultimo = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
    if (siguiente < 0) siguiente = primero;
    if (primero >= 0 && siguiente < primero) { perdidos += primero - siguiente; siguiente = primero; }
    for (; siguiente >= 0 && siguiente <= ultimo; siguiente++)
    {
        using (var v = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(siguiente, 0))
        {
            if (v == null || !v.valid) continue;
            cuadros++;
            int gc = v.GetMarkerId("GC.Alloc");
            tocadas.Clear();
            bool delJuego = false;
            for (int i = 0; i < v.sampleCount; i++)
            {
                if (v.GetSampleMarkerId(i) != gc) continue;
                v.GetSampleCallstack(i, direcciones);
                string quien = null, juego1 = null, juego2 = null;
                bool puenteEnPila = false;
                foreach (var d in direcciones)
                {
                    if (!nombres.TryGetValue(d, out var n))
                    {
                        var mi = v.ResolveMethodInfo(d);
                        n = string.IsNullOrEmpty(mi.methodName) ? "" : mi.methodName + (mi.sourceFileLine > 0 ? ":" + mi.sourceFileLine : "");
                        nombres[d] = n;
                    }
                    if (n.Length == 0) continue;
                    if (n.Contains("PuenteDePruebas")) { puenteEnPila = true; break; }
                    if (quien == null) quien = n;
                    if (n.StartsWith("Assembly-CSharp.dll!"))
                    {
                        if (juego1 == null) juego1 = n; else if (juego2 == null) { juego2 = n; }
                    }
                }
                if (puenteEnPila || juego1 == null) continue; // del puente, del motor o del editor
                delJuego = true;
                string clave = (quien == juego1 ? "" : quien + " ← ") + juego1 + (juego2 != null ? " ← " + juego2 : "");
                clave = clave.Replace("Assembly-CSharp.dll!", "").Replace("mscorlib.dll!", "");
                if (!porClave.TryGetValue(clave, out var datos)) porClave[clave] = datos = new long[3];
                long b = 0;
                try { b = v.GetSampleMetadataAsLong(i, 0); } catch { }
                datos[1] += b;
                datos[2]++;
                if (tocadas.Add(clave)) datos[0]++;
            }
            if (delJuego) cuadrosConGcDelJuego++;
        }
    }
    double ahora = UnityEditor.EditorApplication.timeSinceStartup;
    if (!UnityEditor.EditorApplication.isPlaying)
    {
        terminado = true;
        UnityEditor.EditorApplication.update -= cb;
        UnityEditorInternal.ProfilerDriver.memoryRecordMode = UnityEditorInternal.ProfilerMemoryRecordMode.None;
        escribir();
        return;
    }
    if (ahora >= proximaEscritura) { proximaEscritura = ahora + 1.0; escribir(); }
};
UnityEditor.EditorApplication.update += cb;
puente.Jugar("");
return $"midiendo {paso} con pilas";
