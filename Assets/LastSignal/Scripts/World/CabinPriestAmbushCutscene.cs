using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastSignal.World
{
    [DefaultExecutionOrder(12)]
    public class CabinPriestAmbushCutscene : MonoBehaviour
    {
        [Serializable]
        public struct SubtitleCue
        {
            public float startTime;
            public float endTime;
            [TextArea(1, 3)]
            public string text;
            public AudioClip voiceClip;
        }

        public static CabinPriestAmbushCutscene Instance { get; private set; }
        public static bool IsPlayingCabinAmbush { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            IsPlayingCabinAmbush = false;
        }

        [Header("Trigger & Story Flow")]
        public bool playAfterCabinSleep = true;
        public bool handoffToTemplePrison = true;

        [Header("Scene Anchors (Auto-Wired by Editor Tool)")]
        public SleepBedInteractable sleepBed;
        public InteractableDoor cabinDoor;
        public Transform bedCameraPoint;
        public Transform doorLookTarget;
        public Transform tableLookTarget;
        public GameObject ambushPriestRoot;
        public Animator ambushPriestAnimator;
        public Light ambushPriestFaceLight;

        [Header("HDRP Night Cutscene Lighting")]
        [Range(0.25f, 3.0f)] public float cabinCutsceneLightMultiplier = 1.0f;

        [Header("Black Screen / Optional Cutscene Video")]
        public float blackScreenHoldSeconds = 2.6f;
        public VideoClip blackScreenVideoClip;
        public float prisonWakeFadeDuration = 2.6f;

        [Header("Subtitles (Times New Roman Bold, Yellow, Borderless)")]
        public Font subtitleFont;
        public int subtitleFontSize = 38;
        public FontStyle subtitleFontStyle = FontStyle.Bold;
        public Color subtitleColor = new Color(1.0f, 0.86f, 0.16f, 1f);
        public List<SubtitleCue> subtitles = new List<SubtitleCue>
        {
            new SubtitleCue
            {
                startTime = 2.9f,
                endTime = 5.1f,
                text = "Wait... who opened the door?"
            },
            new SubtitleCue
            {
                startTime = 6.15f,
                endTime = 7.55f,
                text = "No- WHO'S THERE?!"
            }
        };

        [Header("Optional Voiceover & Audio")]
        public AudioClip voiceOverClip;
        public float voiceOverStartDelay = 2.8f;
        [Range(0f, 1.5f)] public float voiceOverVolume = 1.0f;
        [Range(0f, 1f)] public float sfxVolume = 0.88f;

        [Header("Events")]
        public UnityEvent onAmbushStarted;
        public UnityEvent onPriestRevealed;
        public UnityEvent onPlayerHitBlackout;
        public UnityEvent onAmbushFinished;

        public bool HasPlayed => _hasPlayed;
        public bool IsPlaying => _playing;

        private bool _hasPlayed;
        private bool _playing;

        // Cached player components
        private FirstPersonController _fpCtrl;
        private FirstPersonBodyView _bodyView;
        private FirstPersonHandsView _handsView;
        private FirstPersonAxeController _axeCtrl;
        private FirstPersonTorchController _torchCtrl;
        private FirstPersonLedgeClimb _ledgeClimb;
        private PlayerInteractor _interactor;
        private Transform _cameraPivot;
        private Camera _playerCamera;

        private bool _wasAxeEnabled;
        private bool _wasTorchEnabled;
        private bool _wasLedgeEnabled;
        private bool _wasInteractorEnabled;
        private float _savedFov = 68f;
        private Vector3 _savedPivotLocalPos;
        private Quaternion _savedPivotLocalRot;

        private readonly List<Renderer> _hiddenPlayerRenderers = new List<Renderer>();

        // Priest initial standing pose & strike arm
        private Vector3 _priestStartPos;
        private Quaternion _priestStartRot;
        private Transform _priestHeadBone;
        private Transform _priestRightUpperArm;
        private Transform _priestRightLowerArm;
        private Quaternion _priestArmRestLocal;
        private bool _capturedPriestRest;
        private float _armStrikeProgress = -1f;

        private GameObject _cutsceneLightsRoot;
        private Light _cabinFillLight;
        private Light _openDoorMoonLight;
        private Light _bedRimLight;
        private Light _priestKeyLight;

        // Full-screen borderless overlay UI
        private GameObject _uiCanvasRoot;
        private RawImage _fullBlackImg;
        private RawImage _impactFlashImg;
        private RawImage _upperEyelidImg;
        private RawImage _lowerEyelidImg;
        private RawImage _videoRawImg;
        private VideoPlayer _videoPlayer;
        private RenderTexture _videoRT;
        private Text _subtitleText;
        private CanvasGroup _subtitleGroup;
        private Texture2D _upperEyelidTex;
        private Texture2D _lowerEyelidTex;

        // Audio
        private AudioSource _sfxAudio;
        private AudioSource _voiceAudio;
        private AudioClip _doorCreakBangClip;
        private AudioClip _startledGaspClip;
        private AudioClip _nightWindClip;
        private AudioClip _horrorStingerClip;
        private AudioClip _lungeWhooshClip;
        private AudioClip _hitBlackoutClip;
        private AudioClip _prisonDragClangClip;

        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashCatch = Animator.StringToHash("Catch");

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (ambushPriestRoot != null)
            {
                _priestStartPos = ambushPriestRoot.transform.position;
                _priestStartRot = ambushPriestRoot.transform.rotation;
                ambushPriestRoot.SetActive(false);
            }

            _sfxAudio = gameObject.AddComponent<AudioSource>();
            _sfxAudio.spatialBlend = 0f;
            _sfxAudio.playOnAwake = false;

            _voiceAudio = gameObject.AddComponent<AudioSource>();
            _voiceAudio.spatialBlend = 0f;
            _voiceAudio.playOnAwake = false;

            _doorCreakBangClip = BuildDoorCreakBangClip();
            _startledGaspClip = BuildStartledGaspClip();
            _nightWindClip = BuildNightDraftClip();
            _horrorStingerClip = BuildHorrorStingerClip();
            _lungeWhooshClip = BuildLungeWhooshClip();
            _hitBlackoutClip = BuildBrutalHitImpactClip();
            _prisonDragClangClip = BuildPrisonDragClangClip();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsPlayingCabinAmbush = false;
            }
            CleanupRuntimeOverlay();
            CleanupCutsceneLights();
            RestoreHiddenPlayerRenderers();
            if (_doorCreakBangClip != null) Destroy(_doorCreakBangClip);
            if (_startledGaspClip != null) Destroy(_startledGaspClip);
            if (_nightWindClip != null) Destroy(_nightWindClip);
            if (_horrorStingerClip != null) Destroy(_horrorStingerClip);
            if (_lungeWhooshClip != null) Destroy(_lungeWhooshClip);
            if (_hitBlackoutClip != null) Destroy(_hitBlackoutClip);
            if (_prisonDragClangClip != null) Destroy(_prisonDragClangClip);
        }

        public void BeginAmbushCutscene(bool handoffToPrison = true)
        {
            if (_playing) return;

            if (IntroWakeCutsceneController.Instance != null)
            {
                IntroWakeCutsceneController.Instance.AbortCutsceneImmediate();
            }

            _hasPlayed = true;
            _playing = true;
            IsPlayingCabinAmbush = true;
            handoffToTemplePrison = handoffToPrison;

            StartCoroutine(RunAmbushCutsceneRoutine());
        }

        private IEnumerator RunAmbushCutsceneRoutine()
        {
            CacheReferences();
            if (_fpCtrl == null || _cameraPivot == null)
            {
                _playing = false;
                IsPlayingCabinAmbush = false;
                yield break;
            }

            BuildRuntimeOverlayUI();
            SetBlackVeil(1f);
            SetEyelids(0f);

            if (sleepBed != null)
            {
                sleepBed.ClearBlackoutImmediate();
            }

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.TransitionToNight(0.15f);
            }

            // Lock controls & hide HUD/hands cleanly
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            FreezePlayerControls();

            Vector3 eyeWorld = bedCameraPoint != null
                ? bedCameraPoint.position + Vector3.up * 0.24f
                : (sleepBed != null ? sleepBed.transform.position + Vector3.up * 1.18f : _fpCtrl.transform.position + Vector3.up * 1.25f);

            Vector3 doorWorld = ResolveDoorLookWorld(eyeWorld);
            Vector3 tableWorld = ResolveTableLookWorld(eyeWorld);

            Vector3 roomCenterXZ = (doorWorld + tableWorld) * 0.5f;
            Vector3 towardRoom = Vector3.ProjectOnPlane(roomCenterXZ - eyeWorld, Vector3.up);
            if (towardRoom.sqrMagnitude > 0.04f)
            {
                eyeWorld += towardRoom.normalized * 0.36f;
            }

            _fpCtrl.TeleportTo(new Vector3(eyeWorld.x, eyeWorld.y - 1.0f, eyeWorld.z), _fpCtrl.transform.eulerAngles.y, 0f);
            _cameraPivot.position = eyeWorld;

            PrepareAmbushPriest(eyeWorld, tableWorld);

            BuildCutsceneLights(eyeWorld, doorWorld, tableWorld);

            if (cabinDoor != null)
            {
                cabinDoor.Close();
            }

            // Compute exact look rotations from the bed pillow:
            // (a) Initial groggy ceiling/center gaze between Door and Table
            Vector3 toDoor = (doorWorld - eyeWorld).normalized;
            Vector3 toTable = (tableWorld - eyeWorld).normalized;
            Vector3 wakeMidDir = Vector3.Slerp(toDoor, toTable, 0.30f);
            wakeMidDir.y = Mathf.Clamp(wakeMidDir.y + 0.14f, -0.3f, 0.45f);
            Quaternion rotWakeStart = Quaternion.LookRotation(wakeMidDir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, -16f);
            Quaternion rotLookDoor = Quaternion.LookRotation(toDoor, Vector3.up) * Quaternion.Euler(0f, 0f, -5f);

            Vector3 priestFaceWorld = GetPriestFaceWorldPos(tableWorld);
            Quaternion rotLookPriest = Quaternion.LookRotation((priestFaceWorld - eyeWorld).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, 2f);

            _cameraPivot.rotation = rotWakeStart;
            if (_playerCamera != null)
            {
                _playerCamera.fieldOfView = _savedFov;
                _playerCamera.transform.localPosition = Vector3.zero;
                _playerCamera.transform.localRotation = Quaternion.identity;
            }

            onAmbushStarted?.Invoke();

            const float hitImpactTime = 7.62f;
            const float hardBlackoutTime = 7.82f;

            float elapsed = 0f;
            bool playedDoorSound = false;
            bool playedGasp = false;
            bool playedWind = false;
            bool playedStinger = false;
            bool triggeredLunge = false;
            bool playedHit = false;
            bool playedMainVoice = false;
            var playedSubVoices = new HashSet<int>();

            Vector3 priestLungeTarget = eyeWorld + (priestFaceWorld - eyeWorld).normalized * 0.72f;
            priestLungeTarget.y = _priestStartPos.y;

            while (elapsed < hardBlackoutTime)
            {
                elapsed += Time.deltaTime;
                float t = elapsed;

                if (!playedDoorSound && t >= 0.60f)
                {
                    playedDoorSound = true;
                    if (cabinDoor != null) cabinDoor.Open();
                    PlaySfx(_doorCreakBangClip, 0.92f);
                }

                if (!playedGasp && t >= 1.25f)
                {
                    playedGasp = true;
                    PlaySfx(_startledGaspClip, 0.78f);
                }

                if (!playedWind && t >= 2.70f)
                {
                    playedWind = true;
                    PlaySfx(_nightWindClip, 0.55f);
                }

                if (!playedMainVoice && voiceOverClip != null && _voiceAudio != null && t >= Mathf.Max(0f, voiceOverStartDelay))
                {
                    playedMainVoice = true;
                    _voiceAudio.PlayOneShot(voiceOverClip, voiceOverVolume);
                }

                if (subtitles != null && _voiceAudio != null)
                {
                    for (int i = 0; i < subtitles.Count; i++)
                    {
                        if (subtitles[i].voiceClip != null && !playedSubVoices.Contains(i) && t >= subtitles[i].startTime)
                        {
                            playedSubVoices.Add(i);
                            _voiceAudio.PlayOneShot(subtitles[i].voiceClip, voiceOverVolume);
                        }
                    }
                }

                if (!playedStinger && t >= 6.00f)
                {
                    playedStinger = true;
                    PlaySfx(_horrorStingerClip, 1.0f);
                    onPriestRevealed?.Invoke();
                }

                if (!triggeredLunge && t >= 6.85f)
                {
                    triggeredLunge = true;
                    PlaySfx(_lungeWhooshClip, 0.92f);
                    if (ambushPriestAnimator != null)
                    {
                        ambushPriestAnimator.SetFloat(HashSpeed, 4.5f);
                        ambushPriestAnimator.SetTrigger(HashCatch);
                    }
                }

                if (!playedHit && t >= hitImpactTime)
                {
                    playedHit = true;
                    PlaySfx(_hitBlackoutClip, 1.0f);
                    onPlayerHitBlackout?.Invoke();
                }

                float veilAlpha = 1f - SmootherStep(Mathf.Clamp01((t - 1.15f) / 0.85f));
                float eyelidOpen;
                if (t < 1.25f) eyelidOpen = 0f;
                else if (t < 2.25f) eyelidOpen = Mathf.Lerp(0f, 0.62f, SmootherStep((t - 1.25f) / 1.00f));
                else if (t < 2.55f) eyelidOpen = Mathf.Lerp(0.62f, 0.36f, SmoothStep((t - 2.25f) / 0.30f));
                else if (t < 3.25f) eyelidOpen = Mathf.Lerp(0.36f, 1f, SmootherStep((t - 2.55f) / 0.70f));
                else eyelidOpen = 1f;

                SetBlackVeil(veilAlpha);
                SetEyelids(eyelidOpen);

                Vector3 curCamPos = eyeWorld;
                Quaternion curCamRot = rotWakeStart;
                float curFov = _savedFov;

                if (t < 2.55f)
                {
                    // Startled wake-up on the pillow, slight propped sit-up
                    float u = SmootherStep(Mathf.Clamp01((t - 1.35f) / 1.20f));
                    curCamPos = eyeWorld + Vector3.up * (0.14f * u);
                    curCamRot = Quaternion.Slerp(rotWakeStart, rotLookDoor, u * 0.45f);
                }
                else if (t < 5.15f)
                {
                    float u = SmootherStep(Mathf.Clamp01((t - 2.55f) / 0.85f));
                    float breath = Mathf.Sin(t * 2.8f) * 0.010f;
                    curCamPos = eyeWorld + Vector3.up * (0.14f + 0.08f * u + breath);
                    Quaternion lookFrom = Quaternion.Slerp(rotWakeStart, rotLookDoor, 0.45f);
                    Quaternion doorTremble = Quaternion.Euler(Mathf.Sin(t * 1.9f) * 0.7f, Mathf.Cos(t * 1.4f) * 0.9f, 0f);
                    curCamRot = Quaternion.Slerp(lookFrom, rotLookDoor, u) * doorTremble;
                    curFov = Mathf.Lerp(_savedFov, _savedFov - 4f, u);
                }
                else if (t < 6.85f)
                {
                    float panU = SmootherStep(Mathf.Clamp01((t - 5.15f) / 0.95f));
                    float shockU = SmootherStep(Mathf.Clamp01((t - 6.00f) / 0.42f));
                    curCamPos = eyeWorld + Vector3.up * (0.22f + 0.05f * panU);

                    // Subtle panic recoil tremor when locking eyes with the Priest
                    float shakeAmp = shockU * 1.45f;
                    Quaternion shake = Quaternion.Euler(
                        (Mathf.PerlinNoise(t * 28f, 1.3f) - 0.5f) * shakeAmp,
                        (Mathf.PerlinNoise(2.7f, t * 28f) - 0.5f) * shakeAmp,
                        (Mathf.PerlinNoise(t * 24f, 5.1f) - 0.5f) * shakeAmp * 0.8f
                    );

                    curCamRot = Quaternion.Slerp(rotLookDoor, rotLookPriest, panU) * shake;
                    curFov = Mathf.Lerp(_savedFov - 4f, _savedFov - 13f, shockU);
                }
                else if (t < hitImpactTime)
                {
                    float lungeU = SmoothStep(Mathf.Clamp01((t - 6.85f) / (hitImpactTime - 6.85f)));
                    Vector3 liveFace = GetPriestFaceWorldPos(tableWorld);
                    Quaternion trackPriest = Quaternion.LookRotation((liveFace - curCamPos).normalized, Vector3.up);

                    float panicShake = Mathf.Lerp(1.6f, 4.2f, lungeU);
                    Quaternion shake = Quaternion.Euler(
                        (Mathf.PerlinNoise(t * 42f, 1.9f) - 0.5f) * panicShake,
                        (Mathf.PerlinNoise(3.4f, t * 42f) - 0.5f) * panicShake,
                        (Mathf.PerlinNoise(t * 36f, 6.2f) - 0.5f) * panicShake
                    );

                    curCamPos = eyeWorld + Vector3.up * 0.27f - toTable * (0.14f * lungeU);
                    curCamRot = trackPriest * shake;
                    curFov = Mathf.Lerp(_savedFov - 13f, _savedFov - 18f, lungeU);
                }
                else
                {
                    float hitU = Mathf.Clamp01((t - hitImpactTime) / (hardBlackoutTime - hitImpactTime));
                    Vector3 liveFace = GetPriestFaceWorldPos(tableWorld);
                    Quaternion baseHitRot = Quaternion.LookRotation((liveFace - curCamPos).normalized, Vector3.up);
                    curCamPos = eyeWorld + Vector3.up * Mathf.Lerp(0.27f, 0.08f, hitU);
                    curCamRot = baseHitRot * Quaternion.Euler(28f * hitU, 46f * hitU, 42f * hitU);
                    curFov = Mathf.Lerp(_savedFov - 18f, _savedFov + 8f, hitU);

                    if (_impactFlashImg != null)
                    {
                        float flashA = (1f - hitU) * 0.62f;
                        _impactFlashImg.color = new Color(0.75f, 0.04f, 0.04f, flashA);
                        _impactFlashImg.enabled = flashA > 0.01f;
                    }
                }

                _cameraPivot.position = curCamPos;
                _cameraPivot.rotation = curCamRot;
                if (_playerCamera != null)
                {
                    _playerCamera.fieldOfView = curFov;
                    _playerCamera.transform.localPosition = Vector3.zero;
                    _playerCamera.transform.localRotation = Quaternion.identity;
                }

                UpdateAmbushPriestFrame(t, curCamPos, priestLungeTarget, hitImpactTime);

                UpdateCutsceneLightsFrame(t);

                UpdateSubtitles(t);

                yield return null;
            }

            SetBlackVeil(1f);
            SetEyelids(0f);
            if (_impactFlashImg != null) _impactFlashImg.enabled = false;
            if (_subtitleGroup != null) _subtitleGroup.alpha = 0f;

            _armStrikeProgress = -1f;
            CleanupCutsceneLights();
            if (ambushPriestRoot != null)
            {
                ambushPriestRoot.transform.position = _priestStartPos;
                ambushPriestRoot.transform.rotation = _priestStartRot;
                ambushPriestRoot.SetActive(false);
            }

            if (blackScreenVideoClip != null)
            {
                yield return PlayFullScreenBlackoutVideoRoutine(blackScreenVideoClip);
            }
            else
            {
                yield return new WaitForSeconds(0.55f);
                PlaySfx(_prisonDragClangClip, 0.85f);
                yield return new WaitForSeconds(Mathf.Max(0.8f, blackScreenHoldSeconds - 0.55f));
            }

            PrisonWakeSequenceController prison = PrisonWakeSequenceController.Instance
                ?? FindFirstObjectByType<PrisonWakeSequenceController>();

            if (handoffToTemplePrison && prison != null)
            {
                RestoreCameraPivotDefaults();
                RestoreHiddenPlayerRenderers();
                prison.PreparePrisonStateUnderBlackout();

                if (prison.playPrisonWakeCutscene)
                {
                    RestorePlayerControls();
                    prison.BeginPrisonWakeCutsceneFromBlack();
                    yield return null;
                }
                else
                {
                    RestorePlayerControls();

                    float fadeDur = Mathf.Max(0.8f, prisonWakeFadeDuration);
                    float fadeT = 0f;
                    while (fadeT < fadeDur)
                    {
                        fadeT += Time.deltaTime;
                        float u = SmootherStep(Mathf.Clamp01(fadeT / fadeDur));
                        SetBlackVeil(1f - u);
                        SetEyelids(u);
                        yield return null;
                    }

                    SetBlackVeil(0f);
                    SetEyelids(1f);
                    prison.NotifyWokeUpInPrisonToast();
                }
            }
            else
            {
                RestoreCameraPivotDefaults();
                RestorePlayerControls();
                SetBlackVeil(0f);
                SetEyelids(1f);
            }

            CleanupRuntimeOverlay();
            CleanupCutsceneLights();
            RestoreHiddenPlayerRenderers();
            _playing = false;
            IsPlayingCabinAmbush = false;
            onAmbushFinished?.Invoke();
        }

        private void PrepareAmbushPriest(Vector3 eyeWorld, Vector3 tableWorld)
        {
            if (ambushPriestRoot == null) return;

            ambushPriestRoot.SetActive(true);
            ambushPriestRoot.transform.position = _priestStartPos;

            Vector3 toBed = Vector3.ProjectOnPlane(eyeWorld - _priestStartPos, Vector3.up);
            if (toBed.sqrMagnitude > 0.01f)
            {
                ambushPriestRoot.transform.rotation = Quaternion.LookRotation(toBed.normalized, Vector3.up);
            }
            else
            {
                ambushPriestRoot.transform.rotation = _priestStartRot;
            }

            if (ambushPriestAnimator == null) ambushPriestAnimator = ambushPriestRoot.GetComponentInChildren<Animator>(true);
            if (ambushPriestAnimator != null)
            {
                ambushPriestAnimator.Rebind();
                ambushPriestAnimator.SetFloat(HashSpeed, 0f);
                _priestHeadBone = ambushPriestAnimator.GetBoneTransform(HumanBodyBones.Head);
                _priestRightUpperArm = ambushPriestAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _priestRightLowerArm = ambushPriestAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                if (_priestRightUpperArm != null && !_capturedPriestRest)
                {
                    _priestArmRestLocal = _priestRightUpperArm.localRotation;
                    _capturedPriestRest = true;
                }
            }

            if (ambushPriestFaceLight != null)
            {
                ambushPriestFaceLight.enabled = true;
                ambushPriestFaceLight.lightUnit = LightUnit.Candela;
                ambushPriestFaceLight.range = 8.5f;
                ambushPriestFaceLight.intensity = 45000f * cabinCutsceneLightMultiplier;
            }
        }

        private void BuildCutsceneLights(Vector3 eyeWorld, Vector3 doorWorld, Vector3 tableWorld)
        {
            CleanupCutsceneLights();
            _cutsceneLightsRoot = new GameObject("CabinAmbush_HDRP_LightingRig");

            Vector3 roomCenter = (eyeWorld + doorWorld + tableWorld) / 3f;
            roomCenter.y = eyeWorld.y + 0.90f;

            _cabinFillLight = CreateHDRPPointLight(
                _cutsceneLightsRoot.transform,
                "Ambush_CabinInteriorFill",
                roomCenter,
                new Color(0.96f, 0.82f, 0.64f),
                range: 18f,
                candela: 62000f * cabinCutsceneLightMultiplier
            );

            Vector3 doorToCenter = (roomCenter - doorWorld).normalized;
            Vector3 moonDoorPos = doorWorld + Vector3.up * 0.45f - doorToCenter * 0.55f;
            _openDoorMoonLight = CreateHDRPPointLight(
                _cutsceneLightsRoot.transform,
                "Ambush_OpenDoorMoonlight",
                moonDoorPos,
                new Color(0.62f, 0.82f, 1.0f),
                range: 20f,
                candela: 18000f * cabinCutsceneLightMultiplier
            );

            _bedRimLight = CreateHDRPPointLight(
                _cutsceneLightsRoot.transform,
                "Ambush_BedMoonRim",
                eyeWorld + Vector3.up * 0.65f,
                new Color(0.76f, 0.84f, 0.98f),
                range: 14f,
                candela: 28000f * cabinCutsceneLightMultiplier
            );

            Vector3 priestFront = GetPriestFaceWorldPos(tableWorld) + (eyeWorld - tableWorld).normalized * 0.95f;
            _priestKeyLight = CreateHDRPPointLight(
                _cutsceneLightsRoot.transform,
                "Ambush_PriestHorrorKey",
                priestFront,
                new Color(0.80f, 0.90f, 1.0f),
                range: 12f,
                candela: 55000f * cabinCutsceneLightMultiplier
            );
        }

        private void UpdateCutsceneLightsFrame(float t)
        {
            float mult = Mathf.Max(0.1f, cabinCutsceneLightMultiplier);

            if (_cabinFillLight != null)
            {
                float candleFlicker = 0.94f + 0.06f * Mathf.Sin(t * 11.3f) + 0.03f * Mathf.Cos(t * 23.7f);
                _cabinFillLight.intensity = 62000f * candleFlicker * mult;
            }

            if (_openDoorMoonLight != null)
            {
                float doorOpenLight = SmootherStep(Mathf.Clamp01((t - 0.60f) / 1.25f));
                _openDoorMoonLight.intensity = Mathf.Lerp(18000f, 88000f, doorOpenLight) * mult;
            }

            if (_priestKeyLight != null && ambushPriestRoot != null && ambushPriestRoot.activeInHierarchy)
            {
                float reveal = SmootherStep(Mathf.Clamp01((t - 5.65f) / 0.55f));
                float pulse = 0.93f + 0.07f * Mathf.Sin(t * 19f);
                _priestKeyLight.intensity = Mathf.Lerp(55000f, 98000f, reveal) * pulse * mult;

                Vector3 headPos = _priestHeadBone != null
                    ? _priestHeadBone.position
                    : ambushPriestRoot.transform.position + Vector3.up * 1.72f;
                _priestKeyLight.transform.position = headPos + ambushPriestRoot.transform.forward * 0.85f - Vector3.up * 0.12f;
            }
        }

        private void CleanupCutsceneLights()
        {
            if (_cutsceneLightsRoot != null)
            {
                Destroy(_cutsceneLightsRoot);
                _cutsceneLightsRoot = null;
            }
            _cabinFillLight = null;
            _openDoorMoonLight = null;
            _bedRimLight = null;
            _priestKeyLight = null;
        }

        private static Light CreateHDRPPointLight(Transform parent, string name, Vector3 worldPos, Color color, float range, float candela)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            go.AddComponent<HDAdditionalLightData>();
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
            return l;
        }

        private void UpdateAmbushPriestFrame(float t, Vector3 camPos, Vector3 lungeTarget, float hitTime)
        {
            if (ambushPriestRoot == null || !ambushPriestRoot.activeInHierarchy) return;

            Vector3 toCam = Vector3.ProjectOnPlane(camPos - ambushPriestRoot.transform.position, Vector3.up);
            if (toCam.sqrMagnitude > 0.01f)
            {
                ambushPriestRoot.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }

            if (ambushPriestFaceLight != null)
            {
                float revealGlow = SmootherStep(Mathf.Clamp01((t - 5.75f) / 0.55f));
                float flicker = 0.90f + 0.10f * Mathf.Sin(t * 23f);
                ambushPriestFaceLight.lightUnit = LightUnit.Candela;
                ambushPriestFaceLight.intensity = Mathf.Lerp(42000f, 82000f, revealGlow) * flicker * Mathf.Max(0.1f, cabinCutsceneLightMultiplier);
            }

            if (t >= 6.85f)
            {
                float u = Mathf.Clamp01((t - 6.85f) / Mathf.Max(0.15f, hitTime - 6.85f));
                float surge = u * u * (2.2f - 1.2f * u);
                ambushPriestRoot.transform.position = Vector3.Lerp(_priestStartPos, lungeTarget, Mathf.Clamp01(surge));
                _armStrikeProgress = u;
            }
            else
            {
                _armStrikeProgress = -1f;
            }
        }

        private void LateUpdate()
        {
            if (!_playing || ambushPriestRoot == null || !ambushPriestRoot.activeInHierarchy) return;

            if (ambushPriestFaceLight != null && _priestHeadBone != null)
            {
                ambushPriestFaceLight.transform.position = _priestHeadBone.position + ambushPriestRoot.transform.forward * 0.42f + Vector3.up * 0.04f;
            }

            if (_armStrikeProgress >= 0f && _priestRightUpperArm != null)
            {
                float u = _armStrikeProgress;
                float swingPitch = u < 0.48f
                    ? Mathf.Lerp(0f, -118f, SmoothStep(u / 0.48f))
                    : Mathf.Lerp(-118f, -32f, SmoothStep((u - 0.48f) / 0.52f));
                float swingYaw = u < 0.48f ? -24f : Mathf.Lerp(-24f, 48f, (u - 0.48f) / 0.52f);
                _priestRightUpperArm.localRotation = _priestArmRestLocal * Quaternion.Euler(swingPitch, swingYaw, 0f);
            }
        }

        private Vector3 GetPriestFaceWorldPos(Vector3 fallbackTableWorld)
        {
            if (_priestHeadBone != null) return _priestHeadBone.position + Vector3.up * 0.05f;
            if (ambushPriestRoot != null) return ambushPriestRoot.transform.position + Vector3.up * 1.78f;
            return fallbackTableWorld + Vector3.up * 1.1f;
        }

        private void CacheReferences()
        {
            _fpCtrl = FindFirstObjectByType<FirstPersonController>();
            if (_fpCtrl != null)
            {
                GameObject p = _fpCtrl.gameObject;
                _bodyView = p.GetComponent<FirstPersonBodyView>();
                _handsView = p.GetComponent<FirstPersonHandsView>();
                _axeCtrl = p.GetComponent<FirstPersonAxeController>();
                _torchCtrl = p.GetComponent<FirstPersonTorchController>();
                _ledgeClimb = p.GetComponent<FirstPersonLedgeClimb>();
                _interactor = p.GetComponent<PlayerInteractor>();
                _playerCamera = _fpCtrl.playerCamera != null ? _fpCtrl.playerCamera : p.GetComponentInChildren<Camera>();
                _cameraPivot = _fpCtrl.cameraPivot != null
                    ? _fpCtrl.cameraPivot
                    : (_playerCamera != null ? _playerCamera.transform.parent : null);
            }

            if (sleepBed == null) sleepBed = FindFirstObjectByType<SleepBedInteractable>();
            if (cabinDoor == null) cabinDoor = FindFirstObjectByType<InteractableDoor>();
        }

        private void FreezePlayerControls()
        {
            if (_fpCtrl != null) _fpCtrl.enabled = false;
            if (_bodyView != null)
            {
                _bodyView.SetThirdPersonPreview(false);
                _bodyView.suppressBodyOffsetUpdates = true;
            }
            if (_handsView != null) _handsView.ClearWorldHandTargets();
            if (_axeCtrl != null) { _wasAxeEnabled = _axeCtrl.enabled; _axeCtrl.enabled = false; }
            if (_torchCtrl != null) { _wasTorchEnabled = _torchCtrl.enabled; _torchCtrl.enabled = false; }
            if (_ledgeClimb != null) { _wasLedgeEnabled = _ledgeClimb.enabled; _ledgeClimb.enabled = false; }
            if (_interactor != null) { _wasInteractorEnabled = _interactor.enabled; _interactor.enabled = false; }

            if (_cameraPivot != null)
            {
                _savedPivotLocalPos = _cameraPivot.localPosition;
                _savedPivotLocalRot = _cameraPivot.localRotation;
            }
            if (_playerCamera != null)
            {
                _savedFov = _fpCtrl != null && _fpCtrl.baseFov > 20f ? _fpCtrl.baseFov : _playerCamera.fieldOfView;
            }

            HidePlayerRenderers();
        }

        private void HidePlayerRenderers()
        {
            RestoreHiddenPlayerRenderers();
            if (_fpCtrl == null) return;

            Renderer[] rends = _fpCtrl.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] != null && rends[i].enabled)
                {
                    rends[i].enabled = false;
                    _hiddenPlayerRenderers.Add(rends[i]);
                }
            }
        }

        private void RestoreHiddenPlayerRenderers()
        {
            for (int i = 0; i < _hiddenPlayerRenderers.Count; i++)
            {
                if (_hiddenPlayerRenderers[i] != null)
                {
                    _hiddenPlayerRenderers[i].enabled = true;
                }
            }
            _hiddenPlayerRenderers.Clear();
        }

        private void RestoreCameraPivotDefaults()
        {
            if (_cameraPivot != null)
            {
                float eyeH = _fpCtrl != null ? _fpCtrl.standingEyeHeight : 1.73f;
                float eyeFwd = _fpCtrl != null ? _fpCtrl.eyeForwardOffset : 0.09f;
                _cameraPivot.localPosition = new Vector3(0f, eyeH, eyeFwd);
                _cameraPivot.localRotation = Quaternion.identity;
            }
            if (_playerCamera != null)
            {
                _playerCamera.fieldOfView = _savedFov;
                _playerCamera.transform.localPosition = Vector3.zero;
                _playerCamera.transform.localRotation = Quaternion.identity;
            }
        }

        private void RestorePlayerControls()
        {
            RestoreHiddenPlayerRenderers();
            if (_bodyView != null) _bodyView.suppressBodyOffsetUpdates = false;
            if (_fpCtrl != null) _fpCtrl.enabled = true;
            if (_axeCtrl != null) _axeCtrl.enabled = _wasAxeEnabled;
            if (_torchCtrl != null) _torchCtrl.enabled = _wasTorchEnabled;
            if (_ledgeClimb != null) _ledgeClimb.enabled = _wasLedgeEnabled;
            if (_interactor != null) _interactor.enabled = _wasInteractorEnabled;
        }

        private Vector3 ResolveDoorLookWorld(Vector3 fallbackOrigin)
        {
            if (doorLookTarget != null) return doorLookTarget.position;
            if (cabinDoor != null) return cabinDoor.GetInteractionCenter() + Vector3.up * 0.15f;
            return fallbackOrigin + Vector3.forward * 3.5f;
        }

        private Vector3 ResolveTableLookWorld(Vector3 fallbackOrigin)
        {
            if (tableLookTarget != null) return tableLookTarget.position;
            if (ambushPriestRoot != null) return ambushPriestRoot.transform.position + Vector3.up * 1.45f;
            return fallbackOrigin + Vector3.left * 3.0f;
        }

        private void BuildRuntimeOverlayUI()
        {
            CleanupRuntimeOverlay();
            CleanupCutsceneLights();
            RestoreHiddenPlayerRenderers();

            _uiCanvasRoot = new GameObject("CabinAmbush_FullScreenOverlay");
            Canvas canvas = _uiCanvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 160;

            CanvasScaler scaler = _uiCanvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _upperEyelidTex = BuildSoftEyelidTexture(topOpaque: true);
            _lowerEyelidTex = BuildSoftEyelidTexture(topOpaque: false);

            _upperEyelidImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "UpperEyelid", _upperEyelidTex, Color.white);
            _lowerEyelidImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "LowerEyelid", _lowerEyelidTex, Color.white);

            // Brief crimson hit impact flash
            _impactFlashImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "HitImpactFlash", null, new Color(0.75f, 0.04f, 0.04f, 0f));
            _impactFlashImg.enabled = false;

            // Pure black full-screen blackout veil
            _fullBlackImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "BlackoutVeil", null, Color.black);

            // Borderless Bold Yellow Times New Roman Subtitle
            GameObject subGo = new GameObject("Ambush_Subtitle");
            subGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform subRect = subGo.AddComponent<RectTransform>();
            subRect.anchorMin = new Vector2(0.08f, 0.055f);
            subRect.anchorMax = new Vector2(0.92f, 0.165f);
            subRect.offsetMin = Vector2.zero;
            subRect.offsetMax = Vector2.zero;

            _subtitleGroup = subGo.AddComponent<CanvasGroup>();
            _subtitleGroup.alpha = 0f;
            _subtitleGroup.blocksRaycasts = false;

            _subtitleText = subGo.AddComponent<Text>();
            _subtitleText.font = ResolveTimesNewRomanBoldFont();
            _subtitleText.fontSize = subtitleFontSize;
            _subtitleText.fontStyle = subtitleFontStyle;
            _subtitleText.color = subtitleColor;
            _subtitleText.alignment = TextAnchor.MiddleCenter;
            _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitleText.raycastTarget = false;
            _subtitleText.text = string.Empty;
        }

        private IEnumerator PlayFullScreenBlackoutVideoRoutine(VideoClip clip)
        {
            if (_uiCanvasRoot == null || clip == null) yield break;

            int w = clip.width > 0 ? (int)clip.width : 1920;
            int h = clip.height > 0 ? (int)clip.height : 1080;
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 0)
            {
                sRGB = true,
                useMipMap = true,
                autoGenerateMips = false,
                msaaSamples = 1
            };
            _videoRT = new RenderTexture(desc)
            {
                name = "BlackScreenVideo_RT_HD",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
                mipMapBias = -0.35f
            };
            _videoRT.Create();
            RenderTexture prevRT = RenderTexture.active;
            RenderTexture.active = _videoRT;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = prevRT;
            _videoRT.GenerateMips();

            _videoRawImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "BlackScreenVideo_RawImage", _videoRT, Color.white);
            AspectRatioFitter fitter = _videoRawImg.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = w / (float)h;

            GameObject vpGo = new GameObject("BlackScreenVideo_Player");
            vpGo.transform.SetParent(_uiCanvasRoot.transform, false);
            AudioSource vpAudio = vpGo.AddComponent<AudioSource>();
            vpAudio.spatialBlend = 0f;
            vpAudio.playOnAwake = false;

            _videoPlayer = vpGo.AddComponent<VideoPlayer>();
            _videoPlayer.clip = clip;
            _videoPlayer.isLooping = false;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _videoRT;
            _videoPlayer.aspectRatio = VideoAspectRatio.Stretch;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _videoPlayer.SetTargetAudioSource(0, vpAudio);
            _videoPlayer.Prepare();

            Canvas.WillRenderCanvases genMips = () =>
            {
                if (_videoRT != null && _videoRT.IsCreated() && _videoPlayer != null && _videoPlayer.isPlaying && _videoPlayer.frame >= 0)
                {
                    _videoRT.GenerateMips();
                }
            };
            Canvas.willRenderCanvases += genMips;

            try
            {
                float waitPrep = 0f;
                while (!_videoPlayer.isPrepared && waitPrep < 3.0f)
                {
                    waitPrep += Time.deltaTime;
                    yield return null;
                }

                if (_videoPlayer.isPrepared)
                {
                    if (_videoPlayer.width > 0 && _videoPlayer.height > 0)
                    {
                        fitter.aspectRatio = _videoPlayer.width / (float)_videoPlayer.height;
                    }
                    _videoPlayer.Play();
                    float dur = (float)clip.length;
                    float elapsed = 0f;
                    while (LastSignal.UI.PauseMenuController.IsPaused || _videoPlayer.isPlaying || elapsed < Mathf.Min(dur, 0.5f))
                    {
                        if (LastSignal.UI.PauseMenuController.IsPaused)
                        {
                            yield return null;
                            continue;
                        }
                        elapsed += Time.deltaTime;
                        if (elapsed > dur + 1.0f) break;
                        yield return null;
                    }
                }
            }
            finally
            {
                Canvas.willRenderCanvases -= genMips;
            }

            if (_videoRawImg != null) _videoRawImg.enabled = false;
        }

        private void SetBlackVeil(float alpha)
        {
            if (_fullBlackImg == null) return;
            float a = Mathf.Clamp01(alpha);
            _fullBlackImg.color = new Color(0f, 0f, 0f, a);
            _fullBlackImg.enabled = a > 0.004f;
        }

        private void SetEyelids(float openAmount)
        {
            float spread = Mathf.Lerp(0.46f, 1.38f, Mathf.Clamp01(openAmount));
            float lidAlpha = openAmount >= 0.995f ? 0f : Mathf.Clamp01(1.35f - openAmount * 0.9f);

            if (_upperEyelidImg != null)
            {
                RectTransform ur = _upperEyelidImg.rectTransform;
                ur.anchorMin = new Vector2(0f, spread);
                ur.anchorMax = new Vector2(1f, spread + 0.85f);
                ur.offsetMin = Vector2.zero;
                ur.offsetMax = Vector2.zero;
                _upperEyelidImg.color = new Color(1f, 1f, 1f, lidAlpha);
                _upperEyelidImg.enabled = lidAlpha > 0.004f;
            }

            if (_lowerEyelidImg != null)
            {
                RectTransform lr = _lowerEyelidImg.rectTransform;
                float lowTop = 1f - spread;
                lr.anchorMin = new Vector2(0f, lowTop - 0.85f);
                lr.anchorMax = new Vector2(1f, lowTop);
                lr.offsetMin = Vector2.zero;
                lr.offsetMax = Vector2.zero;
                _lowerEyelidImg.color = new Color(1f, 1f, 1f, lidAlpha);
                _lowerEyelidImg.enabled = lidAlpha > 0.004f;
            }
        }

        private void UpdateSubtitles(float t)
        {
            if (_subtitleText == null || _subtitleGroup == null || subtitles == null) return;
            string active = string.Empty;
            float alpha = 0f;

            for (int i = 0; i < subtitles.Count; i++)
            {
                SubtitleCue c = subtitles[i];
                if (t >= c.startTime && t <= c.endTime && !string.IsNullOrWhiteSpace(c.text))
                {
                    active = c.text;
                    float fin = Mathf.Clamp01((t - c.startTime) / 0.25f);
                    float fout = Mathf.Clamp01((c.endTime - t) / 0.28f);
                    alpha = SmoothStep(Mathf.Min(fin, fout));
                    break;
                }
            }

            _subtitleText.text = active;
            _subtitleText.color = subtitleColor;
            _subtitleGroup.alpha = alpha;
        }

        private Font ResolveTimesNewRomanBoldFont()
        {
            if (subtitleFont != null) return subtitleFont;
            return Font.CreateDynamicFontFromOSFont("Times New Roman Bold", Mathf.Max(28, subtitleFontSize))
                ?? Font.CreateDynamicFontFromOSFont("Times New Roman", Mathf.Max(28, subtitleFontSize))
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void CleanupRuntimeOverlay()
        {
            if (_videoPlayer != null) { _videoPlayer.Stop(); _videoPlayer = null; }
            if (_videoRT != null) { _videoRT.Release(); Destroy(_videoRT); _videoRT = null; }
            if (_uiCanvasRoot != null) { Destroy(_uiCanvasRoot); _uiCanvasRoot = null; }
            if (_upperEyelidTex != null) { Destroy(_upperEyelidTex); _upperEyelidTex = null; }
            if (_lowerEyelidTex != null) { Destroy(_lowerEyelidTex); _lowerEyelidTex = null; }
            _fullBlackImg = null;
            _impactFlashImg = null;
            _upperEyelidImg = null;
            _lowerEyelidImg = null;
            _videoRawImg = null;
            _subtitleText = null;
            _subtitleGroup = null;
        }

        private static RawImage CreateOverlayRawImage(Transform parent, string name, Texture tex, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform r = go.AddComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            RawImage img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Texture2D BuildSoftEyelidTexture(bool topOpaque)
        {
            const int h = 128;
            Texture2D tex = new Texture2D(4, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[4 * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float edge = topOpaque ? v : (1f - v);
                float a = SmootherStep(Mathf.Clamp01(edge / 0.58f));
                Color c = new Color(0f, 0f, 0f, a);
                for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private void PlaySfx(AudioClip clip, float scale)
        {
            if (_sfxAudio != null && clip != null)
            {
                _sfxAudio.PlayOneShot(clip, Mathf.Clamp01(sfxVolume * scale));
            }
        }

        private static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float SmootherStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * x * (x * (x * 6f - 15f) + 10f);
        }

        private static AudioClip BuildDoorCreakBangClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.45f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float latch = Mathf.Sin(2f * Mathf.PI * 1100f * t) * Mathf.Exp(-t * 55f) * 0.45f
                            + Mathf.Sin(2f * Mathf.PI * 165f * t) * Mathf.Exp(-t * 28f) * 0.45f;
                float creakEnv = t > 0.14f && t < 1.15f ? Mathf.Sin((t - 0.14f) / 1.01f * Mathf.PI) : 0f;
                float creakFreq = 260f + Mathf.Sin(t * 17f) * 45f + t * 140f;
                float creak = (Mathf.Sin(2f * Mathf.PI * creakFreq * t) * 0.22f
                             + Mathf.Sin(2f * Mathf.PI * (creakFreq * 2.13f) * t) * 0.14f) * creakEnv;
                float bang = t > 1.02f
                    ? (Mathf.Sin(2f * Mathf.PI * 78f * (t - 1.02f)) * 0.65f
                     + (Mathf.PerlinNoise(t * 380f, 2.2f) - 0.5f) * 0.55f) * Mathf.Exp(-(t - 1.02f) * 14f)
                    : 0f;
                data[i] = Mathf.Clamp(latch + creak + bang, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_DoorCreakBang", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildStartledGaspClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.48f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float breath = (Mathf.PerlinNoise(t * 780f, 3.3f) - 0.5f) * 0.55f;
                data[i] = Mathf.Clamp(breath * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_StartledGasp", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildNightDraftClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 2.2f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float wind = (Mathf.PerlinNoise(t * 220f, 5.4f) - 0.5f) * 0.34f
                           + Mathf.Sin(2f * Mathf.PI * (140f + Mathf.Sin(t * 2.2f) * 28f) * t) * 0.08f;
                data[i] = Mathf.Clamp(wind * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_NightWind", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHorrorStingerClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.65f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float attack = Mathf.Clamp01(t / 0.015f);
                float subBoom = Mathf.Sin(2f * Mathf.PI * (64f - t * 14f) * t) * Mathf.Exp(-t * 2.4f) * 0.58f;
                float dissonant = (Mathf.Sin(2f * Mathf.PI * 587f * t) * 0.22f
                                 + Mathf.Sin(2f * Mathf.PI * 622f * t) * 0.22f
                                 + Mathf.Sin(2f * Mathf.PI * 831f * t) * 0.16f
                                 + Mathf.Sin(2f * Mathf.PI * 1175f * t) * 0.12f) * Mathf.Exp(-t * 1.8f);
                float metallic = (Mathf.PerlinNoise(t * 2600f, 1.9f) - 0.5f) * Mathf.Exp(-t * 5.2f) * 0.30f;
                data[i] = Mathf.Clamp((subBoom + dissonant + metallic) * attack, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_HorrorStinger", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildLungeWhooshClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.72f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float rush = (Mathf.PerlinNoise(t * (380f + u * 900f), 7.2f) - 0.5f) * 0.58f;
                float growl = Mathf.Sin(2f * Mathf.PI * (95f + u * 65f) * t) * 0.32f;
                data[i] = Mathf.Clamp((rush + growl) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_PriestLunge", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBrutalHitImpactClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.10f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float slam = Mathf.Sin(2f * Mathf.PI * (92f - t * 48f) * t) * Mathf.Exp(-t * 8.5f) * 0.85f;
                float crack = (Mathf.PerlinNoise(t * 3200f, 4.1f) - 0.5f) * Mathf.Exp(-t * 28f) * 0.90f;
                float ring = Mathf.Sin(2f * Mathf.PI * 2400f * t) * Mathf.Exp(-t * 2.2f) * 0.14f;
                data[i] = Mathf.Clamp(slam + crack + ring, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_BrutalHitImpact", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPrisonDragClangClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.65f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float drag = t < 0.85f
                    ? (Mathf.PerlinNoise(t * 320f, 6.4f) - 0.5f) * 0.28f * Mathf.Sin(t / 0.85f * Mathf.PI)
                    : 0f;
                float clang = t >= 0.72f
                    ? (Mathf.Sin(2f * Mathf.PI * 138f * (t - 0.72f)) * 0.45f
                     + Mathf.Sin(2f * Mathf.PI * 295f * (t - 0.72f)) * 0.30f
                     + Mathf.Sin(2f * Mathf.PI * 612f * (t - 0.72f)) * 0.16f) * Mathf.Exp(-(t - 0.72f) * 3.4f)
                    : 0f;
                data[i] = Mathf.Clamp(drag + clang, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Ambush_PrisonDragClang", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
