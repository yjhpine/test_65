using ActionPlatformer.Player;
using UnityEditor;

namespace ActionPlatformer.Editor
{
    // Shows what the jump targets solve to (JumpArc), read-only, under the authored fields.
    [CustomEditor(typeof(PlayerTuning))]
    public sealed class PlayerTuningEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var arc = ((PlayerTuning)target).Jump;
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                $"Jump (solved)\n" +
                $"Take-off speed {arc.TakeoffSpeed:F2} u/s · rise gravity {arc.RiseGravity:F2} (band {arc.RiseGravity * arc.ApexGravityScale:F2})\n" +
                $"Fall gravity {arc.FallGravity:F2} (band {arc.FallGravity * arc.ApexGravityScale:F2}) · release slowing {arc.ReleaseGravity:F1}\n" +
                $"Time to top {arc.TimeToApex:F3} s · air time {arc.AirTime:F3} s",
                MessageType.None);
        }
    }
}
