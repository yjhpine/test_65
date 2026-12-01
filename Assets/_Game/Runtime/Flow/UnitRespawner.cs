using ActionPlatformer.Units;
using UnityEngine;

namespace ActionPlatformer.Flow
{
    // Test-room helper: keeps one unit alive at this spot.
    public sealed class UnitRespawner : MonoBehaviour
    {
        [SerializeField] private Unit prefab;
        [SerializeField, Min(0f)] private float respawnDelay = 1f;
        private Unit current;
        private float waited;

        public Unit Current => current;

        private void Start() => Spawn();

        // A dead unit stays up for its death animation, then switches itself off; the wait starts there.
        private void Update()
        {
            if (current != null && current.gameObject.activeInHierarchy) return;
            waited += Time.deltaTime;
            if (waited < respawnDelay) return;
            if (current != null) Destroy(current.gameObject);
            Spawn();
        }

        private void Spawn()
        {
            waited = 0f;
            if (prefab == null)
            {
                Debug.LogError("Unit respawner needs a unit prefab.", this);
                enabled = false;
                return;
            }
            current = Instantiate(prefab, transform.position, Quaternion.identity, transform);
        }
    }
}
