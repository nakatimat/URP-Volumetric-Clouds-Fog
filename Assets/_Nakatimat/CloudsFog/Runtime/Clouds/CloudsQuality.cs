using UnityEngine;

namespace Clouds
{
    /// <summary>How much the clouds are allowed to cost. High is the Volume as it is set; the lower ones cap its steps and draw a smaller picture.</summary>
    public enum CloudsQualityLevel { Off, Low, Medium, High }

    // The quality level for a graphics options menu. It never changes the Volume: the pass reads the Volume and then
    // applies these limits on top, so the look set in the scene is the High level and a weak PC gets the same sky with fewer steps and a smaller picture.
    public static class CloudsQuality
    {
        /// <summary>The level in use. High until the graphics options say otherwise.</summary>
        public static CloudsQualityLevel Level = CloudsQualityLevel.High;

        // Statics survive a Play session when the Editor skips the domain reload; start clean every time.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Level = CloudsQualityLevel.High;
        }

        /// <summary>The limits of a level. A cap of 0 means "no cap": the Volume's own number is used.</summary>
        public struct Limits
        {
            public int maxSteps;
            public int maxLightSteps;
            /// <summary>The picture of the clouds is at least this many times smaller than the screen, per side.</summary>
            public int minDivisor;
            /// <summary>The small shapes that eat into the edges (one more read of the noise for every step inside a cloud).</summary>
            public bool hasErosion;
        }

        public static Limits Get(CloudsQualityLevel level)
        {
            switch (level)
            {
                case CloudsQualityLevel.Low:
                    return new Limits { maxSteps = 12, maxLightSteps = 2, minDivisor = 4, hasErosion = false };
                case CloudsQualityLevel.Medium:
                    return new Limits { maxSteps = 20, maxLightSteps = 3, minDivisor = 2, hasErosion = true };
                default:
                    return new Limits { maxSteps = 0, maxLightSteps = 0, minDivisor = 1, hasErosion = true };
            }
        }
    }
}
