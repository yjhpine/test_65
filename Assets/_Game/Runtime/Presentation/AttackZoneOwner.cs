using UnityEngine;
namespace ActionPlatformer.Presentation
{
    // What a monster visual holds to show its attack danger zone. The renderer belongs to VfxManager;
    // the visual only says where the attack lands and how close it is (urgency 0..1), once per frame.
    public sealed class AttackZoneOwner
    {
        private VfxManager effects;
        private EffectOwnerHandle handle;
        public Transform SessionRoot => effects == null ? null : effects.GetSessionRoot(handle);
        public void Ensure(Transform owner, AttackZoneProfile profile, SpriteRenderer source)
        {
            if (profile == null || (effects != null && effects.IsValid(handle))) return;
            effects = EffectsRuntime.Vfx;
            if (effects != null) handle = effects.RegisterOwner(owner, profile, source);
        }
        public void Show(Vector2 center, Vector2 size, float angle, float urgency)
        {
            if (effects != null) effects.ShowAttackZone(handle, center, size, angle, urgency);
        }
        // A strip between two points; segments shorter than 0.01 show nothing.
        public void ShowSegment(Vector2 from, Vector2 to, float width, float urgency)
        {
            Vector2 delta = to - from;
            if (delta.sqrMagnitude < .0001f) return;
            Show((from + to) * .5f, new Vector2(delta.magnitude, width), Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, urgency);
        }
        public void Hide() { if (effects != null) effects.HideAttackZone(handle); }
        public void Release()
        {
            if (effects != null) { effects.HideAttackZone(handle); effects.ReleaseOwner(handle); }
            effects = null; handle = default;
        }
    }
}
