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

    /// <summary>
    /// Module 3 - Minigame 3 (Phase 3): "Navegador 8-DoF" (M03_MG3_KinematicsNavigator)
    ///
    /// Congested OR spatial maneuvering & standardized closed-loop communication (Shao 2014 + Yeo 2013):
    ///   1. Unlock exact color-coded brake (Blue Orbital, Yellow Wig-Wag, Orange Horizontal, Green Vertical) without sterile collision
    ///   2. Redundant beam-cone angulation to keep surgeon's fingers out of primary beam while centering fracture
    ///   3. Standardized verbal orders (Movement + Anatomical Direction + Metric/Angular Magnitude) in <= 6 shots
    /// </summary>
    public class M03_MG3_KinematicsNavigator : MinigameBase
    {
        private const int PTS_MISSION_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;
        private const int MAX_MISSION3_SHOTS = 6;

        private BrakeColor? unlockedBrake = null;
        private bool sterileFieldCleared = false;
        private float beamAngulationDeg = 0f; // >= 15 deg clears fingers while keeping fracture centered
        private int mission3ShotsUsed = 0;
        private int totalErrorsInRun = 0;

        public KinematicsMission CurrentMission { get; private set; } = KinematicsMission.Mission1_ColorBrakesAndClearance;
        public BrakeColor? UnlockedBrake => unlockedBrake;
        public bool SterileFieldCleared => sterileFieldCleared;
        public int Mission3ShotsUsed => mission3ShotsUsed;

        public event Action<KinematicsMission> OnMissionStarted;
        public event Action<bool, string> OnKinematicsEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            unlockedBrake = null;
            sterileFieldCleared = false;
            beamAngulationDeg = 0f;
            mission3ShotsUsed = 0;

            CurrentMission = KinematicsMission.Mission1_ColorBrakesAndClearance;
            OnMissionStarted?.Invoke(CurrentMission);
        }

        // ── Mission 1: Color-Coded Brakes & Sterile Clearance ───────────────

        public void UnlockColorBrake(BrakeColor color, KinematicAxis requiredAxis)
        {
            if (CurrentMission != KinematicsMission.Mission1_ColorBrakesAndClearance) return;

            if (!ConsoleBrandModel.IsBrakeColorCorrect(color, requiredAxis))
            {
                RegisterFailure("KN_WRONG_BRAKE_COLOR",
                    "Liberó una palanca mecánica incorrecta para el movimiento pedido.",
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
                RegisterFailure("KN_WRONG_BRAKE_COLOR",
                    "Intentó mover el arco sin liberar el freno cromático correspondiente.",
                    "Dra. Nova: Desbloquea primero la palanca cromática correcta antes de maniobrar el arco.");
                return;
            }

            if (!avoidsSterileField)
            {
                RegisterFailure("KN_STERILE_COLLISION",
                    "Movió el arco provocando choque con la camilla o torre quirúrgica.",
                    "Dra. Nova: ¡Colisión con el campo estéril! Retrae y sortea la mesa auxiliar antes de avanzar.");
                return;
            }

            sterileFieldCleared = true;
            ResetFailedAttempts();
            AddScore(PTS_MISSION_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
            CurrentMission = KinematicsMission.Mission2_GeometricHandProtection;
            OnMissionStarted?.Invoke(CurrentMission);
            OnKinematicsEvaluated?.Invoke(true, "OK: Maniobra libre de colisiones con palancas cromáticas correctas.");
        }

        // ── Mission 2: Geometric Hand Protection ────────────────────────────

        public void SetBeamAngulationDeg(float deg)
        {
            beamAngulationDeg = Mathf.Clamp(deg, -30f, 30f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ShootWithHandsNearField()
        {
            if (CurrentMission != KinematicsMission.Mission2_GeometricHandProtection) return;

            if (Mathf.Abs(beamAngulationDeg) < 15f)
            {
                RegisterFailure("KN_HANDS_IN_PRIMARY_BEAM",
                    "No optimizó la angulación del haz exponiendo los dedos al cono primario.",
                    "Dra. Nova: Los dedos del cirujano siguen dentro del cono primario. Aplica angulación redundante (>=15°) para apartar el haz manteniendo centrada la fractura.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_MISSION_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentMission = KinematicsMission.Mission3_ClosedLoop6Shots;
            OnMissionStarted?.Invoke(CurrentMission);
            OnKinematicsEvaluated?.Invoke(true, "OK: Protección geométrica de manos lograda sin perder el centro de la fractura.");
        }

        // ── Mission 3: Closed-Loop Verbal Orders (<= 6 shots) ───────────────

        public void SubmitVerbalOrder(bool hasAnatomicalDirection, bool hasNumericMagnitude, bool alignsTargetProjection)
        {
            if (CurrentMission != KinematicsMission.Mission3_ClosedLoop6Shots) return;

            mission3ShotsUsed++;

            if (!hasAnatomicalDirection || !hasNumericMagnitude)
            {
                RegisterFailure("KN_AMBIGUOUS_COMMAND",
                    "Emitió una orden coloquial sin dirección anatómica o magnitud métrica/angular.",
                    "Dra. Nova: Orden coloquial rechazada. Exige: [Movimiento] + [Dirección Anatómica] + [Magnitud en cm o grados].");
                return;
            }

            if (!alignsTargetProjection)
            {
                if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
                if (mission3ShotsUsed >= MAX_MISSION3_SHOTS)
                {
                    RegisterFailure("KN_AMBIGUOUS_COMMAND",
                        "Superó el límite de 6 disparos sin alinear la proyección solicitada.",
                        "Dra. Nova: Superaste los 6 disparos permitidos. Reajusta la orden con precisión anatómica.");
                    mission3ShotsUsed = 0;
                    return;
                }

                OnKinematicsEvaluated?.Invoke(false,
                    $"Dra. Nova: Orden válida pero aún no alinea el objetivo (disparo {mission3ShotsUsed}/{MAX_MISSION3_SHOTS}). Ajusta dirección o magnitud.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_MISSION_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnKinematicsEvaluated?.Invoke(true, $"OK: Proyección alineada en {mission3ShotsUsed}/{MAX_MISSION3_SHOTS} disparos con bucle cerrado.");
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void RegisterFailure(string code, string logMessage, string novaFeedback)
        {
            totalErrorsInRun++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayWarningScatter();

            if (failedAttemptsCount >= 2)
            {
                failedAttemptsCount++;
                RecordError(10, code, logMessage);
                TriggerTutorRescue(
                    "RESCATE CLÍNICO - NAVEGADOR 8-DOF\n\n" +
                    "- Misión 1: Libera el freno del color exacto (Azul=Orbital, Amarillo=Wig-Wag, Naranja=Horizontal, Verde=Vertical) y evita el campo estéril.\n" +
                    "- Misión 2: Angula >=15° para sacar los dedos del cono primario.\n" +
                    "- Misión 3: Emite órdenes con dirección anatómica + magnitud exacta en <=6 disparos.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnKinematicsEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
