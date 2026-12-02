using UnityEngine;

namespace ActionPlatformer.Player
{
    // Owned and reset by PlayerVisual. Effects observe facts; they never advance gameplay.
    internal sealed class PlayerActionEffects
    {
        private readonly Transform owner;
        private readonly ActionPlatformer.Presentation.PlayerVfxProfile profile;
        private const int MaxGlitchSparks = 16;
        private readonly Sprite[] slashFrames, sparkFrames;
        private readonly float slashSize, sparkSize, sparkFps, sparkSpacing, sparkInterval;
        private readonly SpriteRenderer slash;
        private readonly SpriteRenderer[] sparks = new SpriteRenderer[MaxGlitchSparks];
        // The straight streak between the endpoints (PixelFX tile, left-edge pivot, +x = travel). Without its frames
        // the older row of small sparks fills the path instead.
        private readonly Sprite[] streakFrames;
        private readonly float streakFps, streakDrawTime, streakRetract;
        private readonly SpriteRenderer streak;
        private bool Streaking => HasFrames(streakFrames);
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
        private readonly Sprite[] strongFrames;
        private readonly float strongFps;
        private readonly SpriteRenderer strongSlash;
        private uint strongVersion;
        private bool strongPlaying, strongFlip;
        private float strongAge;
        private Vector2 strongOrigin;
        private bool StrongAuthored => HasFrames(strongFrames);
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
            this.sparkSpacing = Mathf.Max(.1f, sparkSpacing);
            this.sparkInterval = Mathf.Max(.001f, sparkInterval);
            slash = Create("Basic attack slash", source, effectMaterial);
            for (int i = 0; i < sparks.Length; i++) sparks[i] = Create("Glitch spark " + i, source, effectMaterial);
            streakFrames = profile?.GlitchStreakFrames;
            streakFps = Mathf.Max(1f, profile != null ? profile.GlitchStreakFps : 30f);
            streakDrawTime = Mathf.Max(0f, profile != null ? profile.GlitchStreakDrawTime : 0f);
            streakRetract = Mathf.Clamp01(profile != null ? profile.GlitchStreakRetractStart : .6f);
            streak = Create("Glitch streak", source, effectMaterial);
            // Tiled at art-pixel size along the path, under the endpoint bursts.
            streak.drawMode = SpriteDrawMode.Tiled; streak.tileMode = SpriteTileMode.Continuous;
            streak.sortingOrder = source.sortingOrder + 2;
            // Authored teal/red pixels carry their own palette: neutralize the shared material's tint on this renderer only.
            var block = new MaterialPropertyBlock();
            streak.GetPropertyBlock(block); block.SetColor("_PrimaryColor", Color.white); block.SetColor("_AccentColor", Color.white);
            streak.SetPropertyBlock(block);
            for (int i = 0; i < transferSparks.Length; i++)
            {
                transferSparks[i] = Create("Transfer spark " + i, source, effectMaterial);
                transferStarted[i] = double.NegativeInfinity;
            }
            strongFrames = profile?.StrongSlashFrames;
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
            // The strong strike plays the first ground/air swing (the lift when aimed up), so it traces that swing's
            // finisher arc.
            bool strong = attack.Kind == PlayerAttack.Strong;
            RenderStrong(actions, strong && (phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery));
            // Every sword swing draws its crescent (12-02): the ground combo (the finisher's spin a ring), the air swings, the
            // lift, the emergence and the slam's landing. The strong strike has its own above.
            var arcSwingFrames = strong ? null : profile?.AttackArcFrames(attack.Kind, variant);
            bool arcSwing = HasFrames(arcSwingFrames);
            RenderArcs(actions, arcSwing && (phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery) ? arcSwingFrames : null);
            var trailKind = !strong ? attack.Kind : actions.StrongDirection.y > .7f ? PlayerAttack.Lift
                : attack.Airborne ? PlayerAttack.Air : PlayerAttack.Side;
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
            slash.enabled = !actions.IsUnderground && HasFrames(frames) && swinging && !(strong && StrongAuthored) && !ownSlash;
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
                // The departure bursts at once. With the streak, the arrival bursts as the line reaches it; without it,
                // the arrival is immediate too and smaller sparks pop along the path in order.
                bool endpoint = i == 0 || i == sparkCount - 1;
                float delay = !endpoint ? i * sparkInterval : Streaking && i > 0 ? streakDrawTime : 0f;
                float age = glitchAge - delay;
                int frame = Mathf.FloorToInt(age * sparkFps);
                spark.enabled = frame >= 0 && frame < sparkFrames.Length;
                if (!spark.enabled) continue;
                spark.sprite = sparkFrames[frame];
                float along = sparkCount == 1 ? 0 : (float)i / (sparkCount - 1);
                Place(spark, Vector2.Lerp(glitchFrom, glitchTo, along), sparkSize * (endpoint ? 1f : .5f));
            }
            RenderStreak();
        }

        // A new strike (by its attack version) restarts the crescent; a running one plays on whatever she does next.
        private void RenderStrong(IPlayerActionState actions, bool swinging)
        {
            if (!StrongAuthored) { strongSlash.enabled = false; return; }
            var attack = actions.AttackPresentation;
            if (swinging && attack.Version != strongVersion)
            {
                strongVersion = attack.Version;
                strongPlaying = true;
                strongAge = 0f;
                strongOrigin = owner.position;
                strongFlip = actions.Facing < 0f;
            }
            else if (strongPlaying) strongAge += Time.deltaTime;
            int frame = Mathf.FloorToInt(strongAge * strongFps);
            if (strongPlaying && frame >= strongFrames.Length) strongPlaying = false;
            strongSlash.enabled = strongPlaying;
            if (!strongPlaying) return;
            strongSlash.sprite = strongFrames[frame];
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

        // Shoots from the departure to the arrival in the draw time (fast start), plays its frames, and once
        // RetractStart of them has passed pulls its tail in from the departure side until it is gone.
        private void RenderStreak()
        {
            float distance = Vector2.Distance(glitchFrom, glitchTo);
            float life = Streaking ? streakFrames.Length / streakFps : 0f;
            streak.enabled = Streaking && glitchStartedFrame >= 0 && distance > .001f && glitchAge < life;
            if (!streak.enabled) return;
            streak.sprite = streakFrames[Mathf.Min(streakFrames.Length - 1, Mathf.FloorToInt(glitchAge * streakFps))];
            float head = streakDrawTime <= 0f ? 1f : Mathf.Clamp01(glitchAge / streakDrawTime);
            head = 1f - (1f - head) * (1f - head);
            float retractFrom = life * streakRetract;
            float tail = life <= retractFrom ? 0f : Mathf.Clamp01((glitchAge - retractFrom) / (life - retractFrom));
            float length = (head - tail) * distance;
            if (length <= .001f) { streak.enabled = false; return; }
            Vector2 direction = (glitchTo - glitchFrom) / distance, start = glitchFrom + direction * (tail * distance);
            var t = streak.transform;
            t.SetPositionAndRotation(new Vector3(start.x, start.y, owner.position.z),
                Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg));
            // Cancel the owner's scale so the tile keeps its art-pixel size and the streak is exactly the path long.
            var scale = owner.lossyScale;
            t.localScale = new Vector3(Inverse(scale.x), Inverse(scale.y), 1f);
            streak.size = new Vector2(length, streak.sprite.bounds.size.y);
        }

        private static float Inverse(float scale) => Mathf.Abs(scale) < 1e-4f ? 1f : 1f / Mathf.Abs(scale);

        public void PlayGlitch(PlayerGlitchPresentation glitch)
        {
            glitchFrom=glitch.From; glitchTo=glitch.To; glitchAge=0; glitchStartedFrame=Time.frameCount;
            float distance=Vector2.Distance(glitchFrom,glitchTo);
            // With the streak only the two endpoint bursts remain; the line itself fills the path.
            sparkCount=!HasFrames(sparkFrames)?0:distance<.001f?1:Streaking?2:Mathf.Clamp(Mathf.CeilToInt(distance/sparkSpacing)+1,2,sparks.Length);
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
            streak.enabled = false;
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
