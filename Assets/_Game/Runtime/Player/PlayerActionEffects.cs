using UnityEngine;

namespace ActionPlatformer.Player
{
    // Owned and reset by PlayerVisual. Effects observe facts; they never advance gameplay.
    internal sealed class PlayerActionEffects
    {
        private readonly Transform owner;
        private readonly ActionPlatformer.Presentation.PlayerVfxProfile profile;
        // A teleport bursts at its departure and its arrival only: nothing is drawn between them (2026-12-03, user: 글리치
        // 시 시작 -> 끝 위치로 이어지는 선 vfx 제거 — the streak and the older row of sparks along the path are gone).
        private const int MaxGlitchSparks = 2;
        private readonly Sprite[] slashFrames, sparkFrames;
        private readonly float slashSize, sparkSize, sparkFps;
        private readonly SpriteRenderer slash;
        private readonly SpriteRenderer[] sparks = new SpriteRenderer[MaxGlitchSparks];
        private Vector2 glitchFrom, glitchTo;
        private float glitchAge;
        private int sparkCount;
        private int glitchStartedFrame = -1;
        private readonly SpriteRenderer[] transferSparks = new SpriteRenderer[8];
        private readonly Vector2[] transferPositions = new Vector2[8];
        private readonly double[] transferStarted = new double[8];
        private int nextTransferSpark;
        private readonly MaterialPropertyBlock palette = new MaterialPropertyBlock();
        // The charged strike's long crescent (2026-11-30): started where she stood when the windup ended, facing as she
        // faced, then played on game time (frozen by hit stop) to its end, past the attack's own recovery.
        // Aimed up it draws its own rising crescent the same way (2026-12-06, user: 위쪽 강타 검기 vfx를 어울리게 새로 만들어봐).
        private readonly Sprite[] strongFrames, strongUpFrames;
        private readonly float strongFps;
        private readonly SpriteRenderer strongSlash;
        private uint strongVersion;
        private bool strongPlaying, strongFlip;
        private float strongAge;
        private Vector2 strongOrigin;
        private Sprite[] strongPlayingFrames;
        // The ground combo's swings (2026-12-02): the strong crescent's drawing at half size (the finisher's spin: a ring),
        // started the same way (where she stood when the windup ended, facing as she faced) and left to play out there.
        // Two renderers, so a quick next swing does not cut the last one short.
        private readonly SpriteRenderer[] arcs = new SpriteRenderer[2];
        private readonly Sprite[][] arcFrames = new Sprite[2][];
        private readonly float[] arcAge = new float[2];
        private readonly Vector2[] arcOrigin = new Vector2[2];
        private readonly bool[] arcFlip = new bool[2], arcPlaying = new bool[2];
        // The lift's arch rides on her instead of staying put (12-02, user: vfx도 따라가야함): the lift and the emergence (which
        // swings the lift's motion) carry her up while it plays.
        private readonly bool[] arcFollow = new bool[2];
        // The slam's landing blade rises through her middle (12-02, front-on kneeling landing) and is drawn in front of
        // everything, covering her (12-02 night, user: vfx가 제일 앞단에 보이게); every other crescent just in front of her.
        private readonly bool[] arcOnTop = new bool[2];
        private readonly int arcFrontOrder, arcTopOrder;
        private readonly float arcFps;
        private uint arcVersion;

        public PlayerActionEffects(Transform owner, SpriteRenderer source, Sprite[] slashFrames, Sprite[] sparkFrames,
            float slashSize, float sparkSize, float sparkFps, float sparkSpacing, float sparkInterval, Material effectMaterial,
            ActionPlatformer.Presentation.PlayerVfxProfile profile = null)
        {
            this.owner = owner;
            this.profile = profile;
            this.slashFrames = slashFrames;
            this.sparkFrames = sparkFrames;
            this.slashSize = Mathf.Max(.01f, slashSize);
            this.sparkSize = Mathf.Max(.01f, sparkSize);
            this.sparkFps = Mathf.Max(1, sparkFps);
            // sparkSpacing and sparkInterval spaced the old sparks along the path; nothing uses them now.
            slash = Create("Basic attack slash", source, effectMaterial);
            for (int i = 0; i < sparks.Length; i++) sparks[i] = Create("Glitch spark " + i, source, effectMaterial);
            // Authored pixels carry their own palette: neutralize the shared material's tint on that renderer only.
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < transferSparks.Length; i++)
            {
                transferSparks[i] = Create("Transfer spark " + i, source, effectMaterial);
                transferStarted[i] = double.NegativeInfinity;
            }
            strongFrames = profile?.StrongSlashFrames;
            strongUpFrames = profile?.StrongUpSlashFrames;
            strongFps = Mathf.Max(1f, profile != null ? profile.StrongSlashFps : 60f);
            strongSlash = Create("Strong slash", source, effectMaterial);
            strongSlash.GetPropertyBlock(block); block.SetColor("_PrimaryColor", Color.white); block.SetColor("_AccentColor", Color.white);
            strongSlash.SetPropertyBlock(block);
            arcFps = Mathf.Max(1f, profile != null ? profile.GroundArcFps : 60f);
            arcFrontOrder = source.sortingOrder + 3;
            arcTopOrder = source.sortingOrder + 4;
            for (int i = 0; i < arcs.Length; i++)
            {
                arcs[i] = Create("Ground arc " + i, source, effectMaterial);
                arcs[i].GetPropertyBlock(block); block.SetColor("_PrimaryColor", Color.white); block.SetColor("_AccentColor", Color.white);
                arcs[i].SetPropertyBlock(block);
            }
        }

        public void Burst(Vector2 point)
        {
            transferPositions[nextTransferSpark] = point;
            transferStarted[nextTransferSpark] = Time.unscaledTimeAsDouble;
            nextTransferSpark = (nextTransferSpark + 1) % transferSparks.Length;
        }

        public void Tick(IPlayerActionState actions, float deltaTime, int variant = 0, bool reactionBlocksAttack = false)
        {
            if (actions == null || reactionBlocksAttack || actions.ReactionPresentation.Kind == PlayerReaction.Die ||
                (actions.ReactionPresentation.Kind == PlayerReaction.Hit && actions.AttackPhase == PlayerAttackPhase.Ready))
            {
                Reset(actions?.GlitchPresentation.Version ?? 0);
                return;
            }
            var attack = actions.AttackPresentation;
            for (int i = 0; i < transferSparks.Length; i++)
            {
                var burst = transferSparks[i];
                double age = Time.unscaledTimeAsDouble - transferStarted[i];
                bool visible = HasFrames(sparkFrames) && age >= 0 && age < sparkFrames.Length / sparkFps;
                burst.enabled = visible;
                if (!visible) continue;
                burst.sprite = sparkFrames[(int)(age * sparkFps)];
                Place(burst, transferPositions[i], sparkSize);
            }
            var phase = actions.AttackPhase;
            // Every slash traces the sword trail drawn into its sprite (user decision 2026-11-30): the old rotated arcs of
            // lift, emergence and slam are gone. Without traced frames the side and air combos fall back to the older art.
            // The strong strike draws its own long crescent; aimed up, or down in the air, it plays the lift's or the first
            // air swing's pose and draws that swing's crescent instead (2026-12-06, user: 강타 방향에 따른 애니메이션 전환,
            // 검기도 같이 바꾸기; its hit area stays its own).
            // Aimed up it draws its own rising crescent (same day, user: 위쪽 강타 검기 vfx를 어울리게 새로 만들어봐); without
            // that art, the lift's arch.
            bool strong = attack.Kind == PlayerAttack.Strong;
            var strongSwing = strong ? StrongAim.SwingFor(actions.StrongDirection, attack.Airborne) : StrongSwing.Level;
            var strongCrescent = !strong ? null : strongSwing == StrongSwing.Level ? strongFrames
                : strongSwing == StrongSwing.Rising && HasFrames(strongUpFrames) ? strongUpFrames : null;
            bool ownStrong = HasFrames(strongCrescent);
            RenderStrong(actions, strongCrescent, ownStrong && (phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery));
            // Every sword swing draws its crescent (12-02): the ground combo (the finisher's spin a ring), the air swings, the
            // lift, the emergence and the slam's landing. The strong strike has its own above.
            var arcSwingFrames = ownStrong || (strong && strongSwing == StrongSwing.Level) ? null
                : strong ? profile?.AttackArcFrames(strongSwing == StrongSwing.Rising ? PlayerAttack.Lift : PlayerAttack.Air, 0)
                : profile?.AttackArcFrames(attack.Kind, variant);
            bool arcSwing = HasFrames(arcSwingFrames);
            RenderArcs(actions, arcSwing && (phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery) ? arcSwingFrames : null);
            var trailKind = !strong ? attack.Kind : strongSwing == StrongSwing.Rising ? PlayerAttack.Lift
                : strongSwing == StrongSwing.Falling || attack.Airborne ? PlayerAttack.Air : PlayerAttack.Side;
            int trailVariant = strong ? 0 : variant;
            bool combo = trailKind == PlayerAttack.Side || trailKind == PlayerAttack.Air;
            // Picked like the sprite (combos by the alternating swing), so the arc lies on the crescent the sprite draws.
            var trailFrames = profile?.TrailSlashFrames(trailKind, trailVariant, attack.Finisher || strong);
            bool traced = HasFrames(trailFrames);
            var comboFrames = combo && !traced ? profile?.ComboSlashFrames(strong ? 3 : attack.Strike) : null;
            bool authoredCombo = traced || HasFrames(comboFrames);
            var frames = traced ? trailFrames : authoredCombo ? comboFrames : combo ? slashFrames : null;
            // The traced slash follows the swing: nothing while the blade is drawn back (or, for the slam, while it hovers
            // and dives), the whole arc with the hit (the sprite's crescent frame), then its tail in recovery.
            bool swinging = phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery ||
                (!traced && phase == PlayerAttackPhase.Windup);
            // With its own crescent the strong strike draws nothing here, nor does any swing that draws its crescent above
            // (2026-12-02); the traced trails are left for a profile without crescents.
            bool ownSlash = arcSwing || (attack.Kind == PlayerAttack.Side && variant == PlayerAttackAlternation.OwnSlash);
            slash.enabled = !actions.IsUnderground && HasFrames(frames) && swinging && !ownStrong && !ownSlash;
            if (slash.enabled)
            {
                float progress = traced
                    ? phase == PlayerAttackPhase.Active ? Mathf.Lerp(0f, .5f, attack.PhaseProgress) : Mathf.Lerp(.5f, 1f, attack.PhaseProgress)
                    : phase == PlayerAttackPhase.Windup ? .2f : phase == PlayerAttackPhase.Active
                        ? Mathf.Lerp(.2f, .55f, attack.PhaseProgress) : Mathf.Lerp(.55f, 1f, attack.PhaseProgress);
                slash.sprite = frames[Mathf.Min(frames.Length - 1, (int)(progress * frames.Length))];
                slash.flipX = actions.Facing < 0f;
                slash.flipY = !authoredCombo && variant == 1;
                slash.transform.rotation = Quaternion.identity;
                if (traced) PlaceNative(slash, owner.position);
                else
                {
                    // Older art draws its arc beside a pivot on the character and is fitted to the slash size.
                    Place(slash, owner.position, slashSize);
                    if (authoredCombo)
                        slash.transform.localScale = Vector3.Scale(slash.transform.localScale,
                            new Vector3(1, slash.sprite.bounds.size.y / slash.sprite.bounds.size.x, 1));
                }
                // Authored cyan/red pixels already carry their palette. Keep the same material,
                // but neutralize its tint only on this renderer (never on shared glitch sparks).
                Color color = authoredCombo ? Color.white : PlayerContactEffects.ColorFor(attack.Kind);
                slash.GetPropertyBlock(palette); palette.SetColor("_PrimaryColor", color); palette.SetColor("_AccentColor", color);
                slash.SetPropertyBlock(palette);
            }

            if (glitchStartedFrame != Time.frameCount) glitchAge += Mathf.Max(0, deltaTime);
            for (int i = 0; i < sparks.Length; i++)
            {
                var spark = sparks[i];
                if (i >= sparkCount) { spark.enabled = false; continue; }
                // Both ends burst at once: the departure (0) and the arrival (1).
                int frame = Mathf.FloorToInt(glitchAge * sparkFps);
                spark.enabled = frame >= 0 && frame < sparkFrames.Length;
                if (!spark.enabled) continue;
                spark.sprite = sparkFrames[frame];
                Place(spark, i == 0 ? glitchFrom : glitchTo, sparkSize);
            }
        }

        // A new strike (by its attack version) restarts the crescent (frames: the level or the rising one); a running one
        // plays on whatever she does next.
        private void RenderStrong(IPlayerActionState actions, Sprite[] frames, bool swinging)
        {
            var attack = actions.AttackPresentation;
            if (swinging && HasFrames(frames) && attack.Version != strongVersion)
            {
                strongVersion = attack.Version;
                strongPlaying = true;
                strongPlayingFrames = frames;
                strongAge = 0f;
                strongOrigin = owner.position;
                strongFlip = actions.Facing < 0f;
            }
            else if (strongPlaying) strongAge += Time.deltaTime;
            int frame = Mathf.FloorToInt(strongAge * strongFps);
            if (strongPlaying && frame >= strongPlayingFrames.Length) strongPlaying = false;
            strongSlash.enabled = strongPlaying;
            if (!strongPlaying) return;
            strongSlash.sprite = strongPlayingFrames[frame];
            strongSlash.flipX = strongFlip;
            PlaceNative(strongSlash, strongOrigin);
        }

        // frames: a swing whose crescent starts now (if this attack version has not started one yet). Running crescents
        // play on whatever she does next; a new one takes a free renderer, else the one furthest along.
        private void RenderArcs(IPlayerActionState actions, Sprite[] frames)
        {
            int started = -1;
            var attack = actions.AttackPresentation;
            if (frames != null && attack.Version != arcVersion)
            {
                arcVersion = attack.Version;
                started = !arcPlaying[0] ? 0 : !arcPlaying[1] ? 1 : arcAge[0] >= arcAge[1] ? 0 : 1;
                arcPlaying[started] = true;
                arcFrames[started] = frames;
                arcAge[started] = 0f;
                arcOrigin[started] = owner.position;
                arcFlip[started] = actions.Facing < 0f;
                arcFollow[started] = attack.Kind == PlayerAttack.Lift || attack.Kind == PlayerAttack.Emergence;
                arcOnTop[started] = attack.Kind == PlayerAttack.Slam;
            }
            for (int i = 0; i < arcs.Length; i++)
            {
                if (arcPlaying[i] && i != started) arcAge[i] += Time.deltaTime;
                int frame = Mathf.FloorToInt(arcAge[i] * arcFps);
                if (arcPlaying[i] && frame >= arcFrames[i].Length) arcPlaying[i] = false;
                arcs[i].enabled = arcPlaying[i];
                if (!arcPlaying[i]) continue;
                arcs[i].sprite = arcFrames[i][frame];
                arcs[i].flipX = arcFlip[i];
                arcs[i].sortingOrder = arcOnTop[i] ? arcTopOrder : arcFrontOrder;
                PlaceNative(arcs[i], arcFollow[i] ? (Vector2)owner.position : arcOrigin[i]);
            }
        }

        private static float Inverse(float scale) => Mathf.Abs(scale) < 1e-4f ? 1f : 1f / Mathf.Abs(scale);

        public void PlayGlitch(PlayerGlitchPresentation glitch)
        {
            glitchFrom=glitch.From; glitchTo=glitch.To; glitchAge=0; glitchStartedFrame=Time.frameCount;
            float distance=Vector2.Distance(glitchFrom,glitchTo);
            // One burst at each end (one for a teleport that goes nowhere); nothing between them.
            sparkCount=!HasFrames(sparkFrames)?0:distance<.001f?1:2;
        }

        // A pooled bank handed to a new owner (a new player after a reload) forgets the attack versions it last drew: the
        // new owner's attacks count from 1 again and its first swing must still draw its crescent.
        public void ForgetAttacks()
        {
            arcVersion = 0;
            strongVersion = 0;
        }

        public void Reset(uint glitchVersion)
        {
            glitchStartedFrame = -1;
            slash.enabled = false;
            strongSlash.enabled = false;
            strongPlaying = false;
            for (int i = 0; i < arcs.Length; i++) { arcs[i].enabled = false; arcPlaying[i] = false; }
            foreach (var spark in sparks) spark.enabled = false;
            glitchAge = 0;
            sparkCount = 0;
            for (int i = 0; i < transferSparks.Length; i++)
            { transferSparks[i].enabled = false; transferStarted[i] = double.NegativeInfinity; }
        }

        private SpriteRenderer Create(string name, SpriteRenderer source, Material effectMaterial)
        {
            var child = new GameObject(name);
            child.transform.SetParent(owner, false);
            var renderer = child.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = effectMaterial != null ? effectMaterial : source.sharedMaterial;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder + 3;
            renderer.enabled = false;
            return renderer;
        }

        private void Place(SpriteRenderer renderer, Vector2 position, float size)
        {
            renderer.transform.SetPositionAndRotation(new Vector3(position.x, position.y, owner.position.z), Quaternion.identity);
            var scale = owner.lossyScale;
            var spriteSize = renderer.sprite.bounds.size;
            renderer.transform.localScale = new Vector3(size / (Mathf.Abs(scale.x) * spriteSize.x),
                size / (Mathf.Abs(scale.y) * spriteSize.y), 1f);
        }

        // At the sprite's own pixel size: its pivot sits on the hero's pivot, so the art lines up with the hero's pixels.
        private void PlaceNative(SpriteRenderer renderer, Vector2 position)
        {
            renderer.transform.position = new Vector3(position.x, position.y, owner.position.z);
            var scale = owner.lossyScale;
            renderer.transform.localScale = new Vector3(Inverse(scale.x), Inverse(scale.y), 1f);
        }

        private static bool HasFrames(Sprite[] frames) => frames != null && frames.Length > 0;
    }
}
