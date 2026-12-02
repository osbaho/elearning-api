using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module02
{
    /// <summary>
    /// Module 2 - Minigame 3 (Phase 3): "Zona Segura 5-P" (M02_MG3_ScatterZone5P)
    ///
    /// Tactical OR positioning with Compton scatter (80/20/2) and 25x tube-side asymmetry:
    ///   Case 1: AP de Cadera
    ///   Case 2: Lateral de Fémur
    ///   Case 3: Paciente con Alto Volumen Tisular
    /// </summary>
    public class M02_MG3_ScatterZone5P : MinigameBase
    {
        private const int PTS_CASE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        /// <summary>Caso clínico (lo sortea la plataforma; banco m2_s3.json).</summary>
        [Serializable]
        public class TacticalCase
        {
            public string id;
            public string title;
            public string context;
            public bool isLateralView;
            public bool isHighTissueVolume;
            /// <summary>El tubo quedó arriba de la mesa al preparar: hay que bajarlo antes de disparar.</summary>
            public bool tubeStartsAbove;
        }

        [Serializable] private class CaseList { public TacticalCase[] cases; }

        private TacticalCase[] cases = Array.Empty<TacticalCase>();

        private int currentCaseIndex = 0;
        private bool teamOnIntensifierSide = false;
        private bool unshieldedBeyond2m = false;
        private bool tubeUnderTable = true;
        private int checklistStepIndex = 0; // 0..4 for 5-P steps
        private bool vocalAlertAnnounced = false;
        private int totalErrorsInRun = 0;

        public int CurrentCaseIndex => currentCaseIndex;
        public int CaseCount => cases.Length;
        public TacticalCase CurrentCase => cases != null && currentCaseIndex < cases.Length ? cases[currentCaseIndex] : null;
        public bool TeamOnIntensifierSide => teamOnIntensifierSide;
        public bool UnshieldedBeyond2m => unshieldedBeyond2m;
        public bool TubeUnderTable => tubeUnderTable;
        public int ChecklistStepIndex => checklistStepIndex;
        public bool VocalAlertAnnounced => vocalAlertAnnounced;

        public event Action<int, TacticalCase> OnCaseStarted;
        public event Action<int> OnChecklistProgressed;
        public event Action<bool, string> OnShotEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<TacticalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new TacticalCase { id = "sin_caso", title = "Caso de práctica", context = "", isLateralView = true } };
            }
            StartCase(0);
        }

        public void StartCase(int index)
        {
            if (cases == null || index < 0 || index >= cases.Length) return;

            currentCaseIndex = index;
            ResetFailedAttempts();
            TacticalCase c = cases[index];
            currentCaseId = c.id;
            teamOnIntensifierSide = false;
            unshieldedBeyond2m = false;
            tubeUnderTable = !c.tubeStartsAbove;
            checklistStepIndex = 0;
            vocalAlertAnnounced = false;

            OnCaseStarted?.Invoke(index, c);
            OnChecklistProgressed?.Invoke(checklistStepIndex);
        }

        public void MoveTeamToIntensifierSide(bool onIntensifierSide)
        {
            teamOnIntensifierSide = onIntensifierSide;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetUnshieldedPerimeterCleared(bool cleared)
        {
            unshieldedBeyond2m = cleared;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetTubeUnderTable(bool underTable)
        {
            tubeUnderTable = underTable;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        /// <summary>Advances the 5-P checklist sequentially (step 1..5).</summary>
        public void ConfirmChecklistStep(int stepOneBased)
        {
            if (stepOneBased != checklistStepIndex + 1)
            {
                RegisterFailure("SZ_CHECKLIST_ORDER",
                    "Intentó disparar o avanzar sin respetar el orden del Protocolo 5-P.",
                    "Dra. Nova: Sigue el orden secuencial del Checklist 5-P antes de anunciar el disparo.");
                return;
            }

            checklistStepIndex++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
            OnChecklistProgressed?.Invoke(checklistStepIndex);
        }

        public void AnnounceVocalShotAlert()
        {
            if (checklistStepIndex < 5)
            {
                RegisterFailure("SZ_CHECKLIST_ORDER",
                    "Intentó disparar sin completar las verificaciones del Protocolo 5-P.",
                    "Dra. Nova: Completa primero los 5 pasos del Checklist 5-P antes de anunciar '¡DISPARO!'.");
                return;
            }

            vocalAlertAnnounced = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void AttemptPedalExposure()
        {
            if (!isActive || isCompleted || CurrentCase == null) return;

            if (!tubeUnderTable)
            {
                RegisterFailure("SZ_TUBE_ABOVE_TABLE",
                    "Disparó con el tubo emisor por encima de la mesa: la dispersión sube a cristalino y tiroides.",
                    "Dra. Nova: ¡Tubo arriba! Con el tubo sobre la mesa la retrodispersión va directo a la cara del equipo. Pon el tubo debajo de la mesa.");
                return;
            }
            if (CurrentCase.isLateralView && !teamOnIntensifierSide)
            {
                RegisterFailure("SZ_TUBE_SIDE_EXPOSURE",
                    "Dejó al cirujano o ayudante del lado del tubo en lateral (25x dosis al torso).",
                    "Dra. Nova: ¡Peligro de asimetría 25x! En proyección lateral, todo el equipo debe ubicarse del lado del intensificador/detector (Hug the Intensifier).");
                return;
            }

            if (!unshieldedBeyond2m)
            {
                RegisterFailure("SZ_PERIMETER_BREACH",
                    "Disparó con personal sin blindaje dentro del radio controlado de 2 metros (6 pies).",
                    "Dra. Nova: Hay personal circulante sin EPP dentro del perímetro controlado de 2 metros. Retíralos fuera de la zona de dispersión Compton.");
                return;
            }

            if (checklistStepIndex < 5)
            {
                RegisterFailure("SZ_CHECKLIST_ORDER",
                    "Intentó disparar sin completar las verificaciones del Protocolo 5-P.",
                    "Dra. Nova: Completa los 5 pasos del Checklist 5-P antes de pisar el pedal.");
                return;
            }

            if (!vocalAlertAnnounced)
            {
                RegisterFailure("SZ_SILENT_SHOT",
                    "Pisó el pedal sin emitir previamente la proclamación verbal '¡DISPARO!'.",
                    "Dra. Nova: ¡Disparo silencioso prohibido! Siempre debes proclamar en voz alta '¡DISPARO!' para que todo el equipo proteja su posición.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnShotEvaluated?.Invoke(true, $"OK: {CurrentCase.title}: disparo con Zona Segura 5-P verificada.");

            int next = currentCaseIndex + 1;
            if (cases != null && next < cases.Length)
            {
                StartCase(next);
            }
            else
            {
                if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
                CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
            }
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
                    "RESCATE CLÍNICO - ZONA SEGURA 5-P\n\n" +
                    "1. En proyección lateral, ubica a todo el equipo del lado del receptor ('Hug the Intensifier') para evitar 25x dosis.\n" +
                    "2. Retira al personal sin EPP fuera del perímetro de 2 metros (6 pies).\n" +
                    "3. Completa en orden los 5 pasos del Checklist 5-P y pulsa '¡DISPARO!' antes del pedal.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnShotEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
