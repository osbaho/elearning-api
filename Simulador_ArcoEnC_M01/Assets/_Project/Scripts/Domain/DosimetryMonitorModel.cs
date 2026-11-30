using System;
using UnityEngine;

namespace CArmSimulator.Domain
{
    public enum DosimetrySemaphore
    {
        Green,
        Amber,
        Red
    }

    /// <summary>
    /// Pure C# domain model for active dosimetry monitoring, ICRP 118 lens limits,
    /// inverse-square distance attenuation (1/d^2), and Compton scatter asymmetry.
    /// </summary>
    public static class DosimetryMonitorModel
    {
        public const float ICRP118_ANNUAL_LENS_LIMIT_MSV = 20.0f;
        public const float GESTATIONAL_FETAL_LIMIT_MSV = 1.0f;
        public const float SAFE_PERIMETER_METERS = 2.0f;
        public const float LATERAL_TUBE_SIDE_MULTIPLIER = 25.0f;

        // Compton 80/20/2 distribution
        public const float COMPTON_PATIENT_ABSORBED_RATIO = 0.80f;
        public const float COMPTON_SCATTERED_RATIO = 0.20f;
        public const float COMPTON_TRANSMITTED_RATIO = 0.02f;

        /// <summary>
        /// Computes dose rate attenuation using the inverse-square law (1 / d^2)
        /// normalized against a 1.0 meter baseline.
        /// </summary>
        public static float CalculateInverseSquareFactor(float distanceMeters)
        {
            float clamped = Mathf.Max(0.25f, distanceMeters);
            return 1.0f / (clamped * clamped);
        }

        /// <summary>
        /// Evaluates the active dosimetry semaphore state based on projected annual lens dose
        /// or instantaneous session accumulation.
        /// </summary>
        public static DosimetrySemaphore EvaluateSemaphore(float projectedAnnualMsv, float amberThreshold = 12.0f, float redThreshold = 18.0f)
        {
            if (projectedAnnualMsv >= redThreshold) return DosimetrySemaphore.Red;
            if (projectedAnnualMsv >= amberThreshold) return DosimetrySemaphore.Amber;
            return DosimetrySemaphore.Green;
        }

        /// <summary>
        /// Calculates instantaneous operator dose rate (mSv/min) considering pulsed vs continuous mode,
        /// distance, and lateral tube-side exposure.
        /// </summary>
        public static float CalculateOperatorDoseRate(bool isContinuousMode, float distanceMeters, bool isOnTubeSideInLateral)
        {
            float modeFactor = isContinuousMode ? 1.0f : 0.25f;
            float distanceFactor = CalculateInverseSquareFactor(distanceMeters);
            float sideFactor = isOnTubeSideInLateral ? LATERAL_TUBE_SIDE_MULTIPLIER : 1.0f;
            return 0.60f * modeFactor * distanceFactor * sideFactor;
        }
    }
}
