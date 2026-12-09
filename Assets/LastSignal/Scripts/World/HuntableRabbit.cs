using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.World
{
    public class HuntableRabbit : MonoBehaviour, IInteractable
    {
        [Header("Hopping & Roam AI")]
        public float roamRadius = 11.5f;
        public float wanderSpeed = 2.2f;
        public float fleeSpeed = 3.85f;
        public float fleeDetectRange = 5.5f;
        public float hopDuration = 0.42f;
        public float hopHeight = 0.42f;
        public float minPauseSeconds = 0.9f;
        public float maxPauseSeconds = 2.4f;
        public float minSafeTerrainHeight = 9.15f;

        [Header("Visual & Hunting")]
        public Transform visualRoot;
        public int hitsToKill = 1;
        public Material impactParticleMaterial;
        public string collectPromptText = "COLLECT RABBIT MEAT";
        public float collectInteractionRange = 3.0f;
        public string huntObjectiveId = "hunt_rabbits_food";
        public int objectiveRequiredMeat = 3;

        public bool IsDead => _isDead;
        public bool IsCollected => _meatCollected;
        public float InteractionRange => collectInteractionRange;

        private Vector3 _homeAnchor;
        private Transform _playerTransform;
        private Terrain _terrain;
        private Collider _col;
        private Vector3 _baseVisualScale = Vector3.one;
        private Quaternion _baseVisualRot = Quaternion.identity;

        private int _hitsTaken;
        private bool _isDead;
        private bool _meatCollected;
        private float _deathTipBlend;

        // Hopping state
        private bool _isHopping;
        private float _hopTimer;
        private float _pauseTimer;
        private Vector3 _hopStartPos;
        private Vector3 _hopEndPos;
        private Vector3 _moveDir = Vector3.forward;

        private void Awake()
        {
            _homeAnchor = transform.position;
            _terrain = FindFirstObjectByType<Terrain>();
            _col = GetComponentInChildren<Collider>();

            if (visualRoot == null)
            {
                visualRoot = transform.childCount > 0 ? transform.GetChild(0) : transform;
            }
            _baseVisualScale = visualRoot.localScale;
            _baseVisualRot = visualRoot.localRotation;

            _pauseTimer = Random.Range(0.2f, 1.8f);
            float yaw = Random.Range(0f, 360f);
            _moveDir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            transform.rotation = Quaternion.LookRotation(_moveDir, Vector3.up);
        }

        private void Start()
        {
            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            if (fp != null) _playerTransform = fp.transform;
            SnapToGround();
        }

        private void Update()
        {
            if (_meatCollected) return;

            if (_isDead)
            {
                if (_deathTipBlend < 1f && visualRoot != null)
                {
                    _deathTipBlend = Mathf.MoveTowards(_deathTipBlend, 1f, Time.deltaTime * 4.5f);
                    float eased = 1f - (1f - _deathTipBlend) * (1f - _deathTipBlend);
                    visualRoot.localRotation = Quaternion.Euler(0f, 0f, 86f * eased) * _baseVisualRot;
                    visualRoot.localPosition = new Vector3(0f, Mathf.Lerp(visualRoot.localPosition.y, 0.08f, eased), 0f);
                    visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, _baseVisualScale, Time.deltaTime * 10f);
                }
                return;
            }

            if (_playerTransform == null)
            {
                FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
                if (fp != null) _playerTransform = fp.transform;
            }

            bool fleeing = IsPlayerThreatening(out Vector3 awayFromPlayer);

            if (_isHopping)
            {
                UpdateHopArc(fleeing);
            }
            else
            {
                _pauseTimer -= Time.deltaTime * (fleeing ? 4.5f : 1f);
                if (visualRoot != null)
                {
                    float sniff = Mathf.Sin(Time.time * 7.5f) * 0.025f;
                    visualRoot.localScale = new Vector3(
                        _baseVisualScale.x * (1f + sniff),
                        _baseVisualScale.y * (1f - sniff),
                        _baseVisualScale.z * (1f + sniff)
                    );
                    visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, Vector3.zero, Time.deltaTime * 12f);
                    visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, _baseVisualRot, Time.deltaTime * 10f);
                }

                if (_pauseTimer <= 0f || fleeing)
                {
                    StartNextHop(fleeing, awayFromPlayer);
                }
            }
        }

        private bool IsPlayerThreatening(out Vector3 awayXZ)
        {
            awayXZ = Vector3.forward;
            if (_playerTransform == null) return false;
            Vector3 diff = Vector3.ProjectOnPlane(transform.position - _playerTransform.position, Vector3.up);
            float dist = diff.magnitude;
            if (dist < fleeDetectRange && dist > 0.01f)
            {
                awayXZ = diff / dist;
                return true;
            }
            return false;
        }

        private void StartNextHop(bool fleeing, Vector3 awayFromPlayer)
        {
            Vector3 desiredDir;
            Vector3 toHome = Vector3.ProjectOnPlane(_homeAnchor - transform.position, Vector3.up);
            float distFromHome = toHome.magnitude;

            if (distFromHome > roamRadius)
            {
                desiredDir = (toHome.normalized + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f))).normalized;
            }
            else if (fleeing)
            {
                Vector3 curveHome = distFromHome > roamRadius * 0.65f ? toHome.normalized * 0.75f : Vector3.zero;
                Vector3 jitter = new Vector3(Random.Range(-0.35f, 0.35f), 0f, Random.Range(-0.35f, 0.35f));
                desiredDir = (awayFromPlayer + curveHome + jitter).normalized;
            }
            else
            {
                float turn = Random.Range(-75f, 75f);
                desiredDir = (Quaternion.Euler(0f, turn, 0f) * _moveDir).normalized;
            }

            if (desiredDir.sqrMagnitude < 0.01f) desiredDir = Vector3.forward;

            float speed = fleeing ? fleeSpeed : wanderSpeed;
            float dur = fleeing ? (hopDuration * 0.84f) : hopDuration;
            float hopDist = speed * dur;

            Vector3 candidateEnd = transform.position + desiredDir * hopDist;
            candidateEnd.y = SampleGroundY(candidateEnd);

            if (candidateEnd.y < minSafeTerrainHeight || Mathf.Abs(candidateEnd.y - transform.position.y) > 1.35f)
            {
                desiredDir = toHome.sqrMagnitude > 0.25f ? toHome.normalized : -desiredDir;
                candidateEnd = transform.position + desiredDir * (hopDist * 0.75f);
                candidateEnd.y = SampleGroundY(candidateEnd);
            }

            _moveDir = desiredDir;
            _hopStartPos = transform.position;
            _hopEndPos = candidateEnd;
            _hopTimer = 0f;
            _isHopping = true;
        }

        private void UpdateHopArc(bool fleeing)
        {
            float dur = fleeing ? (hopDuration * 0.84f) : hopDuration;
            _hopTimer += Time.deltaTime;
            float u = Mathf.Clamp01(_hopTimer / Mathf.Max(0.18f, dur));

            Vector3 pos = Vector3.Lerp(_hopStartPos, _hopEndPos, u);
            float groundY = SampleGroundY(pos);
            float arcH = Mathf.Sin(u * Mathf.PI) * (fleeing ? hopHeight * 1.25f : hopHeight);
            pos.y = groundY + arcH;
            transform.position = pos;

            // Face hop direction cleanly
            if (_moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetYaw = Quaternion.LookRotation(_moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetYaw, Time.deltaTime * 14f);
            }

            if (visualRoot != null)
            {
                float pitch = Mathf.Cos(u * Mathf.PI) * -22f;
                float stretch = Mathf.Sin(u * Mathf.PI) * 0.14f;
                visualRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f) * _baseVisualRot;
                visualRoot.localScale = new Vector3(
                    _baseVisualScale.x * (1f - stretch * 0.4f),
                    _baseVisualScale.y * (1f + stretch * 0.7f),
                    _baseVisualScale.z * (1f + stretch * 0.5f)
                );
            }

            if (u >= 1f)
            {
                _isHopping = false;
                transform.position = new Vector3(_hopEndPos.x, SampleGroundY(_hopEndPos), _hopEndPos.z);
                _pauseTimer = fleeing ? Random.Range(0.06f, 0.16f) : Random.Range(minPauseSeconds, maxPauseSeconds);
            }
        }

        private float SampleGroundY(Vector3 worldPos)
        {
            if (_terrain != null && _terrain.terrainData != null)
            {
                return _terrain.transform.position.y + _terrain.SampleHeight(worldPos);
            }
            return _homeAnchor.y;
        }

        private void SnapToGround()
        {
            Vector3 p = transform.position;
            p.y = SampleGroundY(p);
            transform.position = p;
        }

        public void OnAxeHit(Vector3 hitPoint, Vector3 hitNormal, GameObject attacker)
        {
            if (_isDead) return;

            _hitsTaken++;
            SpawnHitBurst(hitPoint, hitNormal);

            if (_hitsTaken >= hitsToKill)
            {
                _isDead = true;
                _isHopping = false;
                _deathTipBlend = 0f;
                SnapToGround();
            }
        }

        private void SpawnHitBurst(Vector3 pos, Vector3 normal)
        {
            GameObject fx = new GameObject("RabbitHitBurst");
            fx.transform.position = pos;
            fx.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);

            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.45f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.gravityModifier = 1.6f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.12f, 0.10f, 1f), new Color(0.38f, 0.07f, 0.06f, 1f));
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            var rend = fx.GetComponent<ParticleSystemRenderer>();
            if (impactParticleMaterial != null) rend.sharedMaterial = impactParticleMaterial;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;

            ps.Play();
        }

        public string GetPromptText()
        {
            return collectPromptText;
        }

        public bool CanInteract()
        {
            return _isDead && !_meatCollected && enabled && gameObject.activeInHierarchy;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : (transform.position + Vector3.up * 0.2f);
        }

        public void Interact(GameObject interactor)
        {
            if (!_isDead || _meatCollected) return;

            int newMeat = 1;
            if (interactor != null)
            {
                FirstPersonAxeController axeCtrl = interactor.GetComponent<FirstPersonAxeController>();
                if (axeCtrl != null)
                {
                    if (!axeCtrl.TryAddRabbitMeat(1)) return;
                    newMeat = axeCtrl.rabbitMeatCount;
                }
            }

            _meatCollected = true;

            if (ObjectiveManager.Instance != null)
            {
                StoryObjective targetObj = ObjectiveManager.Instance.GetObjectiveById(huntObjectiveId);
                if (targetObj != null)
                {
                    int clamped = Mathf.Min(newMeat, objectiveRequiredMeat);
                    targetObj.subtitle = $"Hunt rabbits near the plane with Fire Axe [Left Click] & collect meat [E]  ({clamped} / {objectiveRequiredMeat})";
                }

                if (newMeat >= objectiveRequiredMeat && !string.IsNullOrEmpty(huntObjectiveId))
                {
                    ObjectiveManager.Instance.CompleteObjectiveById(huntObjectiveId);
                }
            }

            gameObject.SetActive(false);
        }
    }
}

