using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module04
{
    public enum AnkleMortiseStep
    {
        Step1_MortiseRotation,
        Step2_Cbct3DSweep,
        Step3_MprIntraArticularScrew
    }

    /// <summary>Caso clínico de Mortaja y Barrido 3D (lo sortea la plataforma; banco m4_s3.json).</summary>
    [Serializable]
    public class AnkleMortiseCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Lo que muestran los cortes MPR del barrido 3D (texto que lee el estudiante).</summary>
        public string mprFinding;
        /// <summary>Articulación invadida por un tornillo: "subastragalina", "tibioastragalina" o "ninguna".</summary>
        public string invadedJoint;
    }

    /// <summary>
    /// Module 4 - Minigame 3 (Phase 3): "Mortaja y Barrido 3D" (M04_MG3_AnkleMortise3D)
    ///
    /// Osteosíntesis de tobillo, sindesmosis (AO 4) y control 3D CBCT de pilón/calcáneo. 3 casos por partida:
    ///   1. Láser entre maléolos y rotación interna 15°-20° para la mortaja verdadera.
    ///   2. Barrido CBCT 3D (180°-200°) tras verificar el despeje de obstáculos (el 2D oculta invasiones).
    ///   3. Auditoría de los cortes MPR: según lo que muestran, señalar el tornillo y la articulación que
    ///      invade, o aprobar y cerrar si no invade ninguna (cambia con el caso).
    /// Puntaje: 10 por paso (3 casos × 3 pasos = 90) + 10 sin errores.
    /// </summary>
    public class M04_MG3_AnkleMortise3D : MinigameBase
    {
        private const int PTS_STEP_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;
        public const string JointNone = "ninguna";

        [Serializable] private class CaseList { public AnkleMortiseCase[] cases; }

        private AnkleMortiseCase[] cases = Array.Empty<AnkleMortiseCase>();
        private int caseIndex;
        private bool laserCenteredMalleoli = false;
        private float ankleInternalRotationDeg = 0f;
        private bool obstaclesClearedFor3D = false;
        private bool cbctScanCompleted = false;
        private int totalErrorsInRun = 0;

        public AnkleMortiseStep CurrentStep { get; private set; } = AnkleMortiseStep.Step1_MortiseRotation;
        public float AnkleInternalRotationDeg => ankleInternalRotationDeg;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public AnkleMortiseCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;

        public event Action<AnkleMortiseStep> OnStepChanged;
        public event Action<bool, string> OnAnkleEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<AnkleMortiseCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new AnkleMortiseCase { id = "sin_caso", title = "Caso de práctica", context = "", mprFinding = "Un tornillo atraviesa la carilla posterior del calcáneo.", invadedJoint = "subastragalina" } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            laserCenteredMalleoli = false;
            ankleInternalRotationDeg = 0f;
            obstaclesClearedFor3D = false;
            cbctScanCompleted = false;
            CurrentStep = AnkleMortiseStep.Step1_MortiseRotation;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Paso 1: láser entre maléolos y mortaja 15°-20° ─────────────────

        public void CenterLaserBetweenMalleoli()
        {
            laserCenteredMalleoli = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetAnkleInternalRotation(float degrees)
        {
            ankleInternalRotationDeg = Mathf.Clamp(degrees, 0f, 40f);
        }

        public void EvaluateSyndesmosisMortise()
        {
            if (CurrentStep != AnkleMortiseStep.Step1_MortiseRotation) return;
            if (!laserCenteredMalleoli)
            {
                OnAnkleEvaluated?.Invoke(false, "Dra. Nova: Centra primero el haz con la cruz láser entre ambos maléolos.");
                return;
            }
            if (!OrthopedicViewEvaluator.IsAnkleMortiseAngleValid(ankleInternalRotationDeg))
            {
                RegisterFailure("AM_INVALID_MORTISE_ANGLE",
                    "Evaluó la sindesmosis con AP pura (0°) o rotación fuera del rango 15°-20°.",
                    $"Dra. Nova: Rotación inválida ({ankleInternalRotationDeg:F0}°). La mortaja exige rotación interna de 15° a 20° para abrir el espacio claro sindesmótico.");
                return;
            }
            PassStep(AnkleMortiseStep.Step2_Cbct3DSweep, "OK: Proyección de mortaja (15°-20°) obtenida.");
        }

        // ── Paso 2: barrido CBCT 3D (180°-200°) ─────────────────────────────

        public void Verify3DObstacleClearance(bool cleared)
        {
            obstaclesClearedFor3D = cleared;
        }

        public void RunCbct3DSweep(bool trust2DOnlyInstead)
        {
            if (CurrentStep != AnkleMortiseStep.Step2_Cbct3DSweep) return;

            if (trust2DOnlyInstead)
            {
                RegisterFailure("AM_TRUSTED_2D",
                    "Validó una fractura articular solo con control 2D, sin el barrido CBCT 3D.",
                    "Dra. Nova: En fracturas articulares de calcáneo o pilón tibial, el 2D oculta invasiones articulares. Ejecuta el barrido CBCT 3D.");
                return;
            }

            if (!obstaclesClearedFor3D)
            {
                OnAnkleEvaluated?.Invoke(false, "Dra. Nova: Verifica el despeje de obstáculos alrededor de la mesa antes de iniciar el giro 3D (180°-200°).");
                return;
            }

            cbctScanCompleted = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            PassStep(AnkleMortiseStep.Step3_MprIntraArticularScrew, "OK: Barrido CBCT 3D (180°-200°) completado. Revisa los cortes MPR.");
        }

        // ── Paso 3: auditoría de los cortes MPR ─────────────────────────────

        /// <summary>joint = articulación señalada ("subastragalina", "tibioastragalina") o "ninguna" para aprobar y cerrar.</summary>
        public void SubmitMprScrewAudit(string joint)
        {
            if (CurrentStep != AnkleMortiseStep.Step3_MprIntraArticularScrew || !cbctScanCompleted) return;

            string expected = string.IsNullOrEmpty(CurrentCase.invadedJoint) ? JointNone : CurrentCase.invadedJoint;
            string chosen = string.IsNullOrEmpty(joint) ? JointNone : joint;
            if (!string.Equals(chosen, expected, StringComparison.OrdinalIgnoreCase))
            {
                if (expected == JointNone)
                {
                    RegisterFailure("AM_FALSE_INTRAARTICULAR",
                        $"Señaló un tornillo en la articulación {chosen} que los cortes MPR mostraban extraarticular.",
                        "Dra. Nova: Revisa los cortes de nuevo: ningún tornillo invade una articulación. Retirar un tornillo bien puesto alarga la cirugía sin beneficio.");
                }
                else if (chosen == JointNone)
                {
                    RegisterFailure("AM_MISSED_3D_SCREW",
                        $"Cerró piel con un tornillo que invadía la articulación {expected}.",
                        $"Dra. Nova: ¡Invasión articular pasada por alto! Los cortes MPR muestran un tornillo en la articulación {expected}: retíralo antes de cerrar.");
                }
                else
                {
                    RegisterFailure("AM_WRONG_JOINT",
                        $"Señaló la articulación {chosen}; el tornillo invadía la {expected}.",
                        "Dra. Nova: Vuelve a leer el corte: identifica qué carilla articular atraviesa la punta del tornillo.");
                }
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            OnAnkleEvaluated?.Invoke(true, expected == JointNone
                ? "OK: Ningún tornillo invade una articulación. Cierre de piel aprobado."
                : $"OK: Tornillo en la articulación {expected} retirado antes de cerrar piel.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(AnkleMortiseStep next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            CurrentStep = next;
            OnStepChanged?.Invoke(CurrentStep);
            OnAnkleEvaluated?.Invoke(true, message);
        }

        private void RegisterFailure(string code, string logMessage, string novaFeedback)
        {
            totalErrorsInRun++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayWarningScatter();

            // Modo tutor al tercer error (decisión del 2026-12-02)
            if (failedAttemptsCount >= 2)
            {
                failedAttemptsCount++;
                RecordError(10, code, logMessage);
                TriggerTutorRescue(
                    "RESCATE CLÍNICO - MORTAJA Y BARRIDO 3D\n\n" +
                    "- Paso 1: Centra el láser entre maléolos y rota el tobillo 15°-20° internos.\n" +
                    "- Paso 2: Verifica despeje de obstáculos e inicia el barrido CBCT 3D (180°-200°).\n" +
                    "- Paso 3: Lee los cortes MPR: señala la articulación que invade la punta del tornillo, o aprueba si no invade ninguna.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnAnkleEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
