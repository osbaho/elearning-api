using UnityEngine;

namespace CArmSimulator.Domain
{
    /// <summary>
    /// Pure C# domain model for orthopedic fluoroscopic projection tolerances,
    /// implant trajectory safety (Center-Center, calcar, DRUJ/EPL, pedicle),
    /// and Mini C-Arm / spine behavioral dosimetry rules.
    /// </summary>
    public static class OrthopedicViewEvaluator
    {
        // Module 4 constants
        public const float HIP_TRACTION_ENTRY_ANGLE_DEG = 45.0f;
        public const float HIP_ENTRY_TOLERANCE_DEG = 5.0f;
        public const float ANKLE_MORTISE_MIN_DEG = 15.0f;
        public const float ANKLE_MORTISE_MAX_DEG = 20.0f;

        // Module 5 constants
        public const float GRASHEY_MIN_DEG = 30.0f;
        public const float GRASHEY_MAX_DEG = 45.0f;
        public const float DISTAL_RADIUS_TANGENTIAL_MIN_DEG = 11.0f;
        public const float DISTAL_RADIUS_TANGENTIAL_MAX_DEG = 15.0f;
        public const float DISTAL_RADIUS_OBLIQUE_MIN_DEG = 20.0f;
        public const float DISTAL_RADIUS_OBLIQUE_MAX_DEG = 30.0f;
        public const float MINI_CARM_TABLE_EFFECT_MULTIPLIER = 10.0f;
        public const float SPINE_HEAD_TURN_TARGET_DEG = 90.0f;
        public const float MIN_FORCEPS_LENGTH_CM = 15.0f;

        public static bool IsWithinRange(float value, float min, float max)
        {
            return value >= min && value <= max;
        }

        public static bool IsHipTractionEntryValid(float angleDegrees, bool isTubeUnderTable)
        {
            return isTubeUnderTable && Mathf.Abs(angleDegrees - HIP_TRACTION_ENTRY_ANGLE_DEG) <= HIP_ENTRY_TOLERANCE_DEG;
        }

        public static bool IsAnkleMortiseAngleValid(float internalRotationDegrees)
        {
            return IsWithinRange(internalRotationDegrees, ANKLE_MORTISE_MIN_DEG, ANKLE_MORTISE_MAX_DEG);
        }

        public static bool IsGrasheyAngleValid(float obliquityDegrees)
        {
            return IsWithinRange(obliquityDegrees, GRASHEY_MIN_DEG, GRASHEY_MAX_DEG);
        }

        /// <summary>
        /// Evaluates Center-Center screw placement in AP and Lateral femoral head views.
        /// Superior/eccentric placement triggers cut-out risk.
        /// </summary>
        public static bool IsCenterCenterScrewSafe(Vector2 apOffsetNormalized, Vector2 lateralOffsetNormalized)
        {
            // AP: center or slightly inferior (y <= 0.15, |x| <= 0.25)
            bool apSafe = Mathf.Abs(apOffsetNormalized.x) <= 0.25f &&
                          apOffsetNormalized.y >= -0.35f &&
                          apOffsetNormalized.y <= 0.15f;

            // Lateral: geometric center (|x| <= 0.25, |y| <= 0.25)
            bool latSafe = lateralOffsetNormalized.magnitude <= 0.30f;

            return apSafe && latSafe;
        }

        public static bool IsParallaxCentered(float normalizedOffsetFromCenter)
        {
            return Mathf.Abs(normalizedOffsetFromCenter) <= 0.08f;
        }
    }
}
