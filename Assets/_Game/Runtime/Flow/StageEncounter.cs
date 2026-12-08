using System;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Flow
{
    [Serializable]
    public sealed class StageEncounter
    {
        [SerializeField] private GameObject enemyRoot;
        [SerializeField] private UnitHealth[] enemies;
        [SerializeField] private float startX, endX;
        [SerializeField] private StageGate exitGate;
        [SerializeField] private StageRestArea followingRest;
        public GameObject EnemyRoot => enemyRoot;
        public UnitHealth[] Enemies => enemies;
        public float StartX => startX;
        public float EndX => endX;
        public StageGate ExitGate => exitGate;
        public StageRestArea FollowingRest => followingRest;

        // An empty list means every unit under the root, so a wave is set up by putting enemies under it.
        public System.Collections.Generic.IReadOnlyList<UnitHealth> EffectiveEnemies(UnitHealth exclude)
        {
            if (enemies != null && enemies.Length > 0) return enemies;
            if (enemyRoot == null) return Array.Empty<UnitHealth>();
            var found = new System.Collections.Generic.List<UnitHealth>(enemyRoot.GetComponentsInChildren<UnitHealth>(true));
            found.Remove(exclude);
            return found;
        }

        internal void TakeEnemiesFromRoot(UnitHealth exclude)
        {
            if (enemies != null && enemies.Length > 0) return;
            enemies = new System.Collections.Generic.List<UnitHealth>(EffectiveEnemies(exclude)).ToArray();
        }
    }
}
