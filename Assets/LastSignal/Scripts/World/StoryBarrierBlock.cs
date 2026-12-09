using UnityEngine;

namespace LastSignal.World
{
    [RequireComponent(typeof(BoxCollider))]
    public class StoryBarrierBlock : MonoBehaviour
    {
        [Header("Scene View Preview (100% Invisible in Play Mode)")]
        public bool showInSceneView = true;
        public Color fillColor = new Color(1f, 0.12f, 0.12f, 0.34f);
        public Color wireColor = new Color(1f, 0.20f, 0.15f, 0.95f);

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!showInSceneView) return;
            DrawBox(selected: false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawBox(selected: true);
        }

        private void DrawBox(bool selected)
        {
            BoxCollider bc = GetComponent<BoxCollider>();
            Vector3 center = bc != null ? bc.center : Vector3.zero;
            Vector3 size = bc != null ? bc.size : Vector3.one;

            Matrix4x4 prev = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;

            Gizmos.color = selected ? new Color(1f, 0.55f, 0.08f, 0.48f) : fillColor;
            Gizmos.DrawCube(center, size);

            Gizmos.color = selected ? new Color(1f, 0.92f, 0.20f, 1f) : wireColor;
            Gizmos.DrawWireCube(center, size);

            Gizmos.matrix = prev;
        }
#endif
    }
}

