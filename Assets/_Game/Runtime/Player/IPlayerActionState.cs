using UnityEngine;

namespace ActionPlatformer.Player
{
    public enum GlitchDirection { Left, Right, Up, Down }
    // Strong is the charged strike; append new kinds at the end.
    public enum PlayerAttack { Side, Lift, Slam, Emergence, Shockwave, Air, Strong }
    public enum PlayerAttackPhase { Ready, Windup, Active, Recovery, Descending }

    public enum PlayerReaction { None, Hit, Die }

    public struct PlayerReactionPresentation
    {
        public PlayerReaction Kind;
        public uint Version;
        public float Progress;
        public bool HasDirection;
        public Vector2 Direction;
        // Enemy hits are ignored for a while after a hit; the sprite blinks meanwhile. Set even when Kind is None.
        public bool Invulnerable;
    }

    // Presentation facts only. Animation never advances combat or applies damage.
    public struct PlayerAttackPresentation
    {
        public PlayerAttack Kind;
        public int Strike;
        // The combo's strong strike, whatever attack kind carries it.
        public bool Finisher;
        public uint Version;
        public double StartedAt;
        public bool Airborne;
        public float PhaseProgress;
    }

    public struct PlayerShockwave
    {
        public uint Version;
        public bool Visible;
        public Vector2 Center;
        public float Radius;
        public float Progress;
    }

    public struct PlayerGlitchPresentation
    {
        public uint Version;
        public Vector2 From;
        public Vector2 To;
    }

    // Why an aimed glitch cannot run now. None means the preview is usable.
    public enum GlitchBlockReason { None, OutOfRange, OffScreen, GateClosed, NoSpace, Cooldown, Busy, Blocked, Jammed }

    public struct GlitchPreview
    {
        public bool Visible;
        public bool CanExecute;
        public GlitchBlockReason Reason;
        public bool IsUnderground;
        // Usable, but the start or the arrival is inside an active domain: carrying it out kills the player.
        public bool Lethal;
        // A floor, wall or ceiling target: the marker shows, the HUD explains nothing but a lethal arrival.
        public bool Terrain;
        public Vector2 Destination;
        public Bounds Bounds;
    }

    public struct ShieldPresentation
    {
        public bool Active;
        public float Remaining01;
        // Advances when a burst happens, at BurstCenter with BurstRadius.
        public uint BurstVersion;
        public Vector2 BurstCenter;
        public float BurstRadius;
    }

    // The strong strike being charged: where it will throw, and whether releasing now performs it.
    public struct ChargePresentation
    {
        public bool Active;
        public bool Ready;
        public float Progress;
        public Vector2 Direction;
        // How far the charge has filled since it first showed: 0 at the indicator delay, 1 when releasing would strike.
        public float Gather;
    }

    // An enemy being carried: where a click would throw it. Also when the last pick-up and throw began (game time), so
    // the pick-up and throw poses play once (2026-12-01 night, animation session).
    public struct HoldPresentation
    {
        public bool Holding;
        public Vector2 Direction;
        public double GrabbedAt;
        public uint ThrowVersion;
        public double ThrownAt;
    }

    // Hanging on a wall or ceiling after a terrain teleport.
    public struct ClingPresentation
    {
        public bool Clinging;
        public Vector2 Normal;   // away from the face: +-x a wall, down a ceiling
        public float Motion;     // movement along the face in the last physics step: + up/right, - down/left, 0 still
        // Vaulting over the top of the wall (2026-12-03): its progress 0..1 and the corner gone over (x the face, y the
        // top). The vault's drawing carries the body's motion, so the visual is drawn at the corner meanwhile.
        public bool Vaulting;
        public float VaultProgress;
        public Vector2 Ledge;
    }

    public interface IPlayerActionState
    {
        GlitchPreview GlitchPreview { get; }
        // After a glitch the player stays locked on to its target until it dies or gets too far away (world-space body bounds).
        bool HasLockOn => false;
        Bounds LockOnBounds => default;
        // Maximum glitch distance for the optional range display; zero without glitch tuning.
        float GlitchMaxDistance { get; }
        bool IsUnderground { get; }
        bool CanEmerge { get; }
        Vector2 UndergroundPosition { get; }
        Vector2 GroundMarkerPosition { get; }
        float Facing { get; }
        PlayerAttackPhase AttackPhase { get; }
        PlayerAttackPresentation AttackPresentation { get; }
        PlayerReactionPresentation ReactionPresentation { get; }
        PlayerGlitchPresentation GlitchPresentation { get; }
        Bounds AttackBounds { get; }
        PlayerShockwave Shockwave { get; }
        // The right-click shield; inactive without shield tuning.
        ShieldPresentation ShieldPresentation => default;
        ChargePresentation ChargePresentation => default;
        HoldPresentation HoldPresentation => default;
        // Where the current strong strike throws.
        Vector2 StrongDirection => default;
        ClingPresentation ClingPresentation => default;
    }
}
