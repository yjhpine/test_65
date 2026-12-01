using UnityEngine;

namespace ActionPlatformer.Presentation
{
    public static class TelegraphUrgency
    {
        // One ramp over the whole warning: preparation, then (ranged enemies) the aim lock that follows it.
        public static float Ramp(bool preparing, float elapsed, float progress, float lockTime, ref float preparationSeen)
        {
            if (preparing)
            {
                // The preparation's length is read back from the state (elapsed / progress) so each wind-up uses its own.
                float preparation = progress > 0f ? elapsed / progress : preparationSeen;
                if (progress > 0f && progress < 1f) preparationSeen = preparation;
                return preparation <= 0f ? 0f : Mathf.Clamp01(elapsed / (preparation + lockTime));
            }
            // Locked without a seen preparation (bound straight into the lock) starts the second half of the ramp.
            float before = preparationSeen > 0f ? preparationSeen : lockTime;
            return before + lockTime <= 0f ? 1f : Mathf.Clamp01((before + elapsed) / (before + lockTime));
        }
    }
}
