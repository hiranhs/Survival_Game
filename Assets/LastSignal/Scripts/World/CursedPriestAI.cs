using System.Collections;
using System.Collections.Generic;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastSignal.World
{
    [RequireComponent(typeof(CharacterController))]
    public class CursedPriestAI : MonoBehaviour
    {
        public enum PriestState
        {
            Patrol,
            SearchLastKnown,
            Chase,
            CaughtPlayer
        }

        [Header("Animator & Future Custom Catch Animation")]
        public Animator animator;
        public AnimationClip customCatchClip;
        public string catchPlaceholderClipName = "Priest_Catch_Placeholder";

        [Header("Scale & Face Visibility Light (HDRP)")]
        public float eyeHeight = 2.18f;
        public Light faceLight;
        public float faceLightCandela = 520f;
        public float faceLightRange = 2.6f;
        public Color faceLightColor = new Color(1.0f, 0.92f, 0.80f);
        public Vector3 faceLightOffset = new Vector3(0f, -0.04f, 0.40f);

        [Header("Prison Cell Safe Zone")]
        public bool safeInsidePrisonCell = true;
        public bool chaseImmediatelyWhenOutOfCell = false;
        public Transform prisonCellRoot;
        public float cellBoundsPadding = 0.05f;

        [Header("Patrol Waypoints")]
        public List<Transform> patrolPoints = new List<Transform>();
        public float waypointReachDistance = 1.15f;
        public float patrolPauseMin = 1.4f;
        public float patrolPauseMax = 2.6f;

        [Header("Movement Speeds (m/s)")]
        public float walkSpeed = 1.95f;
        public float runSpeed = 4.65f;
        public float turnSpeedDeg = 320f;
        public float gravity = -22f;

        [Header("Detection Range & Stealth")]
        public float detectionRange = 16.0f;
        public float crouchDetectionRange = 9.5f;
        public float torchDetectionBonus = 3.5f;
        [Range(40f, 360f)] public float fieldOfViewDeg = 135f;
        public float closeSenseRange = 3.6f;
        public float loseSightMemorySeconds = 5.5f;
        public LayerMask obstacleMask = ~0;

        [Header("Catch Settings")]
        public float catchDistance = 1.65f;
        public float catchHoldSeconds = 2.8f;
        public bool autoRetryAfterCatch = false;
        public Transform retryRespawnPoint;

        [Header("Caught Menu (Last Checkpoint / Main Menu / Exit Game)")]
        public bool showCaughtMenu = true;
        public string caughtTitleText = "CAUGHT BY THE CURSED PRIEST";
        public string caughtSubtitleText = "The cursed temple claimed you.";
        public string mainMenuSceneName = "MainMenu";
        public float menuButtonsRevealDelay = 0.60f;

        [Header("Detection Scary Sound & Player Heartbeat (Drag Your Audio Clips Here!)")]
        public AudioClip detectScarySoundClip;
        [Range(0f, 1.5f)] public float detectScarySoundVolume = 1.0f;
        public bool autoSkipDetectLeadingSilence = true;
        public float detectSoundStartOffsetSeconds = -1f;
        [Range(0.02f, 0.45f)] public float detectSilenceSkipThreshold = 0.12f;
        public float detectScaryCooldown = 4.0f;
        public AudioClip playerHeartbeatClip;
        [Range(0f, 1.5f)] public float heartbeatMaxVolume = 0.95f;
        public float heartbeatClosePitch = 1.26f;

        [Header("Story Events (Optional Cutscene Hook)")]
        public UnityEvent onPlayerSpotted;
        public UnityEvent onPlayerCaught;

        public static bool IsCaughtMenuActive { get; private set; }

        public PriestState CurrentState => _state;
        public bool IsChasing => _state == PriestState.Chase;
        public bool HasCaughtPlayer => _state == PriestState.CaughtPlayer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCaughtState()
        {
            IsCaughtMenuActive = false;
        }

        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashIsChasing = Animator.StringToHash("IsChasing");
        private static readonly int HashCatch = Animator.StringToHash("Catch");
        private static readonly int HashReset = Animator.StringToHash("ResetToPatrol");

        private CharacterController _cc;
        private Transform _headBone;
        private Bounds _prisonLocalBounds;
        private bool _hasPrisonBounds;
        private FirstPersonController _playerCtrl;
        private FirstPersonAxeController _playerAxe;
        private FirstPersonTorchController _playerTorch;
        private PlayerInteractor _playerInteractor;
        private FirstPersonLedgeClimb _playerLedge;
        private Camera _playerCam;
        private AudioSource _audio;
        private AudioSource _uiSfxAudio;
        private AudioSource _horror2DAudio;
        private AudioSource _heartbeatAudio;
        private float _lastDetectScaryTime = -999f;
        private AudioClip _analyzedDetectClip;
        private float _resolvedDetectStartSec;
        private AudioClip _alertClip;
        private AudioClip _catchClip;
        private AudioClip _footstepClip;
        private AudioClip _menuHoverClip;
        private AudioClip _menuClickClip;

        private PriestState _state = PriestState.Patrol;
        private int _patrolIndex;
        private float _patrolPauseTimer;
        private float _searchTimer;
        private float _loseSightTimer;
        private Vector3 _lastKnownPlayerPos;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private float _verticalVel;
        private float _animSpeedBlend;
        private float _footstepTimer;
        private float _avoidTurnBias;
        private Vector3 _smoothedMoveDir;

        // Catch overlay & interactive Caught Menu state
        private bool _showCaughtOverlay;
        private float _caughtOverlayAlpha;
        private float _caughtTimer;
        private bool _isMenuTransitioning;
        private bool _menuCursorUnlocked;
        private bool _usingKeyboardMenuNav;
        private int _hoveredMenuIndex = -1;
        private int _selectedMenuIndex = 0;
        private Quaternion _savedCamLocalRot = Quaternion.identity;
        private Texture2D _pixelTex;
        private GUIStyle _caughtTitleStyle;
        private GUIStyle _caughtSubStyle;

        private sealed class CaughtMenuButtonEntry
        {
            public RectTransform HitRect;
            public RectTransform VisualRect;
            public Text Label;
            public Image AccentBar;
            public float HoverBlend;
        }

        private GameObject _caughtCanvasRoot;
        private CanvasGroup _caughtBackdropGroup;
        private CanvasGroup _caughtButtonsGroup;
        private CanvasGroup _caughtBlackFadeGroup;
        private readonly List<CaughtMenuButtonEntry> _caughtMenuButtons = new List<CaughtMenuButtonEntry>();

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                if (animator.isHuman)
                {
                    _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                }
            }

            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            _smoothedMoveDir = transform.forward;

            ApplyCustomCatchClipOverride();
            EnsureFaceLight();

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.75f;
                _audio.minDistance = 2.5f;
                _audio.maxDistance = 32f;
                _audio.playOnAwake = false;
            }

            _uiSfxAudio = gameObject.AddComponent<AudioSource>();
            _uiSfxAudio.spatialBlend = 0f;
            _uiSfxAudio.playOnAwake = false;
            _uiSfxAudio.loop = false;

            _horror2DAudio = gameObject.AddComponent<AudioSource>();
            _horror2DAudio.spatialBlend = 0f;
            _horror2DAudio.playOnAwake = false;
            _horror2DAudio.loop = false;

            _heartbeatAudio = gameObject.AddComponent<AudioSource>();
            _heartbeatAudio.spatialBlend = 0f;
            _heartbeatAudio.playOnAwake = false;
            _heartbeatAudio.loop = true;
            _heartbeatAudio.volume = 0f;

            PrepareDetectSoundClip();

            _alertClip = BuildHorrorAlertClip();
            _catchClip = BuildHorrorCatchClip();
            _footstepClip = BuildHeavyFootstepClip();
            _menuHoverClip = BuildMenuHoverClip();
            _menuClickClip = BuildMenuClickClip();

            _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();
        }

        private void Start()
        {
            ResolvePlayerReferences();
            ResolvePrisonCellBounds();
            if (retryRespawnPoint == null)
            {
                GameObject spawnGo = GameObject.Find("Prison_WakeSpawnPoint");
                if (spawnGo != null) retryRespawnPoint = spawnGo.transform;
            }
        }

        private void LateUpdate()
        {
            UpdateFaceLightPosition();
        }

        private void OnValidate()
        {
            if (faceLight != null)
            {
                faceLight.color = faceLightColor;
                faceLight.range = faceLightRange;
                faceLight.lightUnit = LightUnit.Candela;
                faceLight.intensity = faceLightCandela;
            }
        }

        private void OnDestroy()
        {
            if (_showCaughtOverlay)
            {
                IsCaughtMenuActive = false;
            }
            CleanupCaughtMenuUI();
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_alertClip != null) Destroy(_alertClip);
            if (_catchClip != null) Destroy(_catchClip);
            if (_footstepClip != null) Destroy(_footstepClip);
            if (_menuHoverClip != null) Destroy(_menuHoverClip);
            if (_menuClickClip != null) Destroy(_menuClickClip);
        }

        private void Update()
        {
            if (_playerCtrl == null) ResolvePlayerReferences();

            if (_state == PriestState.CaughtPlayer)
            {
                UpdateHeartbeatAudio(isAlerted: false, distToPlayer: float.MaxValue);
                UpdateCaughtState();
                return;
            }

            bool playerInCell = IsPlayerInsidePrisonCell();
            bool canSeePlayer = false;
            float distToPlayer = float.MaxValue;
            bool clearSight = false;

            if (playerInCell)
            {
                if (_state == PriestState.Chase || _state == PriestState.SearchLastKnown)
                {
                    _state = PriestState.Patrol;
                    _loseSightTimer = 0f;
                    _searchTimer = 0f;
                }
            }
            else
            {
                canSeePlayer = CanDetectPlayer(out distToPlayer, out clearSight);
            }

            switch (_state)
            {
                case PriestState.Patrol:
                    if (canSeePlayer)
                    {
                        EnterChaseState();
                    }
                    else
                    {
                        UpdatePatrol();
                    }
                    break;

                case PriestState.Chase:
                    if (canSeePlayer)
                    {
                        _lastKnownPlayerPos = _playerCtrl.transform.position;
                        _loseSightTimer = loseSightMemorySeconds;
                    }
                    else
                    {
                        _loseSightTimer -= Time.deltaTime;
                    }

                    if (clearSight && distToPlayer <= catchDistance && _playerCtrl.enabled && CanPhysicallyReachPlayer())
                    {
                        TriggerCatchPlayer();
                        return;
                    }

                    if (_loseSightTimer <= 0f)
                    {
                        _state = PriestState.SearchLastKnown;
                        _searchTimer = 3.2f;
                    }
                    else
                    {
                        MoveToward(_lastKnownPlayerPos, runSpeed, isRunning: true);
                    }
                    break;

                case PriestState.SearchLastKnown:
                    if (canSeePlayer)
                    {
                        EnterChaseState();
                    }
                    else
                    {
                        float distLast = Vector3.Distance(
                            new Vector3(transform.position.x, 0f, transform.position.z),
                            new Vector3(_lastKnownPlayerPos.x, 0f, _lastKnownPlayerPos.z)
                        );
                        if (distLast > 1.35f)
                        {
                            MoveToward(_lastKnownPlayerPos, walkSpeed * 1.1f, isRunning: false);
                        }
                        else
                        {
                            StopAndIdle();
                            // Slowly scan left/right while searching
                            float scanYaw = Mathf.Sin(Time.time * 1.8f) * 48f * Time.deltaTime;
                            transform.Rotate(0f, scanYaw, 0f);
                            _searchTimer -= Time.deltaTime;
                            if (_searchTimer <= 0f)
                            {
                                _state = PriestState.Patrol;
                            }
                        }
                    }
                    break;
            }

            UpdateHeartbeatAudio(
                isAlerted: (_state == PriestState.Chase || _state == PriestState.SearchLastKnown) && !playerInCell,
                distToPlayer: distToPlayer
            );
            UpdateAnimator();
        }

        private void UpdatePatrol()
        {
            if (patrolPoints == null || patrolPoints.Count == 0)
            {
                StopAndIdle();
                return;
            }

            Transform target = null;
            for (int tries = 0; tries < patrolPoints.Count; tries++)
            {
                _patrolIndex = (_patrolIndex % patrolPoints.Count + patrolPoints.Count) % patrolPoints.Count;
                if (patrolPoints[_patrolIndex] != null)
                {
                    target = patrolPoints[_patrolIndex];
                    break;
                }
                _patrolIndex++;
            }

            if (target == null)
            {
                StopAndIdle();
                return;
            }

            if (_patrolPauseTimer > 0f)
            {
                _patrolPauseTimer -= Time.deltaTime;
                StopAndIdle();
                return;
            }

            float flatDist = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(target.position.x, target.position.z)
            );

            if (flatDist <= waypointReachDistance)
            {
                _patrolIndex = (_patrolIndex + 1) % patrolPoints.Count;
                _patrolPauseTimer = Random.Range(patrolPauseMin, patrolPauseMax);
                StopAndIdle();
                return;
            }

            MoveToward(target.position, walkSpeed, isRunning: false);
        }

        private void EnterChaseState()
        {
            if (_state != PriestState.Chase)
            {
                _state = PriestState.Chase;
                _loseSightTimer = loseSightMemorySeconds;
                if (_playerCtrl != null) _lastKnownPlayerPos = _playerCtrl.transform.position;

                if (Time.time - _lastDetectScaryTime >= Mathf.Max(0.5f, detectScaryCooldown))
                {
                    _lastDetectScaryTime = Time.time;
                    if (detectScarySoundClip != null && _horror2DAudio != null)
                    {
                        if (_analyzedDetectClip != detectScarySoundClip)
                        {
                            PrepareDetectSoundClip();
                        }

                        float startSec = detectSoundStartOffsetSeconds >= 0f
                            ? detectSoundStartOffsetSeconds
                            : _resolvedDetectStartSec;
                        startSec = Mathf.Clamp(startSec, 0f, Mathf.Max(0f, detectScarySoundClip.length - 0.05f));

                        _horror2DAudio.Stop();
                        _horror2DAudio.clip = detectScarySoundClip;
                        _horror2DAudio.volume = Mathf.Clamp(detectScarySoundVolume, 0f, 1.5f);
                        _horror2DAudio.pitch = 1f;
                        _horror2DAudio.time = startSec;
                        _horror2DAudio.Play();
                    }
                    else if (_audio != null && _alertClip != null)
                    {
                        _audio.pitch = Random.Range(0.95f, 1.05f);
                        _audio.PlayOneShot(_alertClip, 0.90f);
                    }
                }

                onPlayerSpotted?.Invoke();
            }
        }

        private void PrepareDetectSoundClip()
        {
            _analyzedDetectClip = detectScarySoundClip;
            _resolvedDetectStartSec = 0f;
            if (detectScarySoundClip == null) return;

            if (detectScarySoundClip.loadState != AudioDataLoadState.Loaded)
            {
                detectScarySoundClip.LoadAudioData();
            }

            if (detectSoundStartOffsetSeconds >= 0f)
            {
                _resolvedDetectStartSec = Mathf.Clamp(detectSoundStartOffsetSeconds, 0f, Mathf.Max(0f, detectScarySoundClip.length - 0.05f));
                return;
            }

            if (!autoSkipDetectLeadingSilence) return;

            int totalFrames = detectScarySoundClip.samples;
            int channels = Mathf.Max(1, detectScarySoundClip.channels);
            int freq = Mathf.Max(8000, detectScarySoundClip.frequency);
            if (totalFrames <= 0 || detectScarySoundClip.loadState != AudioDataLoadState.Loaded) return;

            try
            {
                float[] data = new float[totalFrames * channels];
                if (!detectScarySoundClip.GetData(data, 0)) return;

                float maxPeak = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float a = Mathf.Abs(data[i]);
                    if (a > maxPeak) maxPeak = a;
                }
                if (maxPeak < 0.005f) return;

                float trigger = Mathf.Max(0.015f, maxPeak * Mathf.Clamp(detectSilenceSkipThreshold, 0.02f, 0.45f));

                int windowFrames = Mathf.Max(1, freq / 200);
                int firstLoudFrame = 0;
                bool found = false;

                for (int f = 0; f < totalFrames; f += windowFrames)
                {
                    int endFrame = Mathf.Min(totalFrames, f + windowFrames);
                    float winPeak = 0f;
                    for (int s = f * channels; s < endFrame * channels; s++)
                    {
                        float a = Mathf.Abs(data[s]);
                        if (a > winPeak) winPeak = a;
                    }
                    if (winPeak >= trigger)
                    {
                        firstLoudFrame = f;
                        found = true;
                        break;
                    }
                }

                if (found && firstLoudFrame > 0)
                {
                    float detectedSec = Mathf.Max(0f, (firstLoudFrame / (float)freq) - 0.025f);
                    _resolvedDetectStartSec = Mathf.Clamp(detectedSec, 0f, Mathf.Max(0f, detectScarySoundClip.length - 0.10f));
                    if (_resolvedDetectStartSec > 0.03f)
                    {
                    }
                }
            }
            catch
            {
                _resolvedDetectStartSec = 0f;
            }
        }

        private void UpdateHeartbeatAudio(bool isAlerted, float distToPlayer)
        {
            if (_heartbeatAudio == null || playerHeartbeatClip == null) return;

            if (_heartbeatAudio.clip != playerHeartbeatClip)
            {
                _heartbeatAudio.clip = playerHeartbeatClip;
            }

            if (isAlerted)
            {
                float closeness = 1f - Mathf.Clamp01((distToPlayer - 2.4f) / 16.0f);
                float targetVol = Mathf.Lerp(heartbeatMaxVolume * 0.52f, heartbeatMaxVolume, closeness);
                float targetPitch = Mathf.Lerp(1.0f, Mathf.Max(1.0f, heartbeatClosePitch), closeness);

                if (!_heartbeatAudio.isPlaying)
                {
                    _heartbeatAudio.volume = Mathf.Min(targetVol, 0.25f);
                    _heartbeatAudio.pitch = targetPitch;
                    _heartbeatAudio.Play();
                }

                _heartbeatAudio.volume = Mathf.MoveTowards(_heartbeatAudio.volume, targetVol, Time.deltaTime * 2.2f);
                _heartbeatAudio.pitch = Mathf.Lerp(_heartbeatAudio.pitch, targetPitch, Time.deltaTime * 3.5f);
            }
            else if (_heartbeatAudio.isPlaying)
            {
                _heartbeatAudio.volume = Mathf.MoveTowards(_heartbeatAudio.volume, 0f, Time.deltaTime * 0.85f);
                _heartbeatAudio.pitch = Mathf.Lerp(_heartbeatAudio.pitch, 1.0f, Time.deltaTime * 2.5f);
                if (_heartbeatAudio.volume <= 0.005f)
                {
                    _heartbeatAudio.Stop();
                }
            }
        }

        private bool CanDetectPlayer(out float distToPlayer, out bool hasClearSight)
        {
            distToPlayer = float.MaxValue;
            hasClearSight = false;

            if (_playerCtrl == null || !_playerCtrl.gameObject.activeInHierarchy || !_playerCtrl.enabled)
            {
                return false;
            }

            if (IsPlayerInsidePrisonCell())
            {
                return false;
            }

            Vector3 eyeOrigin = GetFaceWorldPosition();
            Vector3 playerTarget = _playerCtrl.transform.position + Vector3.up * (_playerCtrl.IsCrouching ? 0.95f : 1.42f);
            Vector3 toPlayer = playerTarget - eyeOrigin;
            distToPlayer = toPlayer.magnitude;

            hasClearSight = CheckLineOfSight(eyeOrigin, playerTarget);

            if (chaseImmediatelyWhenOutOfCell)
            {
                return true;
            }

            float effectiveRange = _playerCtrl.IsCrouching ? crouchDetectionRange : detectionRange;
            if (_playerTorch != null && _playerTorch.IsTorchOn)
            {
                effectiveRange += torchDetectionBonus;
            }

            if (distToPlayer > effectiveRange) return false;
            if (!hasClearSight) return false;

            if (distToPlayer <= closeSenseRange) return true;

            // Vision cone check
            Vector3 flatFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 flatToPlayer = Vector3.ProjectOnPlane(toPlayer, Vector3.up).normalized;
            if (flatToPlayer.sqrMagnitude < 0.001f) return true;

            float angle = Vector3.Angle(flatFwd, flatToPlayer);
            return angle <= fieldOfViewDeg * 0.5f;
        }

        private bool CheckLineOfSight(Vector3 fromEye, Vector3 toPlayerBody)
        {
            Vector3 dir = toPlayerBody - fromEye;
            float dist = dir.magnitude;
            if (dist < 0.15f) return true;

            if (Physics.Raycast(fromEye, dir / dist, out RaycastHit hit, dist - 0.12f, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                // Ignore self and player colliders
                if (hit.collider == null) return true;
                if (hit.collider.transform.IsChildOf(transform)) return true;
                if (_playerCtrl != null && hit.collider.transform.IsChildOf(_playerCtrl.transform)) return true;
                return false;
            }
            return true;
        }

        private bool CanPhysicallyReachPlayer()
        {
            if (_playerCtrl == null) return false;
            Vector3 fromChest = transform.position + Vector3.up * 1.15f;
            Vector3 toChest = _playerCtrl.transform.position + Vector3.up * 1.05f;
            Vector3 dir = toChest - fromChest;
            float dist = dir.magnitude;
            if (dist < 0.25f) return true;

            if (Physics.SphereCast(fromChest, 0.24f, dir / dist, out RaycastHit hit, dist - 0.15f, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null) return true;
                if (hit.collider.transform.IsChildOf(transform)) return true;
                if (hit.collider.transform.IsChildOf(_playerCtrl.transform)) return true;
                return false;
            }
            return true;
        }

        private void MoveToward(Vector3 worldTarget, float moveSpeed, bool isRunning)
        {
            Vector3 toTarget = worldTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f)
            {
                StopAndIdle();
                return;
            }

            Vector3 desiredDir = toTarget.normalized;

            Vector3 rayOrigin = transform.position + Vector3.up * 0.95f;
            float probeDist = isRunning ? 1.55f : 1.25f;

            if (HitsObstacle(rayOrigin, desiredDir, probeDist))
            {
                Vector3 leftDir = Quaternion.Euler(0f, -42f, 0f) * desiredDir;
                Vector3 rightDir = Quaternion.Euler(0f, 42f, 0f) * desiredDir;
                bool leftBlocked = HitsObstacle(rayOrigin, leftDir, probeDist * 1.15f);
                bool rightBlocked = HitsObstacle(rayOrigin, rightDir, probeDist * 1.15f);

                if (!leftBlocked && rightBlocked) _avoidTurnBias = -1f;
                else if (leftBlocked && !rightBlocked) _avoidTurnBias = 1f;
                else if (Mathf.Approximately(_avoidTurnBias, 0f)) _avoidTurnBias = 1f;

                desiredDir = Quaternion.Euler(0f, _avoidTurnBias * 58f, 0f) * desiredDir;
            }
            else
            {
                _avoidTurnBias = Mathf.MoveTowards(_avoidTurnBias, 0f, Time.deltaTime * 3f);
            }

            if (_smoothedMoveDir.sqrMagnitude < 0.01f) _smoothedMoveDir = transform.forward;
            float steerSmooth = 1f - Mathf.Exp(-(isRunning ? 8.5f : 6.5f) * Time.deltaTime);
            _smoothedMoveDir = Vector3.Slerp(_smoothedMoveDir, desiredDir, steerSmooth).normalized;

            Quaternion targetRot = Quaternion.LookRotation(_smoothedMoveDir, Vector3.up);
            float rotSmooth = 1f - Mathf.Exp(-(isRunning ? 9.5f : 7.0f) * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotSmooth);

            if (_cc.isGrounded && _verticalVel < 0f) _verticalVel = -2.5f;
            _verticalVel += gravity * Time.deltaTime;

            Vector3 move = _smoothedMoveDir * moveSpeed + Vector3.up * _verticalVel;
            _cc.Move(move * Time.deltaTime);

            // Smooth normalized locomotion blend: 0.5 = Walk, 1.0 = Run
            float targetBlend = isRunning ? 1.0f : 0.5f;
            _animSpeedBlend = Mathf.MoveTowards(_animSpeedBlend, targetBlend, Time.deltaTime * 3.2f);

            _footstepTimer -= Time.deltaTime;
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = isRunning ? 0.39f : 0.56f;
                if (_audio != null && _footstepClip != null)
                {
                    _audio.pitch = Random.Range(0.86f, 1.04f);
                    _audio.PlayOneShot(_footstepClip, isRunning ? 0.55f : 0.32f);
                }
            }
        }

        private void StopAndIdle()
        {
            if (_cc.isGrounded && _verticalVel < 0f) _verticalVel = -2.0f;
            _verticalVel += gravity * Time.deltaTime;
            _cc.Move(Vector3.up * (_verticalVel * Time.deltaTime));
            _animSpeedBlend = Mathf.MoveTowards(_animSpeedBlend, 0f, Time.deltaTime * 5f);
        }

        private bool HitsObstacle(Vector3 origin, Vector3 dir, float dist)
        {
            if (Physics.Raycast(origin, dir, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null) return false;
                if (hit.collider.transform.IsChildOf(transform)) return false;
                if (_playerCtrl != null && hit.collider.transform.IsChildOf(_playerCtrl.transform)) return false;
                return true;
            }
            return false;
        }

        private void TriggerCatchPlayer()
        {
            _state = PriestState.CaughtPlayer;
            _caughtTimer = 0f;
            _caughtOverlayAlpha = 0f;
            _showCaughtOverlay = true;
            _isMenuTransitioning = false;
            _menuCursorUnlocked = false;
            _usingKeyboardMenuNav = false;
            _hoveredMenuIndex = -1;
            _selectedMenuIndex = 0;
            _animSpeedBlend = 0f;

            // Face directly toward the player
            if (_playerCtrl != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(_playerCtrl.transform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);

                _playerCtrl.enabled = false;
            }
            if (_playerCam != null) _savedCamLocalRot = _playerCam.transform.localRotation;
            if (_playerAxe != null) _playerAxe.enabled = false;
            if (_playerInteractor != null) _playerInteractor.enabled = false;
            if (_playerLedge != null) _playerLedge.enabled = false;

            if (animator != null)
            {
                animator.SetFloat(HashSpeed, 0f);
                animator.SetBool(HashIsChasing, false);
                animator.SetTrigger(HashCatch);
            }

            if (_audio != null && _catchClip != null)
            {
                _audio.spatialBlend = 0f;
                _audio.PlayOneShot(_catchClip, 0.95f);
            }

            if (showCaughtMenu)
            {
                IsCaughtMenuActive = true;
                BuildCaughtMenuUI();
            }

            onPlayerCaught?.Invoke();
        }

        private void UpdateCaughtState()
        {
            if (_isMenuTransitioning) return;

            _caughtTimer += Time.unscaledDeltaTime;
            _caughtOverlayAlpha = Mathf.Clamp01(_caughtTimer / 0.65f);

            if (_playerCam != null)
            {
                Vector3 priestFace = GetFaceWorldPosition();
                Vector3 toFace = priestFace - _playerCam.transform.position;
                if (toFace.sqrMagnitude > 0.01f)
                {
                    Quaternion lookFace = Quaternion.LookRotation(toFace.normalized, Vector3.up);
                    _playerCam.transform.rotation = Quaternion.Slerp(_playerCam.transform.rotation, lookFace, Time.unscaledDeltaTime * 10f);
                }
            }

            if (showCaughtMenu)
            {
                UpdateCaughtMenuUI();
                return;
            }

            bool pressedRetry = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && _caughtTimer > 0.6f;
            bool autoRetry = autoRetryAfterCatch && _caughtTimer >= catchHoldSeconds;

            if (pressedRetry || autoRetry)
            {
                ResetAfterCatch(reloadFromPrisonCheckpoint: true);
            }
        }

        public void ResetAfterCatch()
        {
            ResetAfterCatch(reloadFromPrisonCheckpoint: true);
        }

        public void ResetAfterCatch(bool reloadFromPrisonCheckpoint)
        {
            _showCaughtOverlay = false;
            _caughtOverlayAlpha = 0f;
            _state = PriestState.Patrol;
            _patrolIndex = 0;
            _patrolPauseTimer = 1.4f;
            _loseSightTimer = 0f;
            _searchTimer = 0f;
            IsCaughtMenuActive = false;

            if (_audio != null) _audio.spatialBlend = 0.75f;
            if (_heartbeatAudio != null && _heartbeatAudio.isPlaying)
            {
                _heartbeatAudio.Stop();
                _heartbeatAudio.volume = 0f;
            }
            _lastDetectScaryTime = -999f;

            // Reset Priest cleanly back to his patrol start position
            bool ccWas = _cc != null && _cc.enabled;
            if (ccWas) _cc.enabled = false;
            transform.position = _spawnPosition;
            transform.rotation = _spawnRotation;
            _smoothedMoveDir = transform.forward;
            Physics.SyncTransforms();
            if (ccWas) _cc.enabled = true;

            if (animator != null)
            {
                animator.ResetTrigger(HashCatch);
                animator.SetTrigger(HashReset);
                animator.SetFloat(HashSpeed, 0f);
                animator.SetBool(HashIsChasing, false);
            }

            // Restore camera local rotation before teleporting
            if (_playerCam != null) _playerCam.transform.localRotation = _savedCamLocalRot;

            if (reloadFromPrisonCheckpoint)
            {
                PrisonWakeSequenceController prisonCtrl = PrisonWakeSequenceController.Instance
                    ?? FindFirstObjectByType<PrisonWakeSequenceController>();
                if (prisonCtrl != null)
                {
                    prisonCtrl.RestorePrisonCheckpoint();
                }
                else
                {
                    VillageItemPickup.ResetAllTempleItems();
                    PrisonCellDoorLockpick cellDoor = FindFirstObjectByType<PrisonCellDoorLockpick>();
                    if (cellDoor != null) cellDoor.ResetToLockedClosed();
                    if (ObjectiveManager.Instance != null)
                    {
                        ObjectiveManager.Instance.ResetFromObjectiveId("picklock_prison_cell");
                    }
                    if (_playerCtrl != null && retryRespawnPoint != null)
                    {
                        _playerCtrl.TeleportTo(retryRespawnPoint.position, retryRespawnPoint.eulerAngles.y, 0f);
                    }
                }
            }
            else if (_playerCtrl != null && retryRespawnPoint != null)
            {
                _playerCtrl.TeleportTo(retryRespawnPoint.position, retryRespawnPoint.eulerAngles.y, 0f);
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            if (_playerCtrl != null)
            {
                _playerCtrl.RestoreFullStamina();
                _playerCtrl.enabled = true;
                _playerCtrl.SetCursorLock(true);
            }
            if (_playerAxe != null) _playerAxe.enabled = true;
            if (_playerInteractor != null) _playerInteractor.enabled = true;
            if (_playerLedge != null) _playerLedge.enabled = true;
        }

        private void UpdateAnimator()
        {
            if (animator == null) return;
            animator.SetFloat(HashSpeed, _animSpeedBlend, 0.16f, Time.deltaTime);
            animator.SetBool(HashIsChasing, _state == PriestState.Chase);
        }

        private void ApplyCustomCatchClipOverride()
        {
            if (animator == null || customCatchClip == null || animator.runtimeAnimatorController == null) return;

            var overrideCtrl = new AnimatorOverrideController(animator.runtimeAnimatorController);
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(overrideCtrl.overridesCount);
            overrideCtrl.GetOverrides(overrides);

            for (int i = 0; i < overrides.Count; i++)
            {
                if (overrides[i].Key != null &&
                    overrides[i].Key.name.IndexOf(catchPlaceholderClipName, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(overrides[i].Key, customCatchClip);
                    break;
                }
            }

            overrideCtrl.ApplyOverrides(overrides);
            animator.runtimeAnimatorController = overrideCtrl;
        }

        private void ResolvePlayerReferences()
        {
            _playerCtrl = FindFirstObjectByType<FirstPersonController>();
            if (_playerCtrl != null)
            {
                _playerAxe = _playerCtrl.GetComponent<FirstPersonAxeController>();
                _playerTorch = _playerCtrl.GetComponent<FirstPersonTorchController>();
                _playerInteractor = _playerCtrl.GetComponent<PlayerInteractor>();
                _playerLedge = _playerCtrl.GetComponent<FirstPersonLedgeClimb>();
                _playerCam = _playerCtrl.GetComponentInChildren<Camera>();
            }
        }

        public bool IsPlayerInsidePrisonCell()
        {
            if (!safeInsidePrisonCell || _playerCtrl == null) return false;
            if (!_hasPrisonBounds) ResolvePrisonCellBounds();
            if (prisonCellRoot == null || !_hasPrisonBounds) return false;

            Vector3 playerCenter = _playerCtrl.transform.position + Vector3.up * 0.9f;
            Vector3 localPt = prisonCellRoot.InverseTransformPoint(playerCenter);

            Bounds checkBounds = _prisonLocalBounds;
            checkBounds.Expand(cellBoundsPadding * 2f);
            return checkBounds.Contains(localPt);
        }

        private void ResolvePrisonCellBounds()
        {
            if (prisonCellRoot == null)
            {
                GameObject cageGo = GameObject.Find("Temple_PrisonCage");
                if (cageGo != null) prisonCellRoot = cageGo.transform;
            }
            if (prisonCellRoot == null)
            {
                _hasPrisonBounds = false;
                return;
            }

            bool init = false;
            Bounds localB = default;

            MeshFilter[] filters = prisonCellRoot.GetComponentsInChildren<MeshFilter>(true);
            foreach (MeshFilter mf in filters)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                EncapsulateMeshBoundsInLocal(prisonCellRoot, mf.transform, mf.sharedMesh.bounds, ref localB, ref init);
            }

            if (!init)
            {
                Renderer[] rends = prisonCellRoot.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer r in rends)
                {
                    if (r == null) continue;
                    EncapsulateWorldBoundsInLocal(prisonCellRoot, r.bounds, ref localB, ref init);
                }
            }

            _prisonLocalBounds = localB;
            _hasPrisonBounds = init;
        }

        private static void EncapsulateMeshBoundsInLocal(Transform root, Transform meshTransform, Bounds meshLocalB, ref Bounds rootLocalB, ref bool init)
        {
            Vector3 min = meshLocalB.min;
            Vector3 max = meshLocalB.max;
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int iz = 0; iz < 2; iz++)
                    {
                        Vector3 localCorner = new Vector3(
                            ix == 0 ? min.x : max.x,
                            iy == 0 ? min.y : max.y,
                            iz == 0 ? min.z : max.z
                        );
                        Vector3 worldCorner = meshTransform.TransformPoint(localCorner);
                        Vector3 lp = root.InverseTransformPoint(worldCorner);
                        if (!init)
                        {
                            rootLocalB = new Bounds(lp, Vector3.zero);
                            init = true;
                        }
                        else
                        {
                            rootLocalB.Encapsulate(lp);
                        }
                    }
                }
            }
        }

        private static void EncapsulateWorldBoundsInLocal(Transform root, Bounds worldB, ref Bounds localB, ref bool init)
        {
            Vector3 min = worldB.min;
            Vector3 max = worldB.max;
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int iz = 0; iz < 2; iz++)
                    {
                        Vector3 corner = new Vector3(
                            ix == 0 ? min.x : max.x,
                            iy == 0 ? min.y : max.y,
                            iz == 0 ? min.z : max.z
                        );
                        Vector3 lp = root.InverseTransformPoint(corner);
                        if (!init)
                        {
                            localB = new Bounds(lp, Vector3.zero);
                            init = true;
                        }
                        else
                        {
                            localB.Encapsulate(lp);
                        }
                    }
                }
            }
        }

        private Vector3 GetFaceWorldPosition()
        {
            if (_headBone != null)
            {
                return _headBone.position + Vector3.up * 0.08f;
            }
            return transform.position + Vector3.up * eyeHeight;
        }

        private void EnsureFaceLight()
        {
            if (faceLight == null)
            {
                Transform existing = transform.Find("Priest_FaceLight");
                if (existing != null) faceLight = existing.GetComponent<Light>();
            }

            if (faceLight == null)
            {
                GameObject lightObj = new GameObject("Priest_FaceLight");
                lightObj.transform.SetParent(transform, false);
                faceLight = lightObj.AddComponent<Light>();
            }

            faceLight.type = LightType.Point;
            faceLight.color = faceLightColor;
            faceLight.range = faceLightRange;
            faceLight.shadows = LightShadows.None;
            if (faceLight.GetComponent<HDAdditionalLightData>() == null)
            {
                faceLight.gameObject.AddComponent<HDAdditionalLightData>();
            }
            faceLight.lightUnit = LightUnit.Candela;
            faceLight.intensity = faceLightCandela;
            UpdateFaceLightPosition();
        }

        private void UpdateFaceLightPosition()
        {
            if (faceLight == null) return;
            Vector3 facePos = GetFaceWorldPosition();
            Vector3 worldOffset = transform.right * faceLightOffset.x
                                + Vector3.up * faceLightOffset.y
                                + transform.forward * faceLightOffset.z;
            faceLight.transform.position = facePos + worldOffset;
        }

        private void BuildCaughtMenuUI()
        {
            CleanupCaughtMenuUI();

            _caughtCanvasRoot = new GameObject("CursedPriest_CaughtMenuCanvas");
            Canvas canvas = _caughtCanvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 220;

            CanvasScaler scaler = _caughtCanvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Font timesBold = ResolveTimesNewRomanFont(bold: true);
            Font timesRegular = ResolveTimesNewRomanFont(bold: false);

            GameObject backdropGo = new GameObject("Caught_Backdrop");
            backdropGo.transform.SetParent(_caughtCanvasRoot.transform, false);
            RectTransform bgRect = backdropGo.AddComponent<RectTransform>();
            StretchFullRect(bgRect);
            Image bgImg = backdropGo.AddComponent<Image>();
            bgImg.color = new Color(0.10f, 0.008f, 0.008f, 0.86f);
            bgImg.raycastTarget = false;
            _caughtBackdropGroup = backdropGo.AddComponent<CanvasGroup>();
            _caughtBackdropGroup.alpha = 0f;
            _caughtBackdropGroup.blocksRaycasts = false;

            GameObject titleGo = new GameObject("Caught_Title");
            titleGo.transform.SetParent(backdropGo.transform, false);
            RectTransform titleRect = titleGo.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0.5f, 0.5f);
            titleRect.anchorMax = new Vector2(0.5f, 0.5f);
            titleRect.pivot = new Vector2(0.5f, 0.5f);
            titleRect.anchoredPosition = new Vector2(0f, 178f);
            titleRect.sizeDelta = new Vector2(1500f, 96f);

            Text titleTxt = titleGo.AddComponent<Text>();
            titleTxt.font = timesBold;
            titleTxt.fontSize = 62;
            titleTxt.fontStyle = FontStyle.Bold;
            titleTxt.alignment = TextAnchor.MiddleCenter;
            titleTxt.color = new Color(0.92f, 0.14f, 0.12f, 1f);
            titleTxt.text = string.IsNullOrWhiteSpace(caughtTitleText) ? "CAUGHT BY THE CURSED PRIEST" : caughtTitleText;
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            titleTxt.verticalOverflow = VerticalWrapMode.Overflow;
            titleTxt.raycastTarget = false;

            Shadow titleShadow = titleGo.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            titleShadow.effectDistance = new Vector2(3f, -3f);

            // Subtle atmospheric subtitle beneath the Caught headline
            if (!string.IsNullOrWhiteSpace(caughtSubtitleText))
            {
                GameObject subGo = new GameObject("Caught_Subtitle");
                subGo.transform.SetParent(backdropGo.transform, false);
                RectTransform subRect = subGo.AddComponent<RectTransform>();
                subRect.anchorMin = new Vector2(0.5f, 0.5f);
                subRect.anchorMax = new Vector2(0.5f, 0.5f);
                subRect.pivot = new Vector2(0.5f, 0.5f);
                subRect.anchoredPosition = new Vector2(0f, 114f);
                subRect.sizeDelta = new Vector2(1100f, 44f);

                Text subTxt = subGo.AddComponent<Text>();
                subTxt.font = timesRegular;
                subTxt.fontSize = 24;
                subTxt.alignment = TextAnchor.MiddleCenter;
                subTxt.color = new Color(0.90f, 0.85f, 0.78f, 0.88f);
                subTxt.text = caughtSubtitleText;
                subTxt.raycastTarget = false;

                Shadow subShadow = subGo.AddComponent<Shadow>();
                subShadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                subShadow.effectDistance = new Vector2(1.8f, -1.8f);
            }

            // Sleek crimson divider rule
            GameObject divGo = new GameObject("Caught_Divider");
            divGo.transform.SetParent(backdropGo.transform, false);
            RectTransform divRect = divGo.AddComponent<RectTransform>();
            divRect.anchorMin = new Vector2(0.5f, 0.5f);
            divRect.anchorMax = new Vector2(0.5f, 0.5f);
            divRect.pivot = new Vector2(0.5f, 0.5f);
            divRect.anchoredPosition = new Vector2(0f, 70f);
            divRect.sizeDelta = new Vector2(440f, 2.5f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.color = new Color(0.86f, 0.14f, 0.14f, 0.72f);
            divImg.raycastTarget = false;

            GameObject buttonsRoot = new GameObject("Caught_Buttons");
            buttonsRoot.transform.SetParent(backdropGo.transform, false);
            RectTransform btnsRect = buttonsRoot.AddComponent<RectTransform>();
            StretchFullRect(btnsRect);
            _caughtButtonsGroup = buttonsRoot.AddComponent<CanvasGroup>();
            _caughtButtonsGroup.alpha = 0f;
            _caughtButtonsGroup.blocksRaycasts = false;

            _caughtMenuButtons.Clear();
            _caughtMenuButtons.Add(CreateCaughtMenuButton(buttonsRoot.transform, "LastCheckpoint_Button", "Last Checkpoint", new Vector2(0f, -10f), timesRegular, 46));
            _caughtMenuButtons.Add(CreateCaughtMenuButton(buttonsRoot.transform, "MainMenu_Button", "Main Menu", new Vector2(0f, -96f), timesRegular, 46));
            _caughtMenuButtons.Add(CreateCaughtMenuButton(buttonsRoot.transform, "ExitGame_Button", "Exit Game", new Vector2(0f, -182f), timesRegular, 46));

            GameObject fadeGo = new GameObject("Caught_BlackTransition");
            fadeGo.transform.SetParent(_caughtCanvasRoot.transform, false);
            RectTransform fadeRect = fadeGo.AddComponent<RectTransform>();
            StretchFullRect(fadeRect);
            Image fadeImg = fadeGo.AddComponent<Image>();
            fadeImg.color = Color.black;
            fadeImg.raycastTarget = false;
            _caughtBlackFadeGroup = fadeGo.AddComponent<CanvasGroup>();
            _caughtBlackFadeGroup.alpha = 0f;
            _caughtBlackFadeGroup.blocksRaycasts = false;
        }

        private CaughtMenuButtonEntry CreateCaughtMenuButton(
            Transform parent,
            string goName,
            string label,
            Vector2 anchoredPos,
            Font font,
            int fontSize)
        {
            GameObject btnGo = new GameObject(goName);
            btnGo.transform.SetParent(parent, false);
            RectTransform hitRect = btnGo.AddComponent<RectTransform>();
            hitRect.anchorMin = new Vector2(0.5f, 0.5f);
            hitRect.anchorMax = new Vector2(0.5f, 0.5f);
            hitRect.pivot = new Vector2(0.5f, 0.5f);
            hitRect.anchoredPosition = anchoredPos;
            hitRect.sizeDelta = new Vector2(440f, 68f);

            GameObject visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(btnGo.transform, false);
            RectTransform visualRect = visualGo.AddComponent<RectTransform>();
            StretchFullRect(visualRect);

            GameObject txtGo = new GameObject("Label");
            txtGo.transform.SetParent(visualGo.transform, false);
            RectTransform txtRect = txtGo.AddComponent<RectTransform>();
            StretchFullRect(txtRect);

            Text txt = txtGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Normal;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.text = label;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;

            Shadow shadow = txtGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.90f);
            shadow.effectDistance = new Vector2(2.2f, -2.2f);

            GameObject barGo = new GameObject("HoverAccentBar");
            barGo.transform.SetParent(visualGo.transform, false);
            RectTransform barRect = barGo.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0.5f, 0f);
            barRect.anchorMax = new Vector2(0.5f, 0f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.anchoredPosition = new Vector2(0f, 4f);
            barRect.sizeDelta = new Vector2(250f, 2.5f);

            Image barImg = barGo.AddComponent<Image>();
            barImg.color = new Color(0.90f, 0.15f, 0.14f, 0f);
            barImg.raycastTarget = false;

            return new CaughtMenuButtonEntry
            {
                HitRect = hitRect,
                VisualRect = visualRect,
                Label = txt,
                AccentBar = barImg,
                HoverBlend = 0f
            };
        }

        private void UpdateCaughtMenuUI()
        {
            if (_caughtCanvasRoot == null)
            {
                BuildCaughtMenuUI();
            }

            if (_caughtBackdropGroup != null)
            {
                float u = Mathf.Clamp01(_caughtTimer / 0.65f);
                _caughtBackdropGroup.alpha = u * u * (3f - 2f * u);
            }

            float btnReveal = Mathf.Clamp01((_caughtTimer - menuButtonsRevealDelay) / 0.45f);
            if (_caughtButtonsGroup != null)
            {
                _caughtButtonsGroup.alpha = btnReveal * btnReveal * (3f - 2f * btnReveal);
            }

            bool interactive = _caughtTimer >= menuButtonsRevealDelay + 0.08f;
            if (interactive && !_menuCursorUnlocked)
            {
                _menuCursorUnlocked = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (!interactive) return;

            // Keep cursor cleanly unlocked while Caught Menu is active
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            int activeHover = -1;
            bool clickedMouse = false;

            if (Mouse.current != null)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                for (int i = 0; i < _caughtMenuButtons.Count; i++)
                {
                    if (_caughtMenuButtons[i].HitRect != null &&
                        RectTransformUtility.RectangleContainsScreenPoint(_caughtMenuButtons[i].HitRect, mousePos, null))
                    {
                        activeHover = i;
                        break;
                    }
                }
                clickedMouse = Mouse.current.leftButton.wasPressedThisFrame;
            }

            bool keyboardConfirm = false;
            if (Keyboard.current != null && _caughtMenuButtons.Count > 0)
            {
                if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame)
                {
                    _usingKeyboardMenuNav = true;
                    _selectedMenuIndex = (_selectedMenuIndex + 1) % _caughtMenuButtons.Count;
                    PlayMenuHoverSfx();
                }
                else if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                {
                    _usingKeyboardMenuNav = true;
                    _selectedMenuIndex = (_selectedMenuIndex - 1 + _caughtMenuButtons.Count) % _caughtMenuButtons.Count;
                    PlayMenuHoverSfx();
                }

                if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
                {
                    keyboardConfirm = true;
                }
                else if (Keyboard.current.rKey.wasPressedThisFrame)
                {
                    TriggerCaughtMenuAction(0);
                    return;
                }
            }

            if (activeHover >= 0)
            {
                _usingKeyboardMenuNav = false;
                if (activeHover != _hoveredMenuIndex)
                {
                    _selectedMenuIndex = activeHover;
                    PlayMenuHoverSfx();
                }
            }
            _hoveredMenuIndex = activeHover;

            int highlightedIndex = activeHover >= 0 ? activeHover : (_usingKeyboardMenuNav ? _selectedMenuIndex : -1);
            Color normalCol = Color.white;
            Color hoverCol = new Color(0.90f, 0.15f, 0.14f, 1f);
            float dt = Time.unscaledDeltaTime;

            for (int i = 0; i < _caughtMenuButtons.Count; i++)
            {
                CaughtMenuButtonEntry entry = _caughtMenuButtons[i];
                bool isLit = (highlightedIndex == i);
                entry.HoverBlend = Mathf.MoveTowards(entry.HoverBlend, isLit ? 1f : 0f, dt * 10f);
                float e = entry.HoverBlend * entry.HoverBlend * (3f - 2f * entry.HoverBlend);

                if (entry.Label != null)
                {
                    entry.Label.color = Color.Lerp(normalCol, hoverCol, e);
                }
                if (entry.VisualRect != null)
                {
                    float s = Mathf.Lerp(1f, 1.10f, e);
                    entry.VisualRect.localScale = new Vector3(s, s, 1f);
                }
                if (entry.AccentBar != null)
                {
                    Color c = hoverCol;
                    c.a = e * 0.92f;
                    entry.AccentBar.color = c;
                    Vector3 bs = entry.AccentBar.rectTransform.localScale;
                    bs.x = Mathf.Lerp(0.18f, 1f, e);
                    entry.AccentBar.rectTransform.localScale = bs;
                }
            }

            if (clickedMouse && activeHover >= 0)
            {
                TriggerCaughtMenuAction(activeHover);
            }
            else if (keyboardConfirm && _selectedMenuIndex >= 0 && _selectedMenuIndex < _caughtMenuButtons.Count)
            {
                TriggerCaughtMenuAction(_selectedMenuIndex);
            }
        }

        private void TriggerCaughtMenuAction(int buttonIndex)
        {
            if (_isMenuTransitioning) return;
            PlayMenuClickSfx();

            switch (buttonIndex)
            {
                case 0:
                    StartCoroutine(LoadLastCheckpointRoutine());
                    break;
                case 1: // Main Menu
                    StartCoroutine(ReturnToMainMenuRoutine());
                    break;
                case 2: // Exit Game
                    StartCoroutine(ExitGameRoutine());
                    break;
            }
        }

        private IEnumerator LoadLastCheckpointRoutine()
        {
            _isMenuTransitioning = true;

            yield return FadeBlackTransitionRoutine(0f, 1f, 0.42f);

            if (_caughtBackdropGroup != null) _caughtBackdropGroup.alpha = 0f;
            if (_caughtButtonsGroup != null) _caughtButtonsGroup.alpha = 0f;

            ResetAfterCatch(reloadFromPrisonCheckpoint: true);

            yield return new WaitForSecondsRealtime(0.14f);
            yield return FadeBlackTransitionRoutine(1f, 0f, 0.62f);

            CleanupCaughtMenuUI();
            _isMenuTransitioning = false;
        }

        private IEnumerator ReturnToMainMenuRoutine()
        {
            _isMenuTransitioning = true;
            yield return FadeBlackTransitionRoutine(0f, 1f, 0.55f);

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            IsCaughtMenuActive = false;
            VillageItemRegistry.Clear();
            PrisonWakeSequenceController.ResetStaticPrisonPhase();

            if (!string.IsNullOrEmpty(mainMenuSceneName) && Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                AsyncOperation op = SceneManager.LoadSceneAsync(mainMenuSceneName);
                while (op != null && !op.isDone) yield return null;
            }
            else
            {
                Debug.LogError($"Could not load scene '{mainMenuSceneName}'. Check Build Settings.");
                yield return FadeBlackTransitionRoutine(1f, 0f, 0.35f);
                IsCaughtMenuActive = true;
                _isMenuTransitioning = false;
            }
        }

        private IEnumerator ExitGameRoutine()
        {
            _isMenuTransitioning = true;
            yield return FadeBlackTransitionRoutine(0f, 1f, 0.45f);

            IsCaughtMenuActive = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator FadeBlackTransitionRoutine(float fromAlpha, float toAlpha, float duration)
        {
            if (_caughtBlackFadeGroup == null) yield break;
            float dur = Mathf.Max(0.05f, duration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                _caughtBlackFadeGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, u * u * (3f - 2f * u));
                yield return null;
            }
            _caughtBlackFadeGroup.alpha = toAlpha;
        }

        private void CleanupCaughtMenuUI()
        {
            _caughtMenuButtons.Clear();
            _caughtBackdropGroup = null;
            _caughtButtonsGroup = null;
            _caughtBlackFadeGroup = null;
            if (_caughtCanvasRoot != null)
            {
                Destroy(_caughtCanvasRoot);
                _caughtCanvasRoot = null;
            }
        }

        private void PlayMenuHoverSfx()
        {
            if (_uiSfxAudio != null && _menuHoverClip != null)
            {
                _uiSfxAudio.pitch = Random.Range(0.97f, 1.03f);
                _uiSfxAudio.PlayOneShot(_menuHoverClip, 0.72f);
            }
        }

        private void PlayMenuClickSfx()
        {
            if (_uiSfxAudio != null && _menuClickClip != null)
            {
                _uiSfxAudio.pitch = 1f;
                _uiSfxAudio.PlayOneShot(_menuClickClip, 0.85f);
            }
        }

        private static void StretchFullRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private static Font ResolveTimesNewRomanFont(bool bold)
        {
#if UNITY_EDITOR
            string assetPath = bold
                ? "Assets/LastSignal/MainMenu/Fonts/TimesNewRomanBold.ttf"
                : "Assets/LastSignal/MainMenu/Fonts/TimesNewRoman.ttf";
            Font bundled = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(assetPath);
            if (bundled != null) return bundled;
#endif
            Font osFont = Font.CreateDynamicFontFromOSFont(bold ? "Times New Roman Bold" : "Times New Roman", bold ? 62 : 46);
            if (osFont != null) return osFont;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void OnGUI()
        {
            if (showCaughtMenu) return;
            if (!_showCaughtOverlay || _caughtOverlayAlpha <= 0.01f || _pixelTex == null) return;

            if (_caughtTitleStyle == null)
            {
                _caughtTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 36,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.95f, 0.18f, 0.14f, 1f) }
                };
            }
            if (_caughtSubStyle == null)
            {
                _caughtSubStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.92f, 0.88f, 0.82f, 0.95f) }
                };
            }

            GUI.depth = -900;
            Color prev = GUI.color;

            // Deep dark crimson horror blackout overlay
            GUI.color = new Color(0.16f, 0.01f, 0.01f, _caughtOverlayAlpha * 0.82f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _pixelTex);

            GUI.color = new Color(1f, 1f, 1f, _caughtOverlayAlpha);
            float cy = Screen.height * 0.44f;
            GUI.Label(new Rect(0f, cy - 28f, Screen.width, 52f), "CAUGHT BY THE CURSED PRIEST", _caughtTitleStyle);

            string sub = autoRetryAfterCatch
                ? $"Returning to the cell...  (or press [R] to retry)"
                : "Press [R] to Retry";
            GUI.Label(new Rect(0f, cy + 28f, Screen.width, 30f), sub, _caughtSubStyle);

            GUI.color = prev;
        }

        private void OnDrawGizmosSelected()
        {
            // Yellow detection range & vision cone
            Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.75f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.2f, detectionRange);

            Vector3 leftRay = Quaternion.Euler(0f, -fieldOfViewDeg * 0.5f, 0f) * transform.forward;
            Vector3 rightRay = Quaternion.Euler(0f, fieldOfViewDeg * 0.5f, 0f) * transform.forward;
            Gizmos.DrawLine(transform.position + Vector3.up * 1.4f, transform.position + Vector3.up * 1.4f + leftRay * detectionRange);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.4f, transform.position + Vector3.up * 1.4f + rightRay * detectionRange);

            // Red catch distance ring
            Gizmos.color = new Color(1f, 0.18f, 0.12f, 0.9f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.2f, catchDistance);

            // Cyan patrol loop
            if (patrolPoints != null && patrolPoints.Count > 1)
            {
                Gizmos.color = new Color(0.2f, 0.92f, 1f, 0.85f);
                for (int i = 0; i < patrolPoints.Count; i++)
                {
                    Transform a = patrolPoints[i];
                    Transform b = patrolPoints[(i + 1) % patrolPoints.Count];
                    if (a != null && b != null)
                    {
                        Gizmos.DrawLine(a.position + Vector3.up * 0.3f, b.position + Vector3.up * 0.3f);
                        Gizmos.DrawSphere(a.position + Vector3.up * 0.3f, 0.25f);
                    }
                }
            }

            if (safeInsidePrisonCell && prisonCellRoot != null)
            {
                if (!_hasPrisonBounds) ResolvePrisonCellBounds();
                if (_hasPrisonBounds)
                {
                    Matrix4x4 prevMatrix = Gizmos.matrix;
                    Gizmos.matrix = prisonCellRoot.localToWorldMatrix;
                    Gizmos.color = new Color(0.2f, 0.95f, 0.35f, 0.85f);
                    Bounds drawB = _prisonLocalBounds;
                    drawB.Expand(cellBoundsPadding * 2f);
                    Gizmos.DrawWireCube(drawB.center, drawB.size);
                    Gizmos.matrix = prevMatrix;
                }
            }
        }

        private static AudioClip BuildHorrorAlertClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.95f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t * 22f) * Mathf.Exp(-t * 2.8f);
                float screech = Mathf.Sin(2f * Mathf.PI * (310f + t * 140f) * t) * 0.32f
                              + Mathf.Sin(2f * Mathf.PI * (329f + t * 115f) * t) * 0.28f
                              + Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.40f;
                data[i] = Mathf.Clamp(screech * env * 0.85f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PriestAlertSting", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHorrorCatchClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.35f);
            float[] data = new float[n];
            var rng = new System.Random(13);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float slam = Mathf.Sin(2f * Mathf.PI * (92f * Mathf.Exp(-t * 4f)) * t) * Mathf.Exp(-t * 3.5f) * 0.65f;
                float chord = (Mathf.Sin(2f * Mathf.PI * 220f * t) + Mathf.Sin(2f * Mathf.PI * 233f * t) + Mathf.Sin(2f * Mathf.PI * 466f * t)) * 0.24f * Mathf.Exp(-t * 2.1f);
                float rasp = ((float)rng.NextDouble() * 2f - 1f) * 0.35f * Mathf.Exp(-t * 7f);
                data[i] = Mathf.Clamp((slam + chord + rasp) * 0.9f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PriestCatchStinger", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHeavyFootstepClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.16f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float thud = Mathf.Sin(2f * Mathf.PI * 68f * t) * Mathf.Exp(-t * 28f) * 0.65f;
                float grit = (Mathf.PerlinNoise(t * 220f, 5.1f) - 0.5f) * 0.35f * Mathf.Exp(-t * 36f);
                data[i] = Mathf.Clamp(thud + grit, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PriestFootstep", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMenuHoverClip()
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.095f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float attack = Mathf.Clamp01(t / 0.004f);
                float tick = Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Exp(-t * 58f) * 0.28f;
                float body = Mathf.Sin(2f * Mathf.PI * 340f * t) * Mathf.Exp(-t * 36f) * 0.34f;
                float air = (Mathf.PerlinNoise(t * 2400f, 1.3f) - 0.5f) * Mathf.Exp(-t * 65f) * 0.14f;
                data[i] = Mathf.Clamp((tick + body + air) * attack, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("CaughtMenu_HoverSFX", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMenuClickClip()
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.24f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float attack = Mathf.Clamp01(t / 0.003f);
                float sub = Mathf.Sin(2f * Mathf.PI * (115f - t * 90f) * t) * Mathf.Exp(-t * 15f) * 0.52f;
                float click = Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t * 48f) * 0.30f;
                float harmonic = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 22f) * 0.24f;
                data[i] = Mathf.Clamp((sub + click + harmonic) * attack, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("CaughtMenu_ClickSFX", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
