using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // Picked up by the player: the body stays where it is put and ignores terrain and forced movement until let go.
    // The holder stops and restarts the unit's FSM.
    public interface IHoldable
    {
        // False when the unit cannot be pushed (AllowForcedMovement off, dead or disabled) or is already held.
        bool BeginHeld();
        void SetHeldPosition(Vector2 position);
        void EndHeld();
        bool IsHeld { get; }
    }
}
