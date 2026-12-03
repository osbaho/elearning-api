using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CArmSimulator.Audio;
using CArmSimulator.Core;
using CArmSimulator.Data;
using CArmSimulator.Minigames;
using CArmSimulator.Minigames.Module02;
using CArmSimulator.Minigames.Module03;
using CArmSimulator.Minigames.Module04;
using CArmSimulator.Minigames.Module05;
using CArmSimulator.UI;

namespace CArmSimulator.EditorTools
{
    /// <summary>
    /// Creates all 12 MinigameConfig ScriptableObjects for Modules 2–5,
    /// builds scenes Assets/Legado/Scenes/Modulo02.unity through Assets/Legado/Scenes/Modulo05.unity
    /// reusing the 3D OR rig/table/fluoroscopy camera from Modulo01,
    /// wires ModuleSceneHudController, and registers Modulo01..Modulo05 in Build Settings.
    /// </summary>
    public static class Modules2To5SceneBuilder
    {
        private const string ScriptableObjectsFolder = "Assets/Legado/ScriptableObjects";
        private const string ScenesFolder = "Assets/Legado/Scenes";
        private const string Module1ScenePath = "Assets/Legado/Scenes/Modulo01.unity";
        private const string RenderTexturePath = "Assets/Legado/Materials/RT_Fluoroscope.renderTexture";

        private struct PhaseSpec
        {
            public string assetName;
            public string minigameId;
            public string displayName;
            public string sceneName;
            public string description;
            public Type controllerType;
        }

        private struct ModuleSpec
        {
            public int moduleNumber;
            public string sceneName;
            public string hudTitle;
            public AnatomyType defaultAnatomy;
            public PhaseSpec[] phases;
        }

        private static ModuleSpec[] GetModuleSpecs() => new[]
        {
            new ModuleSpec
            {
                moduleNumber = 2,
                sceneName = "Modulo02",
                hudTitle = "MÓDULO 2: RIESGOS, DOSIS Y PROTECCIÓN",
                defaultAnatomy = AnatomyType.Femur,
                phases = new[]
                {
                    new PhaseSpec
                    {
                        assetName = "M02_MG1_DoseSentinel",
                        minigameId = "M02_MG1_DoseSentinel",
                        displayName = "Centinela Dosimétrico: Semáforo ALARA",
                        sceneName = "Modulo02",
                        description = "Supervisión de dosimetría activa, modo pulsado, ley 1/d² y umbral ICRP 118 para cristalino.",
                        controllerType = typeof(M02_MG1_DoseSentinel)
                    },
                    new PhaseSpec
                    {
                        assetName = "M02_MG2_ShieldInspector",
                        minigameId = "M02_MG2_ShieldInspector",
                        displayName = "Escáner de Blindaje: EPP, Gestación y DRF",
                        sceneName = "Modulo02",
                        description = "Inspección fluoroscópica de delantales, desinfección tiroidea, EPP gestacional y mantas DRF.",
                        controllerType = typeof(M02_MG2_ShieldInspector)
                    },
                    new PhaseSpec
                    {
                        assetName = "M02_MG3_ScatterZone5P",
                        minigameId = "M02_MG3_ScatterZone5P",
                        displayName = "Zona Segura 5-P: Scatter y Perímetro 2 m",
                        sceneName = "Modulo02",
                        description = "Ubicación en lado del intensificador, perímetro de 2 m, Checklist 5-P y alerta verbal de disparo.",
                        controllerType = typeof(M02_MG3_ScatterZone5P)
                    }
                }
            },
            new ModuleSpec
            {
                moduleNumber = 3,
                sceneName = "Modulo03",
                hudTitle = "MÓDULO 3: ANATOMÍA DEL FLUOROSCOPIO",
                defaultAnatomy = AnatomyType.Femur,
                phases = new[]
                {
                    new PhaseSpec
                    {
                        assetName = "M03_MG1_HardwareOptics",
                        minigameId = "M03_MG1_HardwareOptics",
                        displayName = "Arquitecto del Haz: FPD, Colimación y LIH",
                        sceneName = "Modulo03",
                        description = "Diagnóstico II vs FPD, colimación iris + Last Image Hold y compensación en arco no isocéntrico.",
                        controllerType = typeof(M03_MG1_HardwareOptics)
                    },
                    new PhaseSpec
                    {
                        assetName = "M03_MG2_ConsoleMaster",
                        minigameId = "M03_MG2_ConsoleMaster",
                        displayName = "Maestro de Consola: Pulsos, ABC y Pediatría",
                        sceneName = "Modulo03",
                        description = "Consola multi-marca, espaciador SSD, trampa metálica ABC / Metal Mode y protocolo pediátrico Image Gently.",
                        controllerType = typeof(M03_MG2_ConsoleMaster)
                    },
                    new PhaseSpec
                    {
                        assetName = "M03_MG3_KinematicsNavigator",
                        minigameId = "M03_MG3_KinematicsNavigator",
                        displayName = "Navegador 8-DoF: Frenos y Bucle Cerrado",
                        sceneName = "Modulo03",
                        description = "Palancas cromáticas, protección geométrica de manos y órdenes verbales estandarizadas.",
                        controllerType = typeof(M03_MG3_KinematicsNavigator)
                    }
                }
            },
            new ModuleSpec
            {
                moduleNumber = 4,
                sceneName = "Modulo04",
                hudTitle = "MÓDULO 4: PROYECCIONES MIEMBRO INFERIOR",
                defaultAnatomy = AnatomyType.Pelvis,
                phases = new[]
                {
                    new PhaseSpec
                    {
                        assetName = "M04_MG1_HipTractionAO3",
                        minigameId = "M04_MG1_HipTractionAO3",
                        displayName = "Estación Cadera (AO 3): Tracción y Centro-Centro",
                        sceneName = "Modulo04",
                        description = "Acceso a 45° en mesa de tracción, axial translateral segura y colocación Centro-Centro sin cut-out.",
                        controllerType = typeof(M04_MG1_HipTractionAO3)
                    },
                    new PhaseSpec
                    {
                        assetName = "M04_MG2_KneeLaserAlignment",
                        minigameId = "M04_MG2_KneeLaserAlignment",
                        displayName = "Ortogonalidad y Láser: Rodilla a 90°",
                        sceneName = "Modulo04",
                        description = "Uso selectivo del láser (Shuler 2013), superposición condilar y validación ortogonal a 90°.",
                        controllerType = typeof(M04_MG2_KneeLaserAlignment)
                    },
                    new PhaseSpec
                    {
                        assetName = "M04_MG3_AnkleMortise3D",
                        minigameId = "M04_MG3_AnkleMortise3D",
                        displayName = "Mortaja y Barrido 3D: Tobillo (AO 4)",
                        sceneName = "Modulo04",
                        description = "Proyección de mortaja (15°–20°), barrido rotacional CBCT 3D y detección de tornillo intraarticular.",
                        controllerType = typeof(M04_MG3_AnkleMortise3D)
                    }
                }
            },
            new ModuleSpec
            {
                moduleNumber = 5,
                sceneName = "Modulo05",
                hudTitle = "MÓDULO 5: PROYECCIONES MIEMBRO SUPERIOR Y COLUMNA",
                defaultAnatomy = AnatomyType.Shoulder,
                phases = new[]
                {
                    new PhaseSpec
                    {
                        assetName = "M05_MG1_ShoulderElbowViews",
                        minigameId = "M05_MG1_ShoulderElbowViews",
                        displayName = "Hombro y Codo Ortogonal: Grashey y 90°",
                        sceneName = "Modulo05",
                        description = "Proyección de Grashey (30°–45°), control dinámico calcar y lateral de codo sin colisión de gantry.",
                        controllerType = typeof(M05_MG1_ShoulderElbowViews)
                    },
                    new PhaseSpec
                    {
                        assetName = "M05_MG2_WristMiniCArmSafety",
                        minigameId = "M05_MG2_WristMiniCArmSafety",
                        displayName = "Muñeca y Manos Fuera del Haz: Mini C-Arm",
                        sceneName = "Modulo05",
                        description = "Control DRUJ/EPL, escafoides y bioseguridad en Mini C-Arm sin table effect ni guante plomado en el haz.",
                        controllerType = typeof(M05_MG2_WristMiniCArmSafety)
                    },
                    new PhaseSpec
                    {
                        assetName = "M05_MG3_SpineParallax3D",
                        minigameId = "M05_MG3_SpineParallax3D",
                        displayName = "Desafío Espinal 3D: Paralelaje y Pedículos",
                        sceneName = "Modulo05",
                        description = "Corrección de paralelaje vertebral, giro cefálico 90° (Lee 2012) y auditoría 3D pedicular O-Arm/CBCT.",
                        controllerType = typeof(M05_MG3_SpineParallax3D)
                    }
                }
            }
        };

        [MenuItem("CArm Simulator/2. Generar Escenas Módulos 2 a 5 (Modulo02..Modulo05)", false, 2)]
        public static void BuildAllFromMenu()
        {
            BuildAll(exitWhenDone: false);
        }

        public static void BuildAllBatch()
        {
            BuildAll(exitWhenDone: true);
        }

        private static void BuildAll(bool exitWhenDone)
        {
            try
            {
                if (!File.Exists(Module1ScenePath))
                {
                    throw new FileNotFoundException($"No se encontró la escena base {Module1ScenePath}");
                }

                EnsureFolder("Assets/Legado", "ScriptableObjects");
                EnsureFolder("Assets", "Scenes");

                var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(RenderTexturePath);
                var specs = GetModuleSpecs();
                var scenePathsForBuild = new List<string> { Module1ScenePath };

                foreach (var mod in specs)
                {
                    var configs = new MinigameConfig[3];
                    for (int i = 0; i < mod.phases.Length; i++)
                    {
                        configs[i] = CreateOrUpdateConfig(mod.phases[i]);
                    }

                    string scenePath = $"{ScenesFolder}/{mod.sceneName}.unity";
                    BuildModuleScene(mod, configs, rt, scenePath);
                    scenePathsForBuild.Add(scenePath);
                }

                UpdateBuildSettings(scenePathsForBuild);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log("[Modules2To5SceneBuilder] ✓ Todas las escenas (Modulo02..Modulo05) y 12 MinigameConfigs generados con éxito.");
                if (exitWhenDone) EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Modules2To5SceneBuilder] Error: {ex}");
                if (exitWhenDone) EditorApplication.Exit(1);
            }
        }

        private static MinigameConfig CreateOrUpdateConfig(PhaseSpec spec)
        {
            string assetPath = $"{ScriptableObjectsFolder}/{spec.assetName}.asset";
            var cfg = AssetDatabase.LoadAssetAtPath<MinigameConfig>(assetPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<MinigameConfig>();
                AssetDatabase.CreateAsset(cfg, assetPath);
            }

            cfg.minigameId = spec.minigameId;
            cfg.displayName = spec.displayName;
            cfg.description = spec.description;
            cfg.sceneName = spec.sceneName;
            cfg.maxScore = 100;
            cfg.passScorePercent = 70f;
            // Módulos 3-5: cada partida recorre el procedimiento con 3 casos clínicos (2026-12-02): 8 minutos.
            // El módulo 2 ya tenía 3 casos por fase y conserva sus 5 minutos.
            cfg.timeLimit = spec.sceneName == "Modulo02" ? 300f : 480f;
            cfg.feedbackPass = "¡Excelente! Has demostrado dominio clínico y dosimétrico en esta fase.";
            cfg.feedbackFail = "No se alcanzó el umbral mínimo del 70%. Repasa la guía de la Dra. Nova y vuelve a intentarlo.";

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static void BuildModuleScene(ModuleSpec mod, MinigameConfig[] configs, RenderTexture rt, string targetScenePath)
        {
            // Open clean base Modulo01 scene and adapt for module N
            var scene = EditorSceneManager.OpenScene(Module1ScenePath, OpenSceneMode.Single);

            // 1. Remove Module 1 Canvas, Module 1 controllers & DontDestroyOnLoad container from cloned base
            var oldCanvas = GameObject.Find("UI_Master_Canvas");
            if (oldCanvas != null) UnityEngine.Object.DestroyImmediate(oldCanvas);

            var oldModuleCanvas = GameObject.Find("Module_Master_Canvas");
            if (oldModuleCanvas != null) UnityEngine.Object.DestroyImmediate(oldModuleCanvas);

            var oldMgr = GameObject.Find("Managers_And_Controllers");
            if (oldMgr != null) UnityEngine.Object.DestroyImmediate(oldMgr);

            var oldCoreGm = GameObject.Find("Core_GameManager");
            if (oldCoreGm != null) UnityEngine.Object.DestroyImmediate(oldCoreGm);

            var oldCoreSfx = GameObject.Find("Core_AudioSFXManager");
            if (oldCoreSfx != null) UnityEngine.Object.DestroyImmediate(oldCoreSfx);

            var oldRuntimeHost = GameObject.Find("Module_Runtime_Host");
            if (oldRuntimeHost != null) UnityEngine.Object.DestroyImmediate(oldRuntimeHost);

            // GameManager y AudioSFXManager en GameObjects independientes: así, si GameManager.Awake()
            // destruye un duplicado al venir desde Modulo01 (DontDestroyOnLoad), NO elimina el HUD ni los minijuegos.
            var coreGmGo = new GameObject("Core_GameManager");
            var gm = coreGmGo.AddComponent<GameManager>();
            var soGm = new SerializedObject(gm);
            var configsProp = soGm.FindProperty("minigameConfigs");
            if (configsProp != null)
            {
                configsProp.arraySize = 3;
                for (int i = 0; i < 3; i++)
                    configsProp.GetArrayElementAtIndex(i).objectReferenceValue = configs[i];
                soGm.ApplyModifiedProperties();
            }

            var coreSfxGo = new GameObject("Core_AudioSFXManager");
            coreSfxGo.AddComponent<AudioSFXManager>();

            var runtimeHost = new GameObject("Module_Runtime_Host");

            // 2. Add Module N's 3 MinigameBase controllers & wire their configs
            var controllers = new MinigameBase[3];
            for (int i = 0; i < 3; i++)
            {
                var comp = runtimeHost.AddComponent(mod.phases[i].controllerType) as MinigameBase;
                controllers[i] = comp;

                var soComp = new SerializedObject(comp);
                var cfgProp = soComp.FindProperty("config");
                if (cfgProp != null)
                {
                    cfgProp.objectReferenceValue = configs[i];
                    soComp.ApplyModifiedProperties();
                }
            }

            // 3. Configure C-Arm upright (tube under table) & default anatomy for modules 2-5
            var arcIsocenter = GameObject.Find("Brazo_Orbital_Isocentro");
            if (arcIsocenter != null)
            {
                arcIsocenter.transform.localEulerAngles = Vector3.zero;
            }

            var anatMgr = UnityEngine.Object.FindAnyObjectByType<AnatomicalTargetManager>();
            if (anatMgr != null)
            {
                anatMgr.SetAnatomy(mod.defaultAnatomy, animate: false);
            }

            // 4. Add & wire ModuleSceneHudController
            var hud = runtimeHost.AddComponent<ModuleSceneHudController>();
            var soHud = new SerializedObject(hud);
            soHud.FindProperty("moduleNumber").intValue = mod.moduleNumber;
            soHud.FindProperty("moduleTitle").stringValue = mod.hudTitle;
            soHud.FindProperty("singlePhaseWebMode").boolValue = true;
            soHud.FindProperty("defaultStartPhase").intValue = 1;
            soHud.FindProperty("fluoroscopeRenderTexture").objectReferenceValue = rt;
            soHud.FindProperty("phase1Controller").objectReferenceValue = controllers[0];
            soHud.FindProperty("phase2Controller").objectReferenceValue = controllers[1];
            soHud.FindProperty("phase3Controller").objectReferenceValue = controllers[2];
            soHud.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, targetScenePath);
            Debug.Log($"[Modules2To5SceneBuilder] Escena '{targetScenePath}' guardada correctamente.");
        }

        private static void UpdateBuildSettings(List<string> requiredScenes)
        {
            var buildScenes = new List<EditorBuildSettingsScene>();
            foreach (var path in requiredScenes)
            {
                if (File.Exists(path))
                {
                    buildScenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }
            EditorBuildSettings.scenes = buildScenes.ToArray();
        }

        private static void EnsureFolder(string parent, string folderName)
        {
            string full = $"{parent}/{folderName}";
            if (!AssetDatabase.IsValidFolder(full))
            {
                AssetDatabase.CreateFolder(parent, folderName);
            }
        }
    }
}
