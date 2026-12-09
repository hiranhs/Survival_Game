using System.Collections.Generic;
using UnityEngine;

namespace LastSignal.World
{
    public class TerrainTreeChopper : MonoBehaviour
    {
        public static TerrainTreeChopper Instance { get; private set; }

        [Header("Terrain & Chopping Defaults")]
        public Terrain targetTerrain;
        public Material fallbackBarkMaterial;
        public Material woodChipMaterial;
        public int hitsPerTree = 4;
        public int logsPerTree = 4;
        public int objectiveRequiredLogs = 10;
        public string collectObjectiveId = "collect_firewood";

        [Header("Tree Falling Sound (Optional - Also Reads From FP_Player -> FirstPersonAxeController!)")]
        public AudioClip treeFallSoundClip;
        [Range(0f, 1.5f)] public float treeFallSoundVolume = 1.0f;
        public AudioClip treeGroundImpactClip;

        private struct CachedTree
        {
            public TreeInstance instance;
            public Vector3 worldBasePos;
            public float trunkRadius;
            public float trunkHeight;
            public bool removed;
        }

        private TreeInstance[] _originalInstances;
        private CachedTree[] _cachedTrees;
        private bool _dirtyTerrain;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (targetTerrain == null) targetTerrain = GetComponent<Terrain>() ?? FindFirstObjectByType<Terrain>();
            CacheTerrainTrees();
        }

        private void OnDestroy()
        {
            RestoreOriginalTerrainTrees();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationQuit()
        {
            RestoreOriginalTerrainTrees();
        }

        private void CacheTerrainTrees()
        {
            if (targetTerrain == null || targetTerrain.terrainData == null) return;

            TerrainData td = targetTerrain.terrainData;
            _originalInstances = td.treeInstances;
            if (_originalInstances == null || _originalInstances.Length == 0) return;

            Vector3 tPos = targetTerrain.transform.position;
            Vector3 tSize = td.size;
            _cachedTrees = new CachedTree[_originalInstances.Length];

            for (int i = 0; i < _originalInstances.Length; i++)
            {
                TreeInstance ti = _originalInstances[i];
                Vector3 wp = new Vector3(
                    tPos.x + ti.position.x * tSize.x,
                    tPos.y + ti.position.y * tSize.y,
                    tPos.z + ti.position.z * tSize.z
                );
                // Ensure exact terrain surface height at trunk base
                wp.y = tPos.y + targetTerrain.SampleHeight(wp);

                _cachedTrees[i] = new CachedTree
                {
                    instance = ti,
                    worldBasePos = wp,
                    trunkRadius = Mathf.Clamp(0.42f * ti.widthScale, 0.30f, 0.75f),
                    trunkHeight = Mathf.Clamp(6.0f * ti.heightScale, 3.5f, 12.0f),
                    removed = false
                };
            }
        }

        private void RestoreOriginalTerrainTrees()
        {
            if (!_dirtyTerrain) return;
            _dirtyTerrain = false;

            if (targetTerrain != null && targetTerrain.terrainData != null && _originalInstances != null)
            {
                targetTerrain.terrainData.SetTreeInstances(_originalInstances, snapToHeightmap: false);
            }
        }

        public bool TryFindTerrainTreeInFront(
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxRange,
            float extraRadius,
            out int treeSlot,
            out Vector3 hitPoint,
            out Vector3 hitNormal)
        {
            treeSlot = -1;
            hitPoint = Vector3.zero;
            hitNormal = -rayDir;

            if (_cachedTrees == null || _cachedTrees.Length == 0) return false;

            float bestDist = maxRange;
            float maxRangeWithSlack = maxRange + 1.2f;

            for (int i = 0; i < _cachedTrees.Length; i++)
            {
                if (_cachedTrees[i].removed) continue;

                Vector3 basePos = _cachedTrees[i].worldBasePos;

                // Quick XZ reject
                float dx = basePos.x - rayOrigin.x;
                float dz = basePos.z - rayOrigin.z;
                float xzSq = dx * dx + dz * dz;
                if (xzSq > maxRangeWithSlack * maxRangeWithSlack) continue;

                Vector2 rXZ = new Vector2(rayDir.x, rayDir.z);
                float rXZSq = rXZ.sqrMagnitude;
                float t = rXZSq > 0.0001f
                    ? Mathf.Clamp((dx * rayDir.x + dz * rayDir.z) / rXZSq, 0.1f, maxRange)
                    : 0.5f;

                Vector3 closestOnRay = rayOrigin + rayDir * t;
                if (closestOnRay.y < basePos.y - 0.6f || closestOnRay.y > basePos.y + _cachedTrees[i].trunkHeight)
                    continue;

                float hitRad = _cachedTrees[i].trunkRadius + extraRadius;
                float perpDx = closestOnRay.x - basePos.x;
                float perpDz = closestOnRay.z - basePos.z;
                float perpDist = Mathf.Sqrt(perpDx * perpDx + perpDz * perpDz);

                if (perpDist <= hitRad && t < bestDist)
                {
                    bestDist = t;
                    treeSlot = i;

                    Vector3 outward = new Vector3(rayOrigin.x - basePos.x, 0f, rayOrigin.z - basePos.z);
                    if (outward.sqrMagnitude < 0.001f) outward = -rayDir;
                    outward.Normalize();

                    hitNormal = outward;
                    float hitY = Mathf.Clamp(closestOnRay.y, basePos.y + 0.55f, basePos.y + 2.2f);
                    hitPoint = new Vector3(basePos.x, hitY, basePos.z) + outward * (_cachedTrees[i].trunkRadius * 0.7f);
                }
            }

            return treeSlot >= 0;
        }

        public ChoppableTree ConvertAndHitTerrainTree(int treeSlot, Vector3 hitPoint, Vector3 hitNormal, GameObject attacker)
        {
            if (_cachedTrees == null || treeSlot < 0 || treeSlot >= _cachedTrees.Length) return null;
            if (_cachedTrees[treeSlot].removed) return null;
            if (targetTerrain == null || targetTerrain.terrainData == null) return null;

            _cachedTrees[treeSlot].removed = true;
            TreeInstance chosen = _cachedTrees[treeSlot].instance;
            Vector3 worldPos = _cachedTrees[treeSlot].worldBasePos;

            // Rebuild live Terrain tree array without the removed trees
            TerrainData td = targetTerrain.terrainData;
            var remaining = new List<TreeInstance>(_cachedTrees.Length);
            for (int i = 0; i < _cachedTrees.Length; i++)
            {
                if (!_cachedTrees[i].removed) remaining.Add(_cachedTrees[i].instance);
            }
            td.SetTreeInstances(remaining.ToArray(), snapToHeightmap: false);
            _dirtyTerrain = true;

            TreePrototype[] protos = td.treePrototypes;
            GameObject prefab = (protos != null && chosen.prototypeIndex >= 0 && chosen.prototypeIndex < protos.Length)
                ? protos[chosen.prototypeIndex].prefab
                : null;

            GameObject treeRoot = new GameObject($"RuntimeChoppableTree_{treeSlot}");
            treeRoot.transform.position = worldPos;
            treeRoot.transform.rotation = Quaternion.Euler(0f, chosen.rotation * Mathf.Rad2Deg, 0f);

            GameObject trunkPivot = new GameObject("FallingTrunkPivot");
            trunkPivot.transform.SetParent(treeRoot.transform, false);

            Material barkMat = fallbackBarkMaterial;
            Vector3 visualScale = new Vector3(chosen.widthScale, chosen.heightScale, chosen.widthScale);

            if (prefab != null)
            {
                GameObject inst = Instantiate(prefab, trunkPivot.transform, false);
                inst.name = "TreeVisual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = visualScale;

                Material detected = FindBarkMaterial(inst);
                if (detected != null) barkMat = detected;
            }
            else
            {
                GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.transform.SetParent(trunkPivot.transform, false);
                cyl.transform.localPosition = new Vector3(0f, 3.5f, 0f);
                cyl.transform.localScale = new Vector3(0.55f, 3.5f, 0.55f);
            }

            if (trunkPivot.GetComponentInChildren<Collider>() == null)
            {
                CapsuleCollider cap = trunkPivot.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 2.5f, 0f);
                cap.radius = Mathf.Clamp(0.45f * chosen.widthScale, 0.35f, 0.70f);
                cap.height = 5.4f;
            }

            GameObject stump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stump.name = "TreeStump";
            stump.transform.SetParent(treeRoot.transform, false);
            stump.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            stump.transform.localScale = new Vector3(0.52f * chosen.widthScale, 0.36f, 0.52f * chosen.widthScale);
            if (barkMat != null) stump.GetComponent<MeshRenderer>().sharedMaterial = barkMat;
            stump.SetActive(false);

            ChoppableTree chop = treeRoot.AddComponent<ChoppableTree>();
            chop.hitsRequired = hitsPerTree;
            chop.chopObjectiveId = "";
            chop.collectLogsObjectiveId = collectObjectiveId;
            chop.firewoodLogsToDrop = logsPerTree;
            chop.objectiveRequiredLogs = objectiveRequiredLogs;
            chop.fallingTrunkRoot = trunkPivot.transform;
            chop.stumpObject = stump;
            chop.logBarkMaterial = barkMat;
            chop.woodChipMaterial = woodChipMaterial;
            if (treeFallSoundClip != null)
            {
                chop.treeFallSoundClip = treeFallSoundClip;
                chop.treeFallSoundVolume = treeFallSoundVolume;
            }
            if (treeGroundImpactClip != null)
            {
                chop.treeGroundImpactClip = treeGroundImpactClip;
            }

            chop.OnAxeHit(hitPoint, hitNormal, attacker);
            return chop;
        }

        private static Material FindBarkMaterial(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterials == null) continue;
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    Material m = r.sharedMaterials[i];
                    if (m != null && m.name.ToLowerInvariant().Contains("bark")) return m;
                }
            }
            return null;
        }
    }
}

