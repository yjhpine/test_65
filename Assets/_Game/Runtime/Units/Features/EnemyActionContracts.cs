using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // Integer values are serialized in assets: never renumber, only append.
    public enum EnemyPattern { Shield = 0, Surveillance = 1, Drone = 2 }
    // Shield units: Rush dashes along a path fixed by its telegraph; Strike hits once in front, in place.
    public enum ShieldAttack { Rush = 0, Strike = 1 }
    // Strike and Reacting are shield-only: the in-place hit, and the launched/slammed state with the shield down.
    // Append new phases at the end only.
    public enum EnemyPhase { Idle = 0, Turning = 1, Preparing = 2, Locked = 3, Dash = 4, Recovery = 5, Death = 6, Strike = 7, Reacting = 8 }
    public interface IEnemyActionState
    {
        EnemyPhase Phase { get; }
        float Elapsed { get; }
        float Progress { get; }
        float Facing { get; }
        Vector2 Aim { get; }
        bool Vertical { get; }
    }
}
