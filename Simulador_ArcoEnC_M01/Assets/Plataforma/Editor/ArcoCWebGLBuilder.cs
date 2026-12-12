using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CArmSimulator.EditorTools
{
    /// <summary>
    /// Genera el build WebGL directamente en la carpeta pública de la plataforma ArcoC
    /// (monorepo elearning-api): ArcoC/client/public/webgl → servido en /webgl/index.html.
    ///
    /// Desde el Editor: menú CArm → Build WebGL para ArcoC (producción) o
    /// CArm → Build WebGL de desarrollo (Profiler), que va a Builds/WebGL-Dev y no toca la plataforma.
    /// Por línea de comandos:
    ///   Unity.exe -batchmode -quit -projectPath &lt;Simulador_ArcoEnC_M01&gt; -buildTarget WebGL
    ///             -executeMethod CArmSimulator.EditorTools.ArcoCWebGLBuilder.BuildBatch -logFile build.log
    ///   (BuildDevelopmentBatch para el build de desarrollo)
    ///
    /// Ajustes del build de producción (PLAN_DE_MEJORAS.md U4 y U6):
    ///   - Debug.Log y Debug.LogWarning sin pila de llamadas: capturarla cuesta en cada mensaje y en
    ///     el navegador nadie la lee. Error, Assert y Exception la conservan. Se aplica solo durante
    ///     el build y luego se restaura, así el Editor y el build de desarrollo siguen con la pila.
    ///   - Recorte de código (managed stripping) en «Medium» para WebGL, fijado en ProjectSettings.
    ///     Assets/link.xml preserva entero el código del simulador (Assembly-CSharp), que se usa por
    ///     reflexión (JsonUtility, SendMessage desde la página): solo se recortan motor y bibliotecas.
    ///   - Nombres de archivo con hash (ProjectSettings, U7): Caddy los sirve como inmutables.
    ///   - Emscripten en «Disk Size with LTO» y el compilador de C++ en «Master» (2026-12-11): lo que la
    ///     documentación de Unity recomienda para publicar. La optimización de Emscripten se guarda por
    ///     máquina (Library/, «Build Times» por defecto), así que el builder la fija en cada build.
    ///
    /// Cada build conserva el otro (producción o desarrollo): Unity borra los archivos de Build/ del build
    /// WebGL anterior aunque esté en otra carpeta, y un build de desarrollo dejaba la plataforma sin el de
    /// producción (2026-12-11). Se copia el otro build antes y se reponen los archivos que falten.
    /// </summary>
    public static class ArcoCWebGLBuilder
    {
        private const string ArcoCPublicRelativePath = "../ArcoC/client/public";
        private const string OutputFolderName = "webgl";
        private const string DevelopmentOutputRelativePath = "Builds/WebGL-Dev";

        private static readonly LogType[] QuietLogTypes = { LogType.Log, LogType.Warning };

        [MenuItem("CArm/Build WebGL para ArcoC")]
        public static void BuildFromMenu()
        {
            Build(development: false, exitWhenDone: false);
        }

        [MenuItem("CArm/Build WebGL de desarrollo (Profiler)")]
        public static void BuildDevelopmentFromMenu()
        {
            Build(development: true, exitWhenDone: false);
        }

        public static void BuildBatch()
        {
            Build(development: false, exitWhenDone: true);
        }

        public static void BuildDevelopmentBatch()
        {
            Build(development: true, exitWhenDone: true);
        }

        private static void Build(bool development, bool exitWhenDone)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string publicDir = Path.GetFullPath(Path.Combine(projectRoot, ArcoCPublicRelativePath));
            string developmentDir = Path.Combine(projectRoot, DevelopmentOutputRelativePath);
            string productionDir = Path.Combine(publicDir, OutputFolderName);
            if (!development && !Directory.Exists(publicDir))
            {
                Fail($"No se encontró {publicDir}. Abre el proyecto Unity desde el monorepo elearning-api (carpeta Simulador_ArcoEnC_M01).", exitWhenDone);
                return;
            }
            string outputDir = development ? developmentDir : productionDir;
            string otherDir = development ? productionDir : developmentDir;

            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && File.Exists(s.path))
                .Select(s => s.path)
                .ToArray();
            if (scenes.Length == 0)
            {
                Fail("No hay escenas habilitadas en Build Settings.", exitWhenDone);
                return;
            }

            // Limpia el build anterior (solo si parece un build WebGL) para no dejar archivos huérfanos;
            // con nombres con hash, cada build deja archivos nuevos y los viejos sobrarían
            if (Directory.Exists(outputDir))
            {
                bool looksLikeWebGlBuild = File.Exists(Path.Combine(outputDir, "index.html")) || Directory.Exists(Path.Combine(outputDir, "Build"));
                if (!looksLikeWebGlBuild)
                {
                    Fail($"{outputDir} existe pero no parece un build WebGL; no se borrará.", exitWhenDone);
                    return;
                }
                Directory.Delete(outputDir, true);
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputDir,
                target = BuildTarget.WebGL,
                options = development
                    ? BuildOptions.Development | BuildOptions.ConnectWithProfiler
                    : BuildOptions.None
            };

            // U4: sin pila en Log y Warning solo en el build de producción; se restaura al terminar
            var previousStackTraces = QuietLogTypes.ToDictionary(t => t, PlayerSettings.GetStackTraceLogType);
            if (!development)
            {
                foreach (LogType type in QuietLogTypes) PlayerSettings.SetStackTraceLogType(type, StackTraceLogType.None);
            }

            // Descarga más chica (2026-12-02): Brotli precomprimido en lugar de archivos sin comprimir que
            // Caddy volvía a comprimir en cada descarga. Con la descompresión de respaldo, el build funciona
            // también donde nadie envía Content-Encoding: br (el servidor de desarrollo de Next); en
            // producción Caddy envía la cabecera y el navegador descomprime de forma nativa (deploy/Caddyfile).
            // IL2CPP «Optimize Size» en producción achica el .wasm. Todo se restaura al terminar.
            var previousCompression = PlayerSettings.WebGL.compressionFormat;
            bool previousFallback = PlayerSettings.WebGL.decompressionFallback;
            var previousCodeGeneration = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.WebGL);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            if (!development) PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSize);
            // Unity 6.6: la variante del código administrado reemplaza a DEVELOPMENT_BUILD. Producción va en
            // Release (sin Log.Info/Warn); desarrollo, en Instrumented (los trae, con los marcadores del Profiler)
            var previousVariant = PlayerSettings.GetManagedCodeVariant(NamedBuildTarget.WebGL);
            PlayerSettings.SetManagedCodeVariant(NamedBuildTarget.WebGL,
                development ? ManagedCodeVariant.Instrumented : ManagedCodeVariant.Release);
            // Optimización del .wasm (2026-12-11): sin fijarla, producción salía con «Build Times», la de esta
            // máquina, que compila rápido pero deja el código más grande y más lento. Desarrollo sigue con la
            // de la máquina, para compilar rápido.
            var previousCompilerConfiguration = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL);
            object previousWasmOptimization = null;
            if (!development)
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, Il2CppCompilerConfiguration.Master);
                previousWasmOptimization = SetWasmCodeOptimization("DiskSizeLTO");
            }

            string otherBackup = null;
            BuildReport report;
            try
            {
                otherBackup = BackUpOtherBuild(otherDir, projectRoot);
                Debug.Log($"[ArcoCWebGLBuilder] {(development ? "Desarrollo" : "Producción")} · stripping {PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.WebGL)} · wasm {CurrentWasmCodeOptimization()} · C++ {PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL)} · escenas: {string.Join(", ", scenes)} → {outputDir}");
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                foreach (var entry in previousStackTraces) PlayerSettings.SetStackTraceLogType(entry.Key, entry.Value);
                PlayerSettings.WebGL.compressionFormat = previousCompression;
                PlayerSettings.WebGL.decompressionFallback = previousFallback;
                PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, previousCodeGeneration);
                PlayerSettings.SetManagedCodeVariant(NamedBuildTarget.WebGL, previousVariant);
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, previousCompilerConfiguration);
                if (previousWasmOptimization != null) SetWasmCodeOptimization(previousWasmOptimization.ToString());
                // BuildPlayer guarda ProjectSettings.asset con los valores del build; sin esto el archivo
                // queda con ellos (Brotli, Optimize Size, sin pilas) hasta el próximo guardado del editor
                AssetDatabase.SaveAssets();
                RestoreOtherBuild(otherBackup, otherDir);
            }

            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                // summary.totalSize llega en 0 para WebGL en Unity 6: el total se suma desde Build/
                long buildBytes = LogBuildFileSizes(outputDir);
                Debug.Log($"[ArcoCWebGLBuilder] Build OK: {buildBytes / (1024f * 1024f):F1} MB en Build/ ({summary.totalTime.TotalMinutes:F1} min) → {outputDir}");
                if (exitWhenDone) EditorApplication.Exit(0);
            }
            else
            {
                Fail($"Build {summary.result} con {summary.totalErrors} error(es). Revisa el log.", exitWhenDone);
            }
        }

        /// <summary>Tamaño de cada archivo de Build/: lo que descarga el navegador (ya comprimido con Brotli).</summary>
        private static long LogBuildFileSizes(string outputDir)
        {
            string buildDir = Path.Combine(outputDir, "Build");
            if (!Directory.Exists(buildDir)) return 0;
            long total = 0;
            foreach (string file in Directory.GetFiles(buildDir).OrderBy(f => f))
            {
                long bytes = new FileInfo(file).Length;
                total += bytes;
                Debug.Log($"[ArcoCWebGLBuilder]   {Path.GetFileName(file)}: {bytes / 1024f:F0} KB");
            }
            return total;
        }

        /// <summary>
        /// Copia el otro build (si existe) a Temp/ antes de compilar: Unity borra los archivos de Build/ del
        /// build WebGL anterior aunque esté en otra carpeta. Devuelve la carpeta de la copia, o null.
        /// </summary>
        private static string BackUpOtherBuild(string otherDir, string projectRoot)
        {
            if (!Directory.Exists(Path.Combine(otherDir, "Build"))) return null;
            string backup = Path.Combine(projectRoot, "Temp", "ArcoCWebGLBuilder-otro-build");
            if (Directory.Exists(backup)) Directory.Delete(backup, true);
            CopyMissingFiles(otherDir, backup);
            return backup;
        }

        /// <summary>Repone los archivos del otro build que el build borró, y quita la copia.</summary>
        private static void RestoreOtherBuild(string backup, string otherDir)
        {
            if (backup == null) return;
            try
            {
                int restored = CopyMissingFiles(backup, otherDir);
                if (restored > 0)
                    Debug.Log($"[ArcoCWebGLBuilder] Repuestos {restored} archivo(s) del otro build en {otherDir}: Unity los borra al compilar en otra carpeta.");
                Directory.Delete(backup, true);
            }
            catch (IOException e)
            {
                // No tapa el resultado del build: la copia queda en Temp/ para reponerla a mano
                Debug.LogError($"[ArcoCWebGLBuilder] No se pudo reponer el otro build en {otherDir} ({e.Message}). La copia está en {backup}.");
            }
        }

        /// <summary>Copia de origen a destino los archivos que no estén en destino. Devuelve cuántos copió.</summary>
        private static int CopyMissingFiles(string source, string destination)
        {
            int copied = 0;
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(destination, Path.GetRelativePath(source, file));
                if (File.Exists(target)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
                copied++;
            }
            return copied;
        }

        // UnityEditor.WebGL.UserBuildSettings vive en el módulo WebGL del editor (UnityEditor.WebGL.Extensions):
        // por reflexión, el proyecto compila también en una máquina sin ese módulo
        private static PropertyInfo WasmCodeOptimizationProperty() =>
            System.Type.GetType("UnityEditor.WebGL.UserBuildSettings, UnityEditor.WebGL.Extensions")
                ?.GetProperty("codeOptimization", BindingFlags.Public | BindingFlags.Static);

        /// <summary>Fija la optimización del .wasm (un nombre de WasmCodeOptimization) y devuelve la que había.</summary>
        private static object SetWasmCodeOptimization(string value)
        {
            var property = WasmCodeOptimizationProperty();
            if (property == null)
            {
                Debug.LogWarning("[ArcoCWebGLBuilder] No se encontró UserBuildSettings.codeOptimization: el build usa la optimización de esta máquina.");
                return null;
            }
            object previous = property.GetValue(null);
            try
            {
                property.SetValue(null, System.Enum.Parse(property.PropertyType, value));
            }
            catch (System.ArgumentException)
            {
                // Otra versión de Unity sin ese valor: el build sigue con la optimización que había
                Debug.LogWarning($"[ArcoCWebGLBuilder] Esta versión de Unity no tiene la optimización «{value}»: el build usa «{previous}».");
                return null;
            }
            return previous;
        }

        private static string CurrentWasmCodeOptimization() =>
            WasmCodeOptimizationProperty()?.GetValue(null)?.ToString() ?? "desconocida";

        private static void Fail(string message, bool exitWhenDone)
        {
            Debug.LogError($"[ArcoCWebGLBuilder] {message}");
            if (exitWhenDone) EditorApplication.Exit(1);
        }
    }
}
