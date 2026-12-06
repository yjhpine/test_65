using ActionPlatformer.Player;
using UnityEngine;

namespace ActionPlatformer.Flow
{
    // Follows the player everywhere: sideways exactly, up and down from the start framing with a little smoothing.
    // 2026-12-03 (user: 카메라 이동 제한 구역 기능 그냥 없애): the dead zones, the rise and drop limits and the level's
    // left and right boundaries are gone.
    [DisallowMultipleComponent]
    public sealed class StageCameraFollow : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Camera viewCamera;
        [Header("Vertical follow")]
        [SerializeField, Min(0f)] private float verticalSmoothTime = 0.2f;
        [Tooltip("Falls are fast, so the camera follows them with a shorter smoothing time than climbs.")]
        [SerializeField, Min(0f)] private float descentSmoothTime = 0.08f;
        private IPlayerActionState targetActions;
        private float baseRigY;
        private float referenceTargetY;
        private float velocityY;
        private bool started;

        private void Start()
        {
            if (target == null || viewCamera == null || !viewCamera.orthographic || viewCamera.transform.parent != transform)
            {
                Debug.LogError("Stage camera needs a target and a direct child orthographic camera.", this);
                enabled = false;
                return;
            }
            targetActions = target.GetComponent<IPlayerActionState>();
            baseRigY = transform.position.y;
            referenceTargetY = target.position.y;
            started = true;
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0f) return;
            Follow();
        }

        private void Follow()
        {
            if (target == null) return;
            Vector3 position = CalculateRigPosition();
            float smooth = position.y < transform.position.y ? descentSmoothTime : verticalSmoothTime;
            position.y = Mathf.SmoothDamp(transform.position.y, position.y, ref velocityY, smooth);
            transform.position = position;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            velocityY = 0f;
            transform.position = CalculateRigPosition();
        }

        // Where the rig goes for the target: its x, and its height above the start added to the authored rig height.
        public Vector3 CalculateRigPosition()
        {
            if (target == null || viewCamera == null || !started) return transform.position;
            // Burrow parks the physics root; follow the visible logical position until it ends.
            bool underground = targetActions != null && targetActions.IsUnderground;
            Vector2 at = underground ? targetActions.GroundMarkerPosition : (Vector2)target.position;
            Vector3 position = transform.position;
            position.x = at.x;
            position.y = baseRigY + (at.y - referenceTargetY);
            return position;
        }
    }
}
