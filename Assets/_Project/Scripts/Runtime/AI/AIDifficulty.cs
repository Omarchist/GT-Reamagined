using UnityEngine;

namespace GTR.AI
{
    public enum AIDifficulty
    {
        Easy,
        Medium,
        Hard,
        Expert
    }

    /// <summary>How an AI driver drives: how much grip it dares to use, how late it brakes, how neat its line is.</summary>
    [System.Serializable]
    public struct AISkill
    {
        [Tooltip("Share of the tyres' peak grip used in corners.")]
        public float grip;
        [Tooltip("Share of the full braking grip used.")]
        public float braking;
        [Tooltip("How far the driver wanders off the ideal line, in metres.")]
        public float lineWander;
        [Tooltip("How fast the driver squeezes the throttle, per second.")]
        public float throttleRate;
        [Tooltip("How readily the driver goes for a gap (0..1).")]
        public float aggression;

        public static AISkill For(AIDifficulty difficulty)
        {
            switch (difficulty)
            {
                case AIDifficulty.Easy:   return new AISkill { grip = 0.76f, braking = 0.62f, lineWander = 1.1f, throttleRate = 2.5f, aggression = 0.2f };
                case AIDifficulty.Medium: return new AISkill { grip = 0.85f, braking = 0.72f, lineWander = 0.7f, throttleRate = 4f,   aggression = 0.45f };
                case AIDifficulty.Hard:   return new AISkill { grip = 0.92f, braking = 0.82f, lineWander = 0.35f, throttleRate = 6f,  aggression = 0.7f };
                default:                  return new AISkill { grip = 0.97f, braking = 0.9f,  lineWander = 0.12f, throttleRate = 10f, aggression = 0.9f };
            }
        }

        /// <summary>The same skill with a small personal spread, so a field of drivers doesn't run as one train.</summary>
        public AISkill Varied(System.Random random, float spread = 0.025f)
        {
            float f = 1f + ((float)random.NextDouble() * 2f - 1f) * spread;
            AISkill s = this;
            s.grip = Mathf.Min(1f, grip * f);
            s.braking = Mathf.Min(1f, braking * (1f + ((float)random.NextDouble() * 2f - 1f) * spread));
            return s;
        }

        public static string Label(AIDifficulty difficulty) => difficulty.ToString();
    }
}
