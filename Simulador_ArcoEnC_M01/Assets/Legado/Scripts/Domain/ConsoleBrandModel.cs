using System;

namespace CArmSimulator.Domain
{
    public enum CArmBrand
    {
        GE_OEC,
        Philips,
        Siemens,
        Ziehm
    }

    public enum BrakeColor
    {
        Blue_Orbital,
        Yellow_WigWag,
        Orange_Horizontal,
        Green_Vertical
    }

    public enum KinematicAxis
    {
        OrbitalRotation,
        WigWagSwivel,
        HorizontalExtension,
        VerticalElevation
    }

    /// <summary>
    /// Pure C# domain model for multi-brand C-Arm console presets, SSD safety rules,
    /// ABC Metal Mode compensation, and 8-DoF color-coded brake mapping.
    /// </summary>
    public static class ConsoleBrandModel
    {
        public const float STANDARD_MIN_SSD_CM = 30.0f;
        public const float MINI_CARM_MIN_SSD_CM = 20.0f;
        public const float CINE_MODE_DOSE_MULTIPLIER = 3.0f; // 300% dose

        /// <summary>
        /// Returns the recommended low-dose pulsed mode label for the assigned C-Arm brand.
        /// </summary>
        public static string GetRecommendedLowDosePreset(CArmBrand brand)
        {
            switch (brand)
            {
                case CArmBrand.GE_OEC:  return "Pulsado 4-8 pps (Low Dose)";
                case CArmBrand.Philips: return "Media Dosis / Pulsado";
                case CArmBrand.Siemens: return "CAREFilter / Pulsado Bajo";
                case CArmBrand.Ziehm:   return "SmartPulse (4-8 pps)";
                default:                return "Pulsado Baja Dosis";
            }
        }

        /// <summary>
        /// Evaluates whether the Source-to-Skin Distance (SSD) complies with regulatory minimums.
        /// </summary>
        public static bool IsSsdCompliant(float ssdCm, bool isMiniCArm)
        {
            float minRequired = isMiniCArm ? MINI_CARM_MIN_SSD_CM : STANDARD_MIN_SSD_CM;
            return ssdCm >= minRequired;
        }

        /// <summary>
        /// Validates whether the selected color-coded brake matches the intended kinematic movement.
        /// </summary>
        public static bool IsBrakeColorCorrect(BrakeColor selectedColor, KinematicAxis targetAxis)
        {
            switch (targetAxis)
            {
                case KinematicAxis.OrbitalRotation:     return selectedColor == BrakeColor.Blue_Orbital;
                case KinematicAxis.WigWagSwivel:        return selectedColor == BrakeColor.Yellow_WigWag;
                case KinematicAxis.HorizontalExtension: return selectedColor == BrakeColor.Orange_Horizontal;
                case KinematicAxis.VerticalElevation:   return selectedColor == BrakeColor.Green_Vertical;
                default:                                return false;
            }
        }
    }
}
