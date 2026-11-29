using UnityEngine;
namespace ActionPlatformer.Units.Features
{
    public interface IUnitDamageGuard { bool BlocksDamage(Vector2 sourcePosition); }
    // Takes a positioned or directed hit instead of the health. Context-free ApplyDamage(int) is never offered.
    public interface IUnitHitAbsorber { bool TryAbsorb(Vector2 direction); }   // direction: from the source toward this unit
    public interface IUnitRepositionState { uint RepositionVersion { get; } }
    // The camera a unit sees the stage through; enemies that need to be on screen to recognize it read this.
    public interface IUnitViewSource { Camera View { get; } }
}
