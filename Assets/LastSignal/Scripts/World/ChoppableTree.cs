using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.World
{
    public class ChoppableTree : MonoBehaviour
    {
        [Header("Chopping Settings")]
        public int hitsRequired = 4;
        public string chopObjectiveId = "";
        public string collectLogsObjectiveId = "collect_firewood";
        public int firewoodLogsToDrop = 4;
        public int objectiveRequiredLogs = 10;

        [Header("Visual & Physics References")]
        public Transform fallingTrunkRoot;
        public GameObject stumpObject;
        public Material logBarkMaterial;
        public Material woodChipMaterial;
        public Transform firewoodWaypointTarget;

        [Header("Tree Falling Audio (Auto-Reads From FP_Player -> FirstPersonAxeController If Empty!)")]
        public AudioClip treeFallSoundClip;
        [Range(0f, 1.5f)] public float treeFallSoundVolume = 1.0f;
        public AudioClip treeGroundImpactClip;

        public int CurrentHits => _currentHits;
        public bool IsFelled => _isFelled;

        private int _currentHits;
        private bool _isFelled;
        private bool _isFalling;
        private float _fallAngle;
        private float _fallAngularVel;
        private Vector3 _fallAxis;
        private Vector3 _fallDirXZ;
        private Quaternion _trunkBaseRot;
        private float _shakeTimer;
        private Vector3 _shakeAxis;
        private bool _logsSpawned;

        private void Awake()
        {
            if (fallingTrunkRoot == null) fallingTrunkRoot = transform;
            _trunkBaseRot = fallingTrunkRoot.localRotation;
            if (stumpObject != null) stumpObject.SetActive(false);
        }

        private void Update()
        {
            if (_shakeTimer > 0f && !_isFalling && fallingTrunkRoot != null)
            {
                _shakeTimer -= Time.deltaTime;
                float amp = Mathf.Clamp01(_shakeTimer / 0.28f) * 3.8f;
                float osc = Mathf.Sin(_shakeTimer * 48f) * amp;
                fallingTrunkRoot.localRotation = Quaternion.AngleAxis(osc, _shakeAxis) * _trunkBaseRot;

                if (_shakeTimer <= 0f)
                {
                    fallingTrunkRoot.localRotation = _trunkBaseRot;
                }
            }

            if (_isFalling && fallingTrunkRoot != null)
            {
                _fallAngularVel += (58f + _fallAngle * 1.45f) * Time.deltaTime;
                _fallAngle += _fallAngularVel * Time.deltaTime;

                if (_fallAngle >= 84f)
                {
                    _fallAngle = 84f;
                    _isFalling = false;
                    OnTreeHitGround();
                }

                fallingTrunkRoot.rotation = Quaternion.AngleAxis(_fallAngle, _fallAxis) * transform.rotation;
            }
        }

        public void OnAxeHit(Vector3 hitPoint, Vector3 hitNormal, GameObject attacker)
        {
            if (_isFelled) return;

            _currentHits++;
            SpawnWoodChipBurst(hitPoint, hitNormal);

            Vector3 away = attacker != null
                ? Vector3.ProjectOnPlane(transform.position - attacker.transform.position, Vector3.up)
                : Vector3.ProjectOnPlane(-hitNormal, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
            away.Normalize();

            _shakeAxis = Vector3.Cross(Vector3.up, away).normalized;
            _shakeTimer = 0.28f;

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(chopObjectiveId))
            {
                StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                if (cur != null && string.Equals(cur.id, chopObjectiveId, System.StringComparison.OrdinalIgnoreCase))
                {
                    cur.subtitle = $"Left Click with Fire Axe to chop tree ({_currentHits} / {hitsRequired})";
                }
            }

            if (_currentHits >= hitsRequired)
            {
                BeginTreeFall(away);
            }
        }

        private void BeginTreeFall(Vector3 fallDirXZ)
        {
            _isFelled = true;
            _isFalling = true;
            _fallAngle = 0f;
            _fallAngularVel = 16f;
            _fallDirXZ = fallDirXZ;
            _fallAxis = Vector3.Cross(Vector3.up, fallDirXZ).normalized;

            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                if (stumpObject != null && col.transform.IsChildOf(stumpObject.transform)) continue;
                col.enabled = false;
            }

            if (stumpObject != null) stumpObject.SetActive(true);

            ResolveTreeFallClips(out AudioClip fallClip, out float fallVol, out _);
            PlayTreeSoundAtPoint(fallClip, transform.position + Vector3.up * 1.5f, fallVol);
        }

        private void OnTreeHitGround()
        {
            ResolveTreeFallClips(out _, out float fallVol, out AudioClip impactClip);
            PlayTreeSoundAtPoint(impactClip, transform.position + _fallDirXZ * 2.5f, fallVol);

            if (!_logsSpawned)
            {
                _logsSpawned = true;
                SpawnFirewoodLogs();
            }

            if (fallingTrunkRoot != null && fallingTrunkRoot != transform)
            {
                fallingTrunkRoot.gameObject.SetActive(false);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(chopObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(chopObjectiveId);
            }
        }

        private void SpawnFirewoodLogs()
        {
            Terrain terrain = FindFirstObjectByType<Terrain>();
            Vector3 right = Vector3.Cross(Vector3.up, _fallDirXZ).normalized;

            Vector3 logsCenter = transform.position + _fallDirXZ * 2.2f;
            if (terrain != null && terrain.terrainData != null)
            {
                logsCenter.y = terrain.transform.position.y + terrain.SampleHeight(logsCenter) + 0.22f;
            }

            if (firewoodWaypointTarget != null)
            {
                firewoodWaypointTarget.position = logsCenter;
            }

            for (int i = 0; i < firewoodLogsToDrop; i++)
            {
                float side = ((i % 2 == 0) ? -0.58f : 0.58f) + Random.Range(-0.14f, 0.14f);
                float fwd = 1.55f + (i / 2) * 0.95f + (i % 2) * 0.25f;
                Vector3 pos = transform.position + _fallDirXZ * fwd + right * side;
                if (terrain != null && terrain.terrainData != null)
                {
                    pos.y = terrain.transform.position.y + terrain.SampleHeight(pos) + 0.16f;
                }
                else
                {
                    pos.y = transform.position.y + 0.16f;
                }

                GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                log.name = $"Firewood_Log_{i + 1}";
                log.transform.position = pos;
                log.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 180f), Random.Range(-8f, 8f));
                log.transform.localScale = new Vector3(0.26f, 0.52f, 0.26f);

                MeshRenderer mr = log.GetComponent<MeshRenderer>();
                if (mr != null && logBarkMaterial != null)
                {
                    mr.sharedMaterial = logBarkMaterial;
                }

                FirewoodPickup pickup = log.AddComponent<FirewoodPickup>();
                pickup.objectiveIdToComplete = collectLogsObjectiveId;
                pickup.totalRequiredLogs = objectiveRequiredLogs;
                pickup.promptText = "COLLECT FIREWOOD";
            }
        }

        private void SpawnWoodChipBurst(Vector3 pos, Vector3 normal)
        {
            GameObject fx = new GameObject("WoodChipBurst");
            fx.transform.position = pos;
            fx.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);

            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1.8f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.68f, 0.46f, 0.24f, 1f), new Color(0.45f, 0.28f, 0.14f, 1f));
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.12f;

            var rend = fx.GetComponent<ParticleSystemRenderer>();
            if (woodChipMaterial != null)
            {
                rend.sharedMaterial = woodChipMaterial;
            }
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;

            ps.Play();
        }

        private void ResolveTreeFallClips(out AudioClip fallClip, out float volume, out AudioClip impactClip)
        {
            fallClip = treeFallSoundClip;
            impactClip = treeGroundImpactClip;
            volume = treeFallSoundVolume;

            if (fallClip == null && TerrainTreeChopper.Instance != null && TerrainTreeChopper.Instance.treeFallSoundClip != null)
            {
                fallClip = TerrainTreeChopper.Instance.treeFallSoundClip;
                volume = TerrainTreeChopper.Instance.treeFallSoundVolume;
            }
            if (impactClip == null && TerrainTreeChopper.Instance != null && TerrainTreeChopper.Instance.treeGroundImpactClip != null)
            {
                impactClip = TerrainTreeChopper.Instance.treeGroundImpactClip;
            }

            if (fallClip == null || impactClip == null)
            {
                FirstPersonAxeController axe = FindFirstObjectByType<FirstPersonAxeController>();
                if (axe != null)
                {
                    if (fallClip == null && axe.treeFallSoundClip != null)
                    {
                        fallClip = axe.treeFallSoundClip;
                        volume = axe.treeFallSoundVolume;
                    }
                    if (impactClip == null && axe.treeGroundImpactClip != null)
                    {
                        impactClip = axe.treeGroundImpactClip;
                    }
                }
            }
        }

        private static void PlayTreeSoundAtPoint(AudioClip clip, Vector3 worldPos, float volume)
        {
            if (clip == null || volume <= 0.001f) return;

            GameObject audioGo = new GameObject("TreeFallSound_Temp");
            audioGo.transform.position = worldPos;
            AudioSource src = audioGo.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp(volume, 0f, 1.5f);
            src.spatialBlend = 0.40f;
            src.minDistance = 4f;
            src.maxDistance = 36f;
            src.playOnAwake = false;
            src.Play();
            Destroy(audioGo, clip.length + 0.2f);
        }
    }
}

