using System.Collections.Generic;
using UnityEngine;

namespace LastSignal.World
{
    [ExecuteAlways]
    public class StoryBarrierWall : MonoBehaviour
    {
        public List<Vector3> worldPoints = new List<Vector3>();

        [Header("Barrier Dimensions")]
        public float wallHeight = 14f;
        public float wallThickness = 0.75f;
        public float undergroundDepth = 3.5f;

        [Header("Scene View Visual Preview (Invisible in Play Mode)")]
        public bool showInSceneView = true;
        public float previewHeight = 5.5f;
        public Color previewColor = new Color(1f, 0.10f, 0.10f, 0.42f);
        public Color outlineColor = new Color(1f, 0.16f, 0.12f, 1.0f);

        private const string SegmentPrefix = "BarrierSeg_";

        public void SnapPointsToTerrainAndRebuild()
        {
            Terrain terrain = FindFirstObjectByType<Terrain>();
            if (terrain != null && terrain.terrainData != null)
            {
                for (int i = 0; i < worldPoints.Count; i++)
                {
                    Vector3 p = worldPoints[i];
                    p.y = terrain.transform.position.y + terrain.SampleHeight(p);
                    worldPoints[i] = p;
                }
            }
            RebuildColliders();
        }

        public void RebuildColliders()
        {
            // Remove existing generated segments cleanly
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name.StartsWith(SegmentPrefix))
                {
                    if (Application.isPlaying)
                        Destroy(child.gameObject);
                    else
                        DestroyImmediate(child.gameObject);
                }
            }

            if (worldPoints == null || worldPoints.Count < 2) return;

            Terrain terrain = FindFirstObjectByType<Terrain>();

            for (int i = 0; i < worldPoints.Count - 1; i++)
            {
                Vector3 a = worldPoints[i];
                Vector3 b = worldPoints[i + 1];

                Vector3 deltaXZ = new Vector3(b.x - a.x, 0f, b.z - a.z);
                float lengthXZ = deltaXZ.magnitude;
                if (lengthXZ < 0.05f) continue;

                Vector3 mid = (a + b) * 0.5f;
                float midY = terrain != null && terrain.terrainData != null
                    ? terrain.transform.position.y + terrain.SampleHeight(mid)
                    : mid.y;

                float minY = Mathf.Min(a.y, Mathf.Min(b.y, midY)) - undergroundDepth;
                float maxY = Mathf.Max(a.y, Mathf.Max(b.y, midY)) + wallHeight;
                float totalH = Mathf.Max(4f, maxY - minY);
                float centerY = (minY + maxY) * 0.5f;

                GameObject seg = new GameObject($"{SegmentPrefix}{i:00}");
                seg.transform.SetParent(transform, false);
                seg.transform.position = new Vector3(mid.x, centerY, mid.z);
                seg.transform.rotation = Quaternion.LookRotation(deltaXZ.normalized, Vector3.up);
                seg.transform.localScale = Vector3.one;

                BoxCollider bc = seg.AddComponent<BoxCollider>();
                bc.center = Vector3.zero;
                bc.size = new Vector3(wallThickness, totalH, lengthXZ + wallThickness * 0.85f);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!showInSceneView || worldPoints == null || worldPoints.Count < 2) return;
            DrawBarrierGizmo(selected: false);
        }

        private void OnDrawGizmosSelected()
        {
            if (worldPoints == null || worldPoints.Count < 2) return;
            DrawBarrierGizmo(selected: true);
        }

        private void DrawBarrierGizmo(bool selected)
        {
            float h = Mathf.Max(1.0f, previewHeight);
            Color lineCol = selected ? new Color(1f, 0.88f, 0.18f, 1f) : outlineColor;
            Color postCol = selected ? new Color(1f, 0.92f, 0.25f, 1f) : new Color(1f, 0.2f, 0.15f, 0.9f);

            for (int i = 0; i < worldPoints.Count; i++)
            {
                Vector3 p = worldPoints[i];
                Gizmos.color = postCol;
                Gizmos.DrawSphere(p + Vector3.up * 0.25f, selected ? 0.42f : 0.28f);
                Gizmos.DrawLine(p, p + Vector3.up * h);

                if (i < worldPoints.Count - 1)
                {
                    Vector3 q = worldPoints[i + 1];
                    Vector3 pTop = p + Vector3.up * h;
                    Vector3 qTop = q + Vector3.up * h;

                    Gizmos.color = lineCol;
                    Gizmos.DrawLine(p, q);
                    Gizmos.DrawLine(pTop, qTop);

                    Gizmos.color = previewColor;
                    Gizmos.DrawLine(p, qTop);
                    Gizmos.DrawLine(pTop, q);

                    var prevZTest = UnityEditor.Handles.zTest;
                    UnityEditor.Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
                    UnityEditor.Handles.DrawSolidRectangleWithOutline(
                        new[] { p, q, qTop, pTop },
                        selected ? new Color(1f, 0.48f, 0.08f, 0.46f) : previewColor,
                        lineCol
                    );
                    UnityEditor.Handles.color = lineCol;
                    UnityEditor.Handles.DrawAAPolyLine(4.5f, p + Vector3.up * 0.2f, q + Vector3.up * 0.2f);
                    UnityEditor.Handles.DrawAAPolyLine(4.5f, pTop, qTop);
                    UnityEditor.Handles.zTest = prevZTest;
                }
            }
        }
#endif
    }
}
