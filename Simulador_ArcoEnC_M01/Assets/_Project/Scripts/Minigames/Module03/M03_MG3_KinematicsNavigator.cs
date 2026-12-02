using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module03
{
    public enum KinematicsMission
    {
        Mission1_ColorBrakesAndClearance,
        Mission2_GeometricHandProtection,
        Mission3_ClosedLoop6Shots
    }

    /// <summary>Caso clínico del Navegador 8-DOF (lo sortea la plataforma; banco m3_s3.json).</summary>
    [Serializable]
    public class KinematicsClinicalCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Movimiento que necesita la maniobra: OrbitalRotation, WigWagSwivel, HorizontalExtension o VerticalElevation.</summary>
        public string requiredAxis;
        /// <summary>Descripción del movimiento pedido (la ve el estudiante).</summary>
        public string axisNeed;
        /// <summary>Lado donde trabajan las manos del cirujano: "izquierda" o "derecha". El haz se angula hacia el lado contrario.</summary>
        public string handsSide;
        /// <summary>Dónde quedó la estructura respecto del centro de la imagen (la ve el estudiante).</summary>
        public string targetOffset;
        /// <summary>Orden exacta que alinea el objetivo.</summary>
        public string exactOrder;
        /// <summary>Orden bien formada pero con magnitud o dirección equivocada.</summary>
        public string nearOrder;
        /// <summary>Orden coloquial, sin dirección anatómica ni magnitud.</summary>
        public string colloquialOrder;
    }

    /// <summary>
    /// Module 3 - Minigame 3 (Phase 3): "Navegador 8-DOF y Bucle Cerrado" (M03_MG3_KinematicsNavigator)
    ///
    /// 3 casos por partida. En cada caso:
    ///   1. Liberar el freno del color del movimiento que pide el caso (Azul = Orbital, Amarillo = Wig-Wag,
    ///      Naranja = Horizontal, Verde = Vertical) y rodear la mesa auxiliar.
    ///   2. Angular el haz &gt;= 15° hacia el lado contrario de las manos del cirujano (cambia con el caso).
    ///   3. Orden en bucle cerrado: [Movimiento] + [Dirección anatómica] + [Magnitud] que corresponda a la
    ///      desviación del caso, en &lt;= 6 disparos.
    /// Puntaje: 10 por misión (3 casos × 3 = 90) + 10 sin errores.
    /// </summary>
    public class M03_MG3_KinematicsNavigator : MinigameBase
    {
        private const int PTS_MISSION_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;
        private const int MAX_MISSION3_SHOTS = 6;

        [Serializable] private class CaseList { public KinematicsClinicalCase[] cases; }

        private KinematicsClinicalCase[] cases = Array.Empty<KinematicsClinicalCase>();
        private int caseIndex;
        private BrakeColor? unlockedBrake = null;
        private float beamAngulationDeg = 0f;
        private int mission3ShotsUsed = 0;
        private int totalErrorsInRun = 0;

        public KinematicsMission CurrentMission { get; private set; } = KinematicsMission.Mission1_ColorBrakesAndClearance;
        public BrakeColor? UnlockedBrake => unlockedBrake;
        public int Mission3ShotsUsed => mission3ShotsUsed;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public KinematicsClinicalCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;
        public KinematicAxis RequiredAxis => Enum.TryParse(CurrentCase?.requiredAxis, out KinematicAxis axis) ? axis : KinematicAxis.HorizontalExtension;

        public event Action<KinematicsMission> OnMissionStarted;
        public event Action<bool, string> OnKinematicsEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<KinematicsClinicalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new KinematicsClinicalCase {
                    id = "sin_caso", title = "Caso de práctica", context = "", requiredAxis = "HorizontalExtension",
                    axisNeed = "Acercar el arco extendiendo el brazo horizontal.", handsSide = "derecha",
                    targetOffset = "El foco quedó 5 cm hacia cefálico.", exactOrder = "Traslación longitudinal hacia cefálico 5 cm",
                    nearOrder = "Traslación longitudinal hacia cefálico 2 cm", colloquialOrder = "Corre el cabezal un pelo hacia mí" } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            unlockedBrake = null;
            beamAngulationDeg = 0f;
            mission3ShotsUsed = 0;
            CurrentMission = KinematicsMission.Mission1_ColorBrakesAndClearance;
            OnMissionStarted?.Invoke(CurrentMission);
        }

        // ── Misión 1: freno de color y despeje ──────────────────────────────

        public void UnlockColorBrake(BrakeColor color)
        {
            if (CurrentMission != KinematicsMission.Mission1_ColorBrakesAndClearance) return;
            if (!ConsoleBrandModel.IsBrakeColorCorrect(color, RequiredAxis))
            {
                RegisterFailure("KN_WRONG_BRAKE_COLOR",
                    $"Liberó el freno {color} para un movimiento {RequiredAxis}.",
                    "Dra. Nova: Código de color incorrecto. Azul = Orbital, Amarillo = Wig-Wag, Naranja = Horizontal, Verde = Vertical.");
                return;
            }
            unlockedBrake = color;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void MoveArcAroundAuxTable(bool avoidsSterileField)
        {
            if (CurrentMission != KinematicsMission.Mission1_ColorBrakesAndClearance) return;
            if (!unlockedBrake.HasValue)
            {
                RegisterFailure("KN_NO_BRAKE_RELEASED",
                    "Intentó mover el arco sin liberar el freno de color correspondiente.",
                    "Dra. Nova: Desbloquea primero la palanca del color del movimiento antes de maniobrar el arco.");
                return;
            }
            if (!avoidsSterileField)
            {
                RegisterFailure("KN_STERILE_COLLISION",
                    "Movió el arco provocando choque con la camilla o torre quirúrgica.",
                    "Dra. Nova: ¡Colisión con el campo estéril! Retrae y sortea la mesa auxiliar antes de avanzar.");
                return;
            }
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
            PassMission(KinematicsMission.Mission2_GeometricHandProtection, "OK: Maniobra libre de colisiones con el freno correcto.");
        }

        // ── Misión 2: protección geométrica de las manos ───────────────────

        /// <summary>Grados de angulación: negativos hacia la izquierda del paciente, positivos hacia la derecha.</summary>
        public void SetBeamAngulationDeg(float deg)
        {
            beamAngulationDeg = Mathf.Clamp(deg, -30f, 30f);
        }

        public void ShootWithHandsNearField()
        {
            if (CurrentMission != KinematicsMission.Mission2_GeometricHandProtection) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();

            bool handsRight = string.Equals(CurrentCase.handsSide, "derecha", StringComparison.OrdinalIgnoreCase);
            // El haz se aparta de las manos: manos a la derecha → angular hacia la izquierda (negativo), y al revés
            float awayFromHands = handsRight ? -beamAngulationDeg : beamAngulationDeg;
            if (awayFromHands < 15f)
            {
                RegisterFailure("KN_HANDS_IN_PRIMARY_BEAM",
                    awayFromHands <= -15f
                        ? "Anguló el haz hacia el lado de las manos del cirujano."
                        : "No anguló el haz lo suficiente: los dedos quedan en el cono primario.",
                    $"Dra. Nova: Las manos del cirujano están a la {CurrentCase.handsSide}. Angula >= 15° hacia el lado contrario para sacar los dedos del cono primario sin perder el centro de la fractura.");
                return;
            }
            PassMission(KinematicsMission.Mission3_ClosedLoop6Shots, "OK: Haz angulado lejos de las manos sin perder el centro de la fractura.");
        }

        // ── Misión 3: orden verbal en bucle cerrado ────────────────────────

        public void SubmitVerbalOrder(bool hasAnatomicalDirection, bool hasNumericMagnitude, bool alignsTargetProjection)
        {
            if (CurrentMission != KinematicsMission.Mission3_ClosedLoop6Shots) return;
            mission3ShotsUsed++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();

            if (!hasAnatomicalDirection || !hasNumericMagnitude)
            {
                RegisterFailure("KN_AMBIGUOUS_COMMAND",
                    "Emitió una orden coloquial sin dirección anatómica o magnitud.",
                    "Dra. Nova: Orden coloquial rechazada. Exige: [Movimiento] + [Dirección Anatómica] + [Magnitud en cm o grados].");
                return;
            }

            if (!alignsTargetProjection)
            {
                if (mission3ShotsUsed >= MAX_MISSION3_SHOTS)
                {
                    RegisterFailure("KN_SHOTS_EXCEEDED",
                        "Superó el límite de 6 disparos sin alinear la proyección.",
                        "Dra. Nova: Superaste los 6 disparos. Relee cuánto y hacia dónde quedó desplazado el objetivo.");
                    mission3ShotsUsed = 0;
                    return;
                }
                OnKinematicsEvaluated?.Invoke(false,
                    $"Dra. Nova: Orden válida, pero no corresponde a la desviación del caso (disparo {mission3ShotsUsed}/{MAX_MISSION3_SHOTS}).");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_MISSION_PASSED);
            OnKinematicsEvaluated?.Invoke(true, $"OK: Proyección alineada en {mission3ShotsUsed}/{MAX_MISSION3_SHOTS} disparos con bucle cerrado.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassMission(KinematicsMission next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_MISSION_PASSED);
            CurrentMission = next;
            OnMissionStarted?.Invoke(CurrentMission);
            OnKinematicsEvaluated?.Invoke(true, message);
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
                    "RESCATE CLÍNICO - NAVEGADOR 8-DOF\n\n" +
                    "- Misión 1: Libera el freno del color del movimiento (Azul=Orbital, Amarillo=Wig-Wag, Naranja=Horizontal, Verde=Vertical) y rodea la mesa auxiliar.\n" +
                    "- Misión 2: Angula >=15° hacia el lado contrario de las manos del cirujano.\n" +
                    "- Misión 3: Orden con movimiento + dirección anatómica + magnitud exacta de la desviación, en <=6 disparos.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnKinematicsEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
