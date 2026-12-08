using System.Collections.Generic;
using ActionPlatformer.Cinematics;
using ActionPlatformer.Player;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Flow
{
    // 2026-12-08 team spec 월드/트리거 · 콘텐츠/적등장: a box on the map holds enemies placed in the level, unseen and idle,
    // until the player's body first comes into the box. Then they act from where they were placed.
    // The body is checked where it is each frame, like CutsceneTrigger: walking or jumping in and arriving by teleport
    // count, a teleport whose path only crosses the box does not. It fires once; a killed enemy never comes back.
    // Put the trigger outside an encounter's enemy root, so it is awake (and hides its enemies) from the scene start.
    // Placing (prefab Prefabs/Environment/EnemySpawnTrigger): size the box, then put enemies under its Enemies child
    // anywhere in the level (where they stand is where they come out), or list them in Enemies below. The Scene view
    // draws the box and a line to each enemy.
    // After a cutscene (12-08): on the cutscene's CutsceneRunner, add this trigger to its Completed event and pick
    // EnemySpawnTrigger.Spawn; turn Spawn On Enter off if the box should not bring them out by itself.
    // Cutscenes around the fight (12-08): Before Fight plays on the entry (or Spawn) and the enemies come out when it
    // ends, however it ends; After Fight plays once every enemy it brought out is beaten (tried each frame until the
    // runner accepts, e.g. after a kill's hit stop). A Before Fight runner that cannot start brings the enemies out at once.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class EnemySpawnTrigger : MonoBehaviour
    {
        private static readonly HashSet<GameObject> held = new HashSet<GameObject>();

        [Tooltip("The box the player's body walks or teleports into.")]
        [SerializeField] private BoxCollider2D area;
        [Tooltip("Enemies placed in the level. They are hidden at the start and come out together on the first entry.")]
        [SerializeField] private GameObject[] enemies = new GameObject[0];
        [Tooltip("Every child of this is held too, so enemies dropped under it need no listing.")]
        [SerializeField] private Transform enemyRoot;
        [Tooltip("Off: entering the box does nothing; the enemies come out only when Spawn() is called, " +
            "e.g. from a CutsceneRunner's Completed event (after the dialogue or cutscene ends).")]
        [SerializeField] private bool spawnOnEnter = true;
        [Tooltip("Optional. Empty uses the stage's player, else the first player in the scene.")]
        [SerializeField] private PlayerUnit player;
        [Tooltip("Optional. Plays when the fight is triggered; the enemies come out when it ends.")]
        [SerializeField] private CutsceneRunner beforeFight;
        [Tooltip("Optional. Plays once every enemy this trigger brought out has been beaten.")]
        [SerializeField] private CutsceneRunner afterFight;
        private Collider2D body;
        private bool wasInside, introPlaying, outroPending;

        public bool HasFired { get; private set; }
        // Every enemy this trigger brought out is dead (After Fight then plays).
        public bool FightOver { get; private set; }

        // StageProgress counts a held enemy as still to beat, and does not need it awake when its group starts.
        public static bool IsHolding(Component unit) => unit != null && held.Contains(unit.gameObject);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => held.Clear();

        // For enemies set up in code (tests); the inspector list is held on Awake.
        public void Configure(GameObject[] spawned, PlayerUnit target = null, bool spawnOnEnter = true,
            CutsceneRunner before = null, CutsceneRunner after = null)
        {
            Release();
            StopIntro();
            enemies = spawned ?? new GameObject[0];
            player = target;
            this.spawnOnEnter = spawnOnEnter;
            beforeFight = before;
            afterFight = after;
            HasFired = FightOver = false;
            wasInside = outroPending = false;
            Hold();
        }

        private void Awake()
        {
            if (area == null) area = GetComponent<BoxCollider2D>();
            area.isTrigger = true;
            enemies = Gathered();
            Hold();
        }

        private void OnDestroy()
        {
            Release();
            StopIntro();
        }

        // The listed enemies plus every child of the enemy root, each once.
        private GameObject[] Gathered()
        {
            var all = new List<GameObject>();
            if (enemies != null) foreach (var e in enemies) if (e != null && !all.Contains(e)) all.Add(e);
            if (enemyRoot != null)
                foreach (Transform child in enemyRoot) if (!all.Contains(child.gameObject)) all.Add(child.gameObject);
            return all.ToArray();
        }

        // Only enemies standing in a scene. A prefab asset dragged in from the Project window is not one: switching it
        // would change the prefab everywhere. The inspector turns such drops into placed enemies (EnemySpawnTriggerEditor).
        private static bool IsPlaced(GameObject enemy) => enemy != null && enemy.scene.IsValid();

        private void Hold()
        {
            if (HasFired || enemies == null) return;
            foreach (var enemy in enemies)
            {
                if (enemy == null) continue;
                if (!IsPlaced(enemy))
                {
                    Debug.LogError($"Enemy spawn trigger '{name}' lists the prefab asset '{enemy.name}'. Put the enemy in the scene " +
                        "(under the trigger's Enemies child) instead; the prefab itself is left alone.", this);
                    continue;
                }
                enemy.SetActive(false);
                held.Add(enemy);
            }
        }

        private void Release()
        {
            if (enemies == null) return;
            foreach (var enemy in enemies) if (enemy != null) held.Remove(enemy);
        }

        private void Update()
        {
            if (HasFired) { WatchFight(); return; }
            if (introPlaying || !spawnOnEnter || area == null || !area.isActiveAndEnabled) return;
            var target = player != null ? player : GameManager.Existing != null ? GameManager.Existing.Player : null;
            if (target == null) target = player = FindFirstObjectByType<PlayerUnit>();
            if (target == null || !target.isActiveAndEnabled) return;
            if (body == null || body.attachedRigidbody == null || body.attachedRigidbody.gameObject != target.gameObject)
                body = target.GetComponent<Collider2D>();
            if (body == null || !body.isActiveAndEnabled) return;
            bool inside = area.Distance(body).isOverlapped;
            if (inside && !wasInside) Spawn();
            wasInside = inside;
        }

        private void WatchFight()
        {
            if (!FightOver)
            {
                foreach (var enemy in enemies)
                    if (IsPlaced(enemy) && enemy.TryGetComponent<UnitHealth>(out var health) && health.IsAlive) return;
                FightOver = true;
                outroPending = afterFight != null;
            }
            if (outroPending && afterFight.TryPlay()) outroPending = false;
        }

#if UNITY_EDITOR
        private static readonly Color ZoneColor = new Color(1f, .3f, .35f, .18f), EdgeColor = new Color(1f, .3f, .35f, .9f);

        private void OnDrawGizmos()
        {
            var box = area != null ? area : GetComponent<BoxCollider2D>();
            if (box == null) return;
            var b = box.bounds;
            Gizmos.color = ZoneColor;
            Gizmos.DrawCube(b.center, b.size);
            Gizmos.color = EdgeColor;
            Gizmos.DrawWireCube(b.center, b.size);
            foreach (var e in Application.isPlaying ? enemies : Gathered())
                if (e != null) Gizmos.DrawLine(b.center, e.transform.position);
        }
#endif

        // Brings the held enemies out now, once. For inspector events such as a CutsceneRunner's Completed.
        public void Spawn()
        {
            if (HasFired || introPlaying) return;
            if (beforeFight != null && beforeFight.TryPlay())
            {
                introPlaying = true;
                beforeFight.Finished += OnIntroFinished;
                return;
            }
            Fire();
        }

        private void OnIntroFinished(CutsceneEndReason reason)
        {
            StopIntro();
            if (this != null && isActiveAndEnabled) Fire(); // not while the scene is being torn down
        }

        private void StopIntro()
        {
            if (beforeFight != null) beforeFight.Finished -= OnIntroFinished;
            introPlaying = false;
        }

        private void Fire()
        {
            HasFired = true;
            Release();
            foreach (var enemy in enemies)
                if (IsPlaced(enemy)) enemy.SetActive(true);
        }
    }
}
