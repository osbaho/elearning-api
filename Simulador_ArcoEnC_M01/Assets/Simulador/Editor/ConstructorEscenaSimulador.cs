using System.Collections.Generic;
using System.Linq;
using ArcoC.Simulador.Nucleo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace ArcoC.Simulador.EditorTools
{
    /// <summary>
    /// Crea la escena única Assets/Simulador/Simulador.unity (cámara, EventSystem y Cascaron) y la deja
    /// primera en Build Settings: así es la escena inicial del build y decide si abrir un minijuego nuevo o
    /// la escena antigua del paso. Las escenas ModuloNN siguen en el build como respaldo hasta la etapa F5.
    ///
    /// Batch: Unity -batchmode -projectPath … -executeMethod ArcoC.Simulador.EditorTools.ConstructorEscenaSimulador.Construir -quit
    /// </summary>
    public static class ConstructorEscenaSimulador
    {
        public const string RutaEscena = "Assets/Simulador/Simulador.unity";

        [MenuItem("ArcoC/Simulador/Construir escena única")]
        public static void Construir()
        {
            var escena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camara = new GameObject("Camara", typeof(Camera), typeof(AudioListener));
            var cam = camara.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.06f, 0.09f, 1f);
            cam.orthographic = true;
            camara.tag = "MainCamera";

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            new GameObject("Cascaron", typeof(Cascaron));

            EditorSceneManager.SaveScene(escena, RutaEscena);
            AgregarPrimeraEnBuild();
            AssetDatabase.SaveAssets();
            Debug.Log($"[ConstructorEscenaSimulador] Escena guardada en {RutaEscena} y puesta primera en Build Settings.");
        }

        private static void AgregarPrimeraEnBuild()
        {
            var lista = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(RutaEscena, true) };
            lista.AddRange(EditorBuildSettings.scenes.Where(s => s.path != RutaEscena));
            EditorBuildSettings.scenes = lista.ToArray();
        }
    }
}
