using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    public enum PlayerImpactStrength { Normal, Heavy, Slam, Strong }

    public readonly struct PlayerImpact
    {
        public readonly Vector2 Direction;
        public readonly PlayerImpactStrength Strength;
        // Presentation facts of the same swing: a target died, or the combo's strong strike landed.
        public readonly bool Killed, Finisher;
        public PlayerImpact(Vector2 direction, PlayerImpactStrength strength, bool killed = false, bool finisher = false)
        { Direction = direction; Strength = strength; Killed = killed; Finisher = finisher; }
    }

    public sealed class PlayerCombat
    {
        private readonly Unit owner;
        private readonly Collider2D body;
        private readonly PlayerCombatTuning tuning;
        private readonly IPlayerComboRule comboRule;
        private readonly IPlayerAttackSelector attackSelector;
        private readonly IPlayerHitReaction hitReaction;
        private readonly List<Collider2D> candidates = new List<Collider2D>(32);
        private readonly List<Collider2D> sweepCandidates = new List<Collider2D>(32);
        private readonly List<RaycastHit2D> obstacles = new List<RaycastHit2D>(8);
        private readonly HashSet<UnitHealth> hit = new HashSet<UnitHealth>();
        private double phaseEndsAt;
        private double phaseStartedAt;
        private uint attackVersion;
        private double attackStartedAt;
        private uint landingVersion;
        private readonly Queue<PlayerHitPresentation> presentationHits = new Queue<PlayerHitPresentation>();
        private bool airborneAttack;
        private double comboExpiresAt;
        private double stunnedUntil;
        private int nextStrike = 1;
        private UnitHealth pendingComboTarget, previousComboTarget;
        private PlayerComboStep combo;
        private PlayerAttackSelection selection;
        private StrongStrikeTuning strong;
        private Vector2 strongDirection;
        private bool strongPending;
        private Vector2 shockwaveCenter;
        private double shockwaveStartedAt = double.NegativeInfinity;
        private bool bufferedAttack;
        private bool launched, launchPending;
        private bool hasImpact;
        private int emittedImpactStages;
        private PlayerImpact pendingImpact;
        private bool hasRecoil;
        private float recoilVelocity, recoilDuration;
        public bool HasBufferedAttack => bufferedAttack;
        // Counts every attack started (swings and strong strikes).
        public uint AttackVersion => attackVersion;
        // The enemy a tap was pressed right over, in the air (12-06 spec audit, lab.js fromAboveId).
        private UnitHealth slamFromAbove;
        public int Strike => combo.Strike;
        public PlayerAttack Attack => selection.Kind;
        public PlayerAttackPhase Phase { get; private set; }
        public float Facing => selection.Facing == 0f ? 1f : selection.Facing;
        public float LaunchSpeed => selection.LaunchSpeed *
            (Attack == PlayerAttack.Lift && combo.IsFinisher ? tuning.FinisherLaunchMultiplier : 1f);
        public int ComboLength => comboRule == null ? 1 : tuning.ComboLength;
        // Strikes executed in the live combo chain; zero once it expires or after the finisher.
        public int ComboCount(double now) => nextStrike > 1 && (IsAttacking || now <= comboExpiresAt) ? nextStrike - 1 : 0;
        public float SlamSpeed => tuning.SlamSpeed;
        public bool IsDescending => Phase == PlayerAttackPhase.Descending;
        public bool IsPreparingSlam => Attack == PlayerAttack.Slam && Phase == PlayerAttackPhase.Windup;
        public bool IsAttacking => Phase != PlayerAttackPhase.Ready;
        // Grounded basic swings hold the player in place; airborne swings keep their momentum.
        // Special attacks retain their authored motion.
        public bool BlocksMovement(bool grounded) => IsAttacking &&
            (Attack == PlayerAttack.Side || Attack == PlayerAttack.Strong ? grounded : Attack != PlayerAttack.Air);
        public bool CanReposition(double now) => now >= stunnedUntil &&
            (Phase == PlayerAttackPhase.Ready || Phase == PlayerAttackPhase.Recovery);
        public bool CanAttack(double now) => now >= stunnedUntil && Phase == PlayerAttackPhase.Ready;
        // The chase after a strong strike may go once the strike has struck (12-06 spec audit: "히트스탑이 풀리고 ... 접근"),
        // through the strike's active frames too, not only from its follow-through.
        public bool CanChase(double now) => CanReposition(now) || (now >= stunnedUntil && Attack == PlayerAttack.Strong &&
            Phase == PlayerAttackPhase.Active && !strongPending);

        // Any press during an attack keeps one follow-up for the next Ready step. Zero buffer time disables it.
        public bool BufferAttack(double pressedAt)
        {
            if (!IsAttacking || tuning.AttackBufferTime <= 0f || pressedAt < attackStartedAt) return false;
            bufferedAttack = true;
            return true;
        }

        public bool ConsumeBufferedAttack(double now)
        {
            if (!bufferedAttack || !CanAttack(now)) return false;
            bufferedAttack = false;
            return true;
        }

        public void ClearBufferedAttack() => bufferedAttack = false;

        // The swing's reaction force for PlayerUnit to apply: horizontal start speed (away from the struck side) and duration.
        public bool ConsumeRecoil(out float velocity, out float duration)
        {
            velocity = recoilVelocity; duration = recoilDuration;
            if (!hasRecoil) return false;
            hasRecoil = false;
            return true;
        }

        public bool ConsumeImpact(out PlayerImpact impact)
        {
            impact = pendingImpact;
            if (!hasImpact) return false;
            hasImpact = false;
            return true;
        }

        private bool blockPending;
        // True once after a swing met a guarding shield (presentation only).
        public bool ConsumeBlock() { bool value = blockPending; blockPending = false; return value; }

        public bool ConsumeHit(out PlayerHitPresentation result)
        {
            if (presentationHits.Count == 0) { result = default; return false; }
            result = presentationHits.Dequeue(); return true;
        }

        public PlayerCombat(Unit owner, Collider2D body, PlayerCombatTuning tuning,
            IPlayerComboRule comboRule = null, IPlayerAttackSelector attackSelector = null, IPlayerHitReaction hitReaction = null)
        {
            this.owner = owner; this.body = body; this.tuning = tuning;
            this.comboRule = comboRule; this.attackSelector = attackSelector; this.hitReaction = hitReaction;
        }

        // The charged strike runs its own windup, active and recovery and ends the combo chain. The owner performs
        // the hit when ConsumeStrong reports it entering Active.
        public bool TryStrongAttack(Vector2 direction, StrongStrikeTuning strongTuning, double now, bool grounded = true,
            float currentFacing = 0f)
        {
            if (strongTuning == null || !CanAttack(now)) return false;
            strong = strongTuning;
            slamFromAbove = null;
            strongDirection = direction.sqrMagnitude > .0001f ? direction.normalized : new Vector2(Facing, 0f);
            // Straight up or down keeps the way the player is facing now.
            float facing = Mathf.Abs(strongDirection.x) > .05f ? Mathf.Sign(strongDirection.x)
                : currentFacing != 0f ? currentFacing : Facing;
            selection = new PlayerAttackSelection(PlayerAttack.Strong, facing, Vector2.zero, Vector2.zero);
            combo = PlayerComboStep.Basic;
            nextStrike = 1;
            pendingComboTarget = previousComboTarget = null;
            comboExpiresAt = now;
            hit.Clear();
            bufferedAttack = launched = launchPending = strongPending = false;
            emittedImpactStages = 0;
            attackVersion++;
            attackStartedAt = now;
            airborneAttack = !grounded;
            Phase = PlayerAttackPhase.Windup;
            phaseStartedAt = now;
            phaseEndsAt = now + strong.Windup;
            return true;
        }

        public Vector2 StrongDirection => strongDirection;

        // A chase after the strong strike ends its follow-through (2026-12-06 강타 공중전): ready to swing at once. Since the
        // 12-06 spec audit the chase may leave during the strike's active frames as well (CanChase).
        public void SkipRecovery()
        {
            if (Attack == PlayerAttack.Strong && (Phase == PlayerAttackPhase.Recovery ||
                (Phase == PlayerAttackPhase.Active && !strongPending)))
                Phase = PlayerAttackPhase.Ready;
        }

        public bool ConsumeStrong(out Vector2 direction)
        {
            direction = strongDirection;
            if (!strongPending) return false;
            strongPending = false;
            return true;
        }

        // Emergence keeps its glitch target. Other attacks keep a supplied target only while it is within reach,
        // otherwise the nearest enemy when the attack starts decides the attack kind.
        public bool TryAttack(UnitHealth target, float facing, bool emergence, double now, bool grounded = true)
        {
            if (!CanAttack(now)) return false;
            var targetBody = UnitPhysics2D.Body(target);
            bool emerging = emergence && grounded;
            var overhead = slamFromAbove;
            slamFromAbove = null;
            bool keepSlam = !emerging && !grounded && StillUnderBlade(overhead);
            if (keepSlam) target = overhead;
            else if (!emerging && (!Damageable(target) || targetBody == null ||
                !PlayerAttackSelection.WithinReach(body.bounds, targetBody.bounds, tuning))) target = NearestTarget();
            combo = comboRule?.Select(nextStrike, now > comboExpiresAt, target != previousComboTarget) ?? PlayerComboStep.Basic;
            pendingComboTarget = target;
            var forward = PlayerAttackSelection.Side(body.bounds, facing, tuning);
            selection = attackSelector?.Select(body.bounds, target, facing, emergence, grounded) ?? (grounded ? forward :
                new PlayerAttackSelection(PlayerAttack.Air, facing, forward.HitOffset, forward.HitSize));
            if (keepSlam && selection.Kind != PlayerAttack.Slam) selection = SlamAt(overhead, facing);
            hit.Clear();
            bufferedAttack = launched = launchPending = false;
            emittedImpactStages = 0;
            attackVersion++;
            attackStartedAt = now;
            airborneAttack = !grounded;
            Phase = PlayerAttackPhase.Windup;
            phaseStartedAt = now;
            phaseEndsAt = now + (Attack == PlayerAttack.Slam ? tuning.SlamHoverDuration : tuning.Windup);
            return true;
        }

        // A tap pressed in the air right over an enemy (the selector's slam) is kept as the slam for the swing it starts,
        // while that enemy is still below her middle and across within the blade's width (12-06 spec audit: "적 바로 위에서
        // 클릭했다면, 버튼을 놓을 때도 같은 적이 칼 아래에 있고 가로로 칼 폭 안에 있는지 확인한다").
        public void NoteSlamPress(float facing, bool grounded)
        {
            slamFromAbove = null;
            if (grounded || attackSelector == null) return;
            var target = NearestTarget();
            if (target != null && attackSelector.Select(body.bounds, target, facing, false, false).Kind == PlayerAttack.Slam)
                slamFromAbove = target;
        }

        private bool StillUnderBlade(UnitHealth target)
        {
            var targetBody = UnitPhysics2D.Body(target);
            if (!Damageable(target) || targetBody == null) return false;
            Bounds own = body.bounds, other = targetBody.bounds;
            return PlayerAttackSelection.WithinReach(own, other, tuning) && other.center.y <= own.center.y &&
                Mathf.Abs(other.center.x - own.center.x) <= tuning.Width * .5f + other.extents.x;
        }

        // The selector's slam: facing its target, striking the column below her descent.
        private PlayerAttackSelection SlamAt(UnitHealth target, float facing)
        {
            Bounds own = body.bounds;
            float dx = UnitPhysics2D.Body(target).bounds.center.x - own.center.x;
            float direction = Mathf.Abs(dx) > .01f ? Mathf.Sign(dx) : facing < 0f ? -1f : 1f;
            return new PlayerAttackSelection(PlayerAttack.Slam, direction, new Vector2(0f, -(own.extents.y + tuning.Reach * .5f)),
                new Vector2(tuning.Width, tuning.Reach));
        }

        // Candidates extend past Reach so the selector can measure large bodies; it applies the exact range.
        private const float TargetSearchMargin = 2f;
        private UnitHealth NearestTarget()
        {
            var bounds = body.bounds;
            Physics2D.OverlapCircle(bounds.center, tuning.Reach + bounds.extents.magnitude + TargetSearchMargin,
                UnitPhysics2D.Filter(tuning.TargetMask), candidates);
            UnitHealth best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i].GetComponentInParent<UnitHealth>();
                var candidateBody = UnitPhysics2D.Body(candidate);
                if (!Damageable(candidate) || candidateBody == null) continue;
                float distance = ((Vector2)candidateBody.bounds.center - (Vector2)bounds.center).sqrMagnitude;
                if (distance >= bestDistance || !UnitPhysics2D.HasSight(bounds.center, candidateBody.bounds.center,
                    tuning.ObstacleMask, obstacles)) continue;
                best = candidate;
                bestDistance = distance;
            }
            return best;
        }

        private bool Damageable(UnitHealth target) => UnitPhysics2D.IsAvailable(target) && target.Owner != owner &&
            target.Owner.Kind == UnitKind.Monster && target.CanReceiveDamage;

        public Bounds AttackBounds => Attack == PlayerAttack.Slam && !IsDescending ? default :
            new Bounds((Vector2)body.bounds.center + selection.HitOffset, selection.HitSize);

        public PlayerAttackPresentation GetPresentation(double now) => new PlayerAttackPresentation
        {
            Kind = Attack, Strike = Strike, Finisher = combo.IsFinisher, Version = attackVersion, StartedAt = attackStartedAt,
            Airborne = airborneAttack,
            PhaseProgress = phaseEndsAt > phaseStartedAt
                ? Mathf.Clamp01((float)((now - phaseStartedAt) / (phaseEndsAt - phaseStartedAt))) : 1f
        };

        public PlayerShockwave GetShockwave(double now)
        {
            float progress = (float)((now - shockwaveStartedAt) / tuning.ShockwaveDuration);
            return new PlayerShockwave { Version = landingVersion, Visible = progress >= 0f && progress < 1f,
                Center = shockwaveCenter, Radius = tuning.ShockwaveRadius, Progress = Mathf.Clamp01(progress) };
        }

        public void LandSlam(Vector2 contact, double now)
        {
            if (!IsDescending) return;
            Phase = PlayerAttackPhase.Active;
            phaseStartedAt = now;
            phaseEndsAt = now + tuning.ActiveDuration;
            // Its landing crescent strikes as it is drawn (12-02); only the combo's finishing slam adds the landing shockwave.
            HitTargets(false, true);
            if (!combo.IsFinisher) return;
            shockwaveCenter = contact + Vector2.up * 0.08f;
            shockwaveStartedAt = now;
            landingVersion++;
            HitTargets(true);
        }

        // Repositioning keeps a live combo going so the player can choose where the next strike lands.
        public void ExtendCombo(double now)
        {
            if (nextStrike > 1 && now <= comboExpiresAt) comboExpiresAt = now + tuning.ComboWindow;
        }

        // Returns a one-shot motion request from the selected attack; the player motor applies it.
        public bool Tick(double now)
        {
            bool launch = false;
            if (Phase == PlayerAttackPhase.Windup && now >= phaseEndsAt && Attack == PlayerAttack.Strong)
            {
                Phase = PlayerAttackPhase.Active;
                phaseStartedAt = now;
                phaseEndsAt = now + strong.ActiveDuration;
                strongPending = true;
            }
            if (Phase == PlayerAttackPhase.Windup && now >= phaseEndsAt && Attack != PlayerAttack.Strong)
            {
                Phase = Attack == PlayerAttack.Slam ? PlayerAttackPhase.Descending : PlayerAttackPhase.Active;
                phaseStartedAt = now;
                phaseEndsAt = now + (IsDescending ? tuning.SlamTimeout : tuning.ActiveDuration);
                // Every executed attack advances the shared combo, whether or not it lands.
                nextStrike = combo.NextStrike;
                previousComboTarget = pendingComboTarget;
                // Emergence rises as it starts; a lift rises only with a target it actually hit.
                launch = Attack == PlayerAttack.Emergence && selection.LaunchSpeed > 0f;
            }
            if (IsDescending && now >= phaseEndsAt) BeginRecovery(now);
            if (IsDescending) HitTargets(false);
            if (Phase == PlayerAttackPhase.Active)
            {
                if (now >= phaseEndsAt)
                {
                    BeginRecovery(now);
                }
                else if (Attack != PlayerAttack.Slam && Attack != PlayerAttack.Strong) HitTargets(false);
            }
            if (Phase == PlayerAttackPhase.Recovery && now >= phaseEndsAt) Phase = PlayerAttackPhase.Ready;
            if (launchPending) { launchPending = false; launch = true; }
            return launch;
        }

        private void BeginRecovery(double now)
        {
            Phase = PlayerAttackPhase.Recovery;
            phaseStartedAt = now;
            comboExpiresAt = now + tuning.ComboWindow;
            phaseEndsAt = now + tuning.Recovery;
            if (Attack != PlayerAttack.Strong) return;
            comboExpiresAt = now;
            phaseEndsAt = now + strong.Recovery;
        }

        // landing: the slam's landing crescent alone (2026-12-02).
        private void HitTargets(bool shockwave, bool landing = false)
        {
            var area = AttackBounds;
            bool dealtDamage = false, killed = false, blocked = false;
            // An attack strikes what its drawn slash covers (2026-12-02, user: 공격 범위도 검기에 맞게, 빨강(상자)은 지워줘,
            // 판정도 맞추기): ground and air swings only that, the spin's ring behind her too; the lift and the emergence besides
            // their box; the slam its dive box while diving and its crescent on landing. Without slashes (sweeps off) the box.
            var sweep = shockwave || (Attack == PlayerAttack.Slam && !landing) ? null : SwingSweep();
            if (shockwave)
                Physics2D.OverlapCircle(shockwaveCenter, tuning.ShockwaveRadius, UnitPhysics2D.Filter(tuning.TargetMask), candidates);
            else if (landing || (sweep.HasValue && PlayerCombatTuning.SweepReplacesBox(Attack)))
            {
                candidates.Clear();
                if (sweep.HasValue) AddSweepCandidates(sweep.Value);
            }
            else
            {
                Physics2D.OverlapBox(area.center, area.size, 0f, UnitPhysics2D.Filter(tuning.TargetMask), candidates);
                if (sweep.HasValue) AddSweepCandidates(sweep.Value);
            }
            for (int i = 0; i < candidates.Count; i++)
            {
                var target = candidates[i].GetComponentInParent<UnitHealth>();
                if (!Damageable(target) || hit.Contains(target) ||
                    !UnitPhysics2D.HasSight(shockwave ? shockwaveCenter : (Vector2)body.bounds.center,
                        candidates[i].bounds.center, tuning.ObstacleMask, obstacles)) continue;
                hit.Add(target);
                Vector2 origin = shockwave ? shockwaveCenter : (Vector2)body.bounds.center;
                Vector2 point = candidates[i].ClosestPoint(origin);
                int healthBefore = target.CurrentHealth;
                int power = owner.Definition.AttackPower;
                if (combo.IsFinisher) power = Mathf.RoundToInt(power * tuning.FinisherDamageMultiplier);
                // Basic swings leave the target's attack running; launches, slams and emergence stop it.
                bool interrupts = shockwave || (Attack != PlayerAttack.Side && Attack != PlayerAttack.Air);
                // Every kind meets the same positional shield check; a blocked attempt deals nothing and ends the chain.
                uint blocks = target.GuardBlockVersion;
                int damage = target.ApplyDamage(power, origin, false, interrupts);
                blocked |= target.GuardBlockVersion != blocks;
                if (damage <= 0) continue;
                if (Attack == PlayerAttack.Lift && !shockwave && !launched) launched = launchPending = true;
                var kind = shockwave ? PlayerAttack.Shockwave : Attack;
                // The spin's ring strikes all round her: those it reaches are struck (and knocked) away from her.
                float away = Spinning ? AwayFrom(candidates[i]) : Facing;
                Vector2 hitDirection = Attack == PlayerAttack.Slam ? Vector2.down :
                    Attack == PlayerAttack.Lift || Attack == PlayerAttack.Emergence ? Vector2.up : Vector2.right * away;
                presentationHits.Enqueue(new PlayerHitPresentation(attackVersion, kind, target, point, hitDirection,
                    damage, healthBefore - target.CurrentHealth, !target.IsAlive));
                dealtDamage = true; // Lethal hits also produce feedback.
                killed |= !target.IsAlive;
                if (target.IsAlive)
                    hitReaction?.Apply(target, shockwave ? new PlayerAttackSelection(PlayerAttack.Shockwave,
                        Facing, Vector2.zero, Vector2.one * tuning.ShockwaveRadius * 2f)
                        : Spinning ? new PlayerAttackSelection(selection.Kind, away, selection.HitOffset, selection.HitSize, selection.LaunchSpeed)
                        : selection, combo);
            }
            // A shield block ends the combo even if another target was hit: the next attack starts a new chain.
            if (blocked) { nextStrike = 1; previousComboTarget = pendingComboTarget = null; blockPending = true; }
            // One request per swing; the slam's descending hit and landing are separate impact stages.
            int stage = shockwave ? 2 : 1;
            if (!dealtDamage || (emittedImpactStages & stage) != 0) return;
            emittedImpactStages |= stage;
            // Only basic swings recoil: lifts rise with their target, slams and emergence own their motion.
            if (!shockwave && (Attack == PlayerAttack.Side || Attack == PlayerAttack.Air))
            {
                float speed = combo.IsFinisher ? tuning.FinisherRecoilSpeed : tuning.RecoilSpeed;
                float duration = combo.IsFinisher ? tuning.FinisherRecoilDuration : tuning.RecoilDuration;
                if (Attack == PlayerAttack.Air) speed *= tuning.AirRecoilMultiplier;
                hasRecoil = speed > 0f && duration > 0f;
                recoilVelocity = -Facing * speed; recoilDuration = duration;
            }
            var strength = Attack == PlayerAttack.Slam ? PlayerImpactStrength.Slam :
                combo.IsFinisher || Attack == PlayerAttack.Lift || Attack == PlayerAttack.Emergence
                    ? PlayerImpactStrength.Heavy : PlayerImpactStrength.Normal;
            Vector2 direction = Attack == PlayerAttack.Slam ? Vector2.down :
                (Attack == PlayerAttack.Side || Attack == PlayerAttack.Air) ? Vector2.right * Facing : Vector2.up;
            if (hasImpact && strength <= pendingImpact.Strength) direction = pendingImpact.Direction;
            pendingImpact = new PlayerImpact(direction, hasImpact && pendingImpact.Strength > strength ? pendingImpact.Strength : strength,
                killed || (hasImpact && pendingImpact.Killed), combo.IsFinisher || (hasImpact && pendingImpact.Finisher));
            hasImpact = true;
        }

        // The drawn slash of this ground swing, in the world (null: none).
        private PlayerLaunchStrike.CrescentReach? SwingSweep()
        {
            var sweep = tuning.SweepFor(Attack, combo.Strike, combo.IsFinisher);
            if (!sweep.HasValue) return null;
            var s = sweep.Value;
            Vector2 center = (Vector2)body.bounds.center + new Vector2(s.center.x * Facing, s.center.y);
            return new PlayerLaunchStrike.CrescentReach { Center = center, Radii = s.radii, From = s.from, To = s.to, Facing = Facing, Lean = s.lean };
        }

        // The ground finisher's spin: its ring goes round her.
        private bool Spinning => Attack == PlayerAttack.Side && combo.IsFinisher && tuning.SweepFor(combo.Strike, true).HasValue;

        private float AwayFrom(Collider2D target)
        {
            float dx = target.bounds.center.x - body.bounds.center.x;
            return Mathf.Abs(dx) > .01f ? Mathf.Sign(dx) : Facing;
        }

        // Adds the monsters inside the sweep (those not already listed).
        private void AddSweepCandidates(PlayerLaunchStrike.CrescentReach sweep)
        {
            // A leaning slash reaches its lean further back at its top.
            float reach = Mathf.Max(sweep.Radii.x, sweep.Radii.y) + Mathf.Abs(sweep.Lean) * sweep.Radii.y;
            Physics2D.OverlapCircle(sweep.Center, reach, UnitPhysics2D.Filter(tuning.TargetMask), sweepCandidates);
            for (int i = 0; i < sweepCandidates.Count; i++)
                if (!candidates.Contains(sweepCandidates[i]) && sweep.Contains(sweepCandidates[i])) candidates.Add(sweepCandidates[i]);
        }

        public void Interrupt(double now)
        {
            Reset();
            stunnedUntil = now + tuning.HitStun;
        }

        public void Reset()
        {
            Phase = PlayerAttackPhase.Ready;
            nextStrike = 1;
            combo = default;
            pendingComboTarget = previousComboTarget = slamFromAbove = null;
            comboExpiresAt = stunnedUntil = 0;
            shockwaveStartedAt = double.NegativeInfinity;
            bufferedAttack = launched = launchPending = hasImpact = hasRecoil = strongPending = false;
            emittedImpactStages = 0;
            pendingImpact = default;
            presentationHits.Clear(); blockPending = false;
            hit.Clear();
        }
    }
}
