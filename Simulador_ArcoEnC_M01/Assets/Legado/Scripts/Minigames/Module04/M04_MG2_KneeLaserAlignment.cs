using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module04
{
    public enum KneeLaserPhase
    {
        Phase1_SelectiveLaserDecision,
        Phase2_CondylarSuperposition,
        Phase3_Orthogonal90Validation
    }

    /// <summary>Caso clínico de Ortogonalidad y Láser (lo sortea la plataforma; banco m4_s2.json).</summary>
    [Serializable]
    public class KneeLaserCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Paciente de cadera con IMC alto: el láser externo no es fiable y se centra con reparos óseos.</summary>
        public bool hipPatientObese;
        /// <summary>Desviación condilar inicial en la lateral oblicua (grados, con signo; múltiplo de 4).</summary>
        public float initialCondylarErrorDeg;
        /// <summary>Lo que muestra la lateral a 90°: desplazamiento oculto en AP (mm); 0 = sin desplazamiento.</summary>
        public float hiddenDisplacementMm;
    }

    /// <summary>
    /// Module 4 - Minigame 2 (Phase 2): "Ortogonalidad y Láser" (M04_MG2_KneeLaserAlignment)
    ///
    /// 3 casos por partida. En cada caso:
    ///   1. Láser en rodilla (tejido superficial) y, en la cadera, láser solo si el paciente es delgado:
    ///      con IMC alto el tejido blando engaña a la referencia externa y se centra con reparos óseos (Shuler 2013).
    ///   2. Lateral condilar verdadera rotando la extremidad (no el arco) desde la desviación del caso hasta ±3°.
    ///   3. Validación ortogonal en &lt;= 4 disparos: la lateral a 90° revela si hay desplazamiento; se corrige
    ///      solo si existe (corregir una reducción correcta es un error) y se aprueba.
    /// Puntaje: 10 por fase (3 casos × 3 = 90) + 10 sin errores.
    /// </summary>
    public class M04_MG2_KneeLaserAlignment : MinigameBase
    {
        private const int PTS_PHASE_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;
        private const int MAX_ORTHOGONAL_SHOTS = 4;

        [Serializable] private class CaseList { public KneeLaserCase[] cases; }

        private KneeLaserCase[] cases = Array.Empty<KneeLaserCase>();
        private int caseIndex;
        private bool kneeLaserCentered = false;
        private float condylarRotationErrorDeg = 12f;
        private bool lateralViewChecked = false;
        private bool reductionCorrected = false;
        private int orthogonalShotsUsed = 0;
        private int totalErrorsInRun = 0;

        public KneeLaserPhase CurrentPhase { get; private set; } = KneeLaserPhase.Phase1_SelectiveLaserDecision;
        public bool KneeLaserCentered => kneeLaserCentered;
        public float CondylarRotationErrorDeg => condylarRotationErrorDeg;
        public bool LateralViewChecked => lateralViewChecked;
        public bool ReductionCorrected => reductionCorrected;
        public int OrthogonalShotsUsed => orthogonalShotsUsed;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public KneeLaserCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;
        public bool HasHiddenDisplacement => CurrentCase != null && CurrentCase.hiddenDisplacementMm > 0f;

        /// <summary>Lo que se ve en la lateral a 90° (vacío hasta tomarla).</summary>
        public string LateralFinding => !lateralViewChecked ? string.Empty
            : HasHiddenDisplacement ? $"desplazamiento de {CurrentCase.hiddenDisplacementMm:F0} mm que la AP no mostraba"
            : "sin desplazamiento";

        public event Action<KneeLaserPhase> OnPhaseChanged;
        public event Action<bool, string> OnKneeEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<KneeLaserCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new KneeLaserCase { id = "sin_caso", title = "Caso de práctica", context = "", hipPatientObese = true, initialCondylarErrorDeg = 12f, hiddenDisplacementMm = 4f } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            kneeLaserCentered = false;
            condylarRotationErrorDeg = CurrentCase.initialCondylarErrorDeg;
            lateralViewChecked = false;
            reductionCorrected = false;
            orthogonalShotsUsed = 0;
            CurrentPhase = KneeLaserPhase.Phase1_SelectiveLaserDecision;
            OnPhaseChanged?.Invoke(CurrentPhase);
        }

        // ── Fase 1: uso selectivo del láser (Shuler 2013) ───────────────────

        public void AimKneeWithLaser(bool laserOn)
        {
            if (CurrentPhase != KneeLaserPhase.Phase1_SelectiveLaserDecision) return;
            if (!laserOn)
            {
                RegisterFailure("KL_BLIND_SHOT_NO_LASER",
                    "Disparó tanteando en rodilla sin aprovechar el centrado con puntería láser.",
                    "Dra. Nova: En rodilla (tejido superficial), enciende la cruz láser sobre rótula/cóndilos para centrar antes de irradiar.");
                return;
            }
            kneeLaserCentered = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        /// <summary>Cadera del caso: centrar solo con el láser externo (true) o con reparos óseos (false).</summary>
        public void EvaluateHipAiming(bool reliedOnlyOnExternalLaser)
        {
            if (CurrentPhase != KneeLaserPhase.Phase1_SelectiveLaserDecision) return;
            if (!kneeLaserCentered)
            {
                OnKneeEvaluated?.Invoke(false, "Dra. Nova: Primero centra la rodilla usando el puntero láser.");
                return;
            }

            if (reliedOnlyOnExternalLaser && CurrentCase.hipPatientObese)
            {
                RegisterFailure("KL_RELIED_ON_LASER_OBESE_HIP",
                    "Confió únicamente en el láser externo en una cadera con IMC alto, ignorando los reparos óseos.",
                    "Dra. Nova: ¡Cuidado! Con IMC alto el tejido blando engaña al láser externo (Shuler 2013). Centra con reparos anatómicos óseos.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            CurrentPhase = KneeLaserPhase.Phase2_CondylarSuperposition;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnKneeEvaluated?.Invoke(true, CurrentCase.hipPatientObese
                ? "OK: En la cadera con IMC alto centraste con reparos óseos, no solo con el láser."
                : reliedOnlyOnExternalLaser
                    ? "OK: Paciente delgado: el láser externo es fiable y ahorra disparos de tanteo."
                    : "OK: Los reparos óseos también son válidos; en un paciente delgado el láser ya era fiable.");
        }

        // ── Fase 2: superposición condilar ──────────────────────────────────

        public void RotatePatientLimbDeg(float deltaDeg)
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;
            condylarRotationErrorDeg = Mathf.Clamp(condylarRotationErrorDeg + deltaDeg, -30f, 30f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void AttemptMoveWholeCArmForCondyles()
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;
            OnKneeEvaluated?.Invoke(false,
                "Dra. Nova: Es más rápido, estable y preciso rotar suavemente la extremidad del paciente que desplazar todo el brazo en C.");
        }

        public void ShootCondylarLateral()
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            if (Mathf.Abs(condylarRotationErrorDeg) > 3.0f)
            {
                RegisterFailure("KL_OBLIQUE_CONDYLES",
                    $"Disparó la lateral con los cóndilos sin superponer (desviación {condylarRotationErrorDeg:F0}°).",
                    $"Dra. Nova: Los cóndilos aún presentan doble contorno (desviación {condylarRotationErrorDeg:+0;-0;0}°). Rota la extremidad hasta superponerlos (±3°).");
                return;
            }
            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            CurrentPhase = KneeLaserPhase.Phase3_Orthogonal90Validation;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnKneeEvaluated?.Invoke(true, "OK: Lateral condilar verdadera obtenida por superposición.");
        }

        // ── Fase 3: validación ortogonal (≤ 4 disparos) ─────────────────────

        public void TakeOrthogonalShot(bool isLateralView)
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;
            orthogonalShotsUsed++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            if (isLateralView) lateralViewChecked = true;
            if (orthogonalShotsUsed > MAX_ORTHOGONAL_SHOTS)
            {
                RegisterFailure("KL_TOO_MANY_SHOTS",
                    "Excedió los 4 disparos en la validación ortogonal.",
                    "Dra. Nova: Superaste el límite de 4 disparos. Revisa la vista lateral a 90° y decide.");
                orthogonalShotsUsed = 0;
            }
        }

        public void CorrectHiddenDisplacement()
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;
            if (!lateralViewChecked)
            {
                OnKneeEvaluated?.Invoke(false, "Dra. Nova: Toma primero la proyección lateral a 90°: es la que muestra si hay desplazamiento.");
                return;
            }
            if (!HasHiddenDisplacement)
            {
                RegisterFailure("KL_UNNEEDED_CORRECTION",
                    "Manipuló una reducción que la lateral a 90° mostraba correcta.",
                    "Dra. Nova: La lateral a 90° no muestra desplazamiento. Manipular una reducción correcta puede desplazarla: apruébala.");
                return;
            }
            reductionCorrected = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ApproveFinalReduction()
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;
            if (!lateralViewChecked || (HasHiddenDisplacement && !reductionCorrected))
            {
                RegisterFailure("KL_SINGLE_PLANE_ERROR",
                    "Aprobó la reducción sin la lateral a 90° o sin corregir el desplazamiento que mostraba.",
                    "Dra. Nova: ¡Error de plano único! Verifica la vista ortogonal a 90° y corrige el desplazamiento si lo hay antes de aprobar.");
                return;
            }
            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            OnKneeEvaluated?.Invoke(true, $"OK: Reducción ortogonal aprobada en {orthogonalShotsUsed}/{MAX_ORTHOGONAL_SHOTS} disparos.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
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
                    "RESCATE CLÍNICO - ORTOGONALIDAD Y LÁSER\n\n" +
                    "- Fase 1: Láser en rodilla. En la cadera, láser solo si el paciente es delgado; con IMC alto, reparos óseos.\n" +
                    "- Fase 2: Rota la extremidad (no el arco) hacia el lado contrario de la desviación hasta ±3°.\n" +
                    "- Fase 3: Toma la lateral a 90°. Corrige solo si muestra desplazamiento y aprueba en <=4 disparos.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnKneeEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
