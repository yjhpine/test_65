using ActionPlatformer.Cinematics;
using ActionPlatformer.Player;
using ActionPlatformer.Units.Features;
using System.Collections.Generic;
using ActionPlatformer.Units;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ActionPlatformer.Flow
{
    // Scene-side stage wiring. The persistent GameManager owns every flow rule and the HUD.
    [DisallowMultipleComponent]
    public sealed class StageLayout : MonoBehaviour
    {
        [SerializeField] private PlayerUnit player;
        [SerializeField] private UnitHealth[] requiredEnemies;
        [SerializeField] private StageGoal goal;
        [SerializeField] private CutsceneCoordinator cinematics;
        [Tooltip("Optional one-shot reveal after the final encounter, before the player can finish at the goal.")]
        [SerializeField] private CutsceneRunner finalWaveCutscene;
        [Tooltip("Optional ordered encounter loop. Empty keeps the original single-stage objective.")]
        [SerializeField] private StageEncounter[] encounters;
        [Tooltip("Optional boss arena after the last encounter. Defeating the boss clears the stage in place of the exit goal.")]
        [SerializeField] private StageBoss bossArena;
        [SerializeField] private LayerMask transferTerrainMask = 1;

        public PlayerUnit Player => player;
        public UnitHealth[] RequiredEnemies => requiredEnemies;
        public StageGoal Goal => goal;
        public CutsceneCoordinator Cinematics => cinematics;
        public CutsceneRunner FinalWaveCutscene => finalWaveCutscene;
        public StageEncounter[] Encounters => encounters;
        public StageBoss BossArena => bossArena;
        public LayerMask TransferTerrainMask => transferTerrainMask;

        // First layout under the scene roots, inactive objects included.
        public static StageLayout FindIn(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var layout = root.GetComponentInChildren<StageLayout>(true);
                if (layout != null) return layout;
            }
            return null;
        }

        // Registering in Start lets sceneLoaded callbacks adjust the wiring first.
        private void Start()
        {
            FillFromScene();
            var game = GameManager.Instance;
            if (game == null) Debug.LogError("StageLayout could not find the GameManager.", this);
            else game.Register(this);
        }

        // Left empty (as in the prefab), the player and the cutscene coordinator are the ones in this scene,
        // and an encounter with no enemies listed takes the units under its enemy root.
        private void FillFromScene()
        {
            if (player == null) player = FindInScene<PlayerUnit>(gameObject.scene, false);
            if (cinematics == null) cinematics = FindInScene<CutsceneCoordinator>(gameObject.scene, true);
            if (encounters == null) return;
            var playerHealth = player != null ? player.GetComponent<UnitHealth>() : null;
            foreach (var encounter in encounters) encounter?.TakeEnemiesFromRoot(playerHealth);
        }

        public static T FindInScene<T>(Scene scene, bool includeInactive) where T : Component
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(includeInactive);
                if (found != null) return found;
            }
            return null;
        }

        // What would stop this stage from starting, in words (the Inspector shows it; a rejected stage logs the first).
        // Empty fields are read the way Start fills them, so the prefab's blanks are not problems.
        public List<string> FindProblems()
        {
            var problems = new List<string>();
            var scene = gameObject.scene;
            var stagePlayer = player != null ? player : FindInScene<PlayerUnit>(scene, false);
            UnitHealth playerHealth = null;
            if (stagePlayer == null) problems.Add("플레이어가 없어요: 씬에 Player 프리팹을 놓으세요.");
            else if (!stagePlayer.TryGetComponent(out playerHealth) || !stagePlayer.TryGetComponent<PlayerInput>(out _) ||
                     !stagePlayer.TryGetComponent<Collider2D>(out _))
                problems.Add("플레이어에 UnitHealth·PlayerInput·Collider2D 중 빠진 것이 있어요.");
            if (goal == null || !goal.IsConfigured) problems.Add("목표(출구 StageGoal)가 없거나 트리거·표시 연결이 빠졌어요.");
            if (scene.buildIndex < 0) problems.Add("씬이 Build Settings에 없어요.");
            if (bossArena != null && !bossArena.IsConfigured) problems.Add("보스 구역 연결이 빠졌어요.");
            if (encounters == null || encounters.Length == 0)
            {
                if (requiredEnemies == null || requiredEnemies.Length == 0)
                    problems.Add("웨이브가 없어요: Encounters에 웨이브를 넣으세요.");
                else CheckEnemies("필수 적", requiredEnemies, null, playerHealth, new HashSet<UnitHealth>(), problems);
                return problems;
            }
            var seen = new HashSet<UnitHealth>();
            for (int i = 0; i < encounters.Length; i++)
            {
                var room = encounters[i];
                string name = $"웨이브 {i + 1}";
                if (room == null) { problems.Add($"{name} 설정이 비어 있어요."); continue; }
                if (room.EnemyRoot == null) problems.Add($"{name}: 적 루트(Enemy Root)를 연결하세요.");
                var list = room.EffectiveEnemies(playerHealth);
                if (list.Count == 0)
                    problems.Add($"{name}에 적이 없어요: 적을 '{(room.EnemyRoot != null ? room.EnemyRoot.name : "적 루트")}' 밑에 넣으세요.");
                if (room.EndX <= room.StartX) problems.Add($"{name}: X 범위의 끝({room.EndX})이 시작({room.StartX})보다 커야 해요.");
                else if (i > 0 && encounters[i - 1] != null && room.StartX < encounters[i - 1].EndX)
                    problems.Add($"{name}: X 범위가 웨이브 {i}와 겹쳐요.");
                bool last = i == encounters.Length - 1;
                if (!last && (room.ExitGate == null || !room.ExitGate.IsConfigured))
                    problems.Add($"{name}: 다음으로 가는 출구 문(Exit Gate)을 연결하세요.");
                if (!last && (room.FollowingRest == null || !room.FollowingRest.IsConfigured))
                    problems.Add($"{name}: 뒤에 오는 휴식 구역(Following Rest)을 연결하세요.");
                if (last && room.ExitGate != null && !room.ExitGate.IsConfigured) problems.Add($"{name}: 출구 문 설정이 빠졌어요.");
                CheckEnemies(name, list, room.EnemyRoot, playerHealth, seen, problems);
            }
            return problems;
        }

        private void CheckEnemies(string name, IReadOnlyList<UnitHealth> list, GameObject root, UnitHealth playerHealth,
            HashSet<UnitHealth> seen, List<string> problems)
        {
            foreach (var enemy in list)
            {
                if (enemy == null) { problems.Add($"{name}: 적 목록에 빈 칸이 있어요."); continue; }
                if (enemy == playerHealth) { problems.Add($"{name}: 플레이어가 적 목록에 들어 있어요."); continue; }
                if (!seen.Add(enemy)) problems.Add($"{name}: '{enemy.name}'이(가) 두 번 들어 있어요.");
                if (enemy.gameObject.scene != gameObject.scene) problems.Add($"{name}: '{enemy.name}'이(가) 다른 씬에 있어요.");
                else if (root != null && !enemy.transform.IsChildOf(root.transform))
                    problems.Add($"{name}: '{enemy.name}'이(가) '{root.name}' 밖에 있어요.");
                if (!enemy.TryGetComponent<Unit>(out var unit) || unit.Definition == null || !unit.Definition.TryValidate(out _))
                    problems.Add($"{name}: '{enemy.name}'의 유닛 정의(Definition)가 없거나 잘못됐어요.");
            }
        }

        // Never create a manager here: this also runs while Play Mode is shutting down.
        private void OnDisable() => GameManager.Existing?.Unregister(this);
    }
}
