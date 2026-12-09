using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.Objectives;
using LastSignal.UI;
using LastSignal.World;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastSignal.Player
{
    [DefaultExecutionOrder(10)]
    public class IntroWakeCutsceneController : MonoBehaviour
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

        public static IntroWakeCutsceneController Instance { get; private set; }
        public static bool IsPlayingIntroCutscene { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            IsPlayingIntroCutscene = false;
        }

        [Header("Opening Videos (Plays After Start Game, Before Beach Wake-Up!)")]
        public VideoClip introPlaneVideoClip;
        public VideoClip planeCrashVideoClip;
        [Range(0f, 1.5f)] public float introPlaneVideoVolume = 1.0f;
        public bool allowSkipPlaneVideo = false;

        [Header("Playback")]
        public bool playOnGameStart = true;
        public float totalDuration = 11.4f;
        public bool allowSkipWithEscape = false;

        [Header("Subtitles (Times New Roman Bold, Yellow, Borderless)")]
        public Font subtitleFont;
        public int subtitleFontSize = 38;
        public FontStyle subtitleFontStyle = FontStyle.Bold;
        public Color subtitleColor = new Color(1.0f, 0.86f, 0.16f, 1f);
        public List<SubtitleCue> subtitles = new List<SubtitleCue>
        {
            new SubtitleCue
            {
                startTime = 2.1f,
                endTime = 5.3f,
                text = "Aahh... where am I?"
            },
            new SubtitleCue
            {
                startTime = 6.1f,
                endTime = 9.7f,
                text = "The plane... we went down. I need to get up and find shelter."
            }
        };

        [Header("Voiceover Audio (Drag Your Voiceover Clip Here!)")]
        public AudioClip voiceOverClip;
        public float voiceOverStartDelay = 2.0f;
        [Range(0f, 1.5f)] public float voiceOverVolume = 1.0f;
        [Range(0f, 1f)] public float sfxVolume = 0.80f;

        [Header("Events")]
        public UnityEvent onCutsceneStarted;
        public UnityEvent onCutsceneFinished;

        // Cached player components
        private FirstPersonController _fpController;
        private FirstPersonBodyView _bodyView;
        private FirstPersonHandsView _handsView;
        private FirstPersonAxeController _axeController;
        private FirstPersonTorchController _torchController;
        private FirstPersonLedgeClimb _ledgeClimb;
        private PlayerInteractor _interactor;
        private Transform _cameraPivot;
        private Camera _playerCamera;
        private Transform _modelRoot;

        // Saved component enabled states
        private bool _wasAxeEnabled;
        private bool _wasTorchEnabled;
        private bool _wasLedgeEnabled;
        private bool _wasInteractorEnabled;

        // Spatial anchors captured at cutscene start
        private Vector3 _basePos;
        private float _baseYaw;
        private float _standingEyeHeight = 1.73f;
        private float _baseFov = 68f;
        private Vector3 _baseModelLocalPos;
        private Vector3 _rightHandGroundPos;
        private Vector3 _leftHandGroundPos;

        // Runtime state
        private bool _playing;
        private bool _playingPlaneVideo;
        private float _elapsed;
        private Coroutine _planeVideoRoutine;
        private RenderTexture _planeVideoRT;
        private RawImage _planeVideoRawImg;
        private VideoPlayer _planeVideoPlayer;
        private Canvas.WillRenderCanvases _planeVideoMipCallback;
        private readonly List<(AudioSource source, bool wasMuted)> _mutedSceneAudio = new List<(AudioSource, bool)>();
        private bool _playedMainVoiceOver;
        private readonly HashSet<int> _playedCueVoiceIndices = new HashSet<int>();
        private bool _playedBreath;
        private bool _playedRightHandSand;
        private bool _playedLeftHandSand;
        private bool _playedStandEffort;
        private bool _playedSettleBreath;

        private GameObject _uiCanvasRoot;
        private RawImage _upperEyelidImg;
        private RawImage _lowerEyelidImg;
        private RawImage _fullBlackImg;
        private Text _subtitleText;
        private CanvasGroup _subtitleGroup;
        private Texture2D _upperEyelidTex;
        private Texture2D _lowerEyelidTex;

        // Procedural & voiceover audio
        private AudioSource _audio;
        private AudioSource _voiceAudio;
        private AudioClip _ringingClip;
        private AudioClip _wakeupGaspClip;
        private AudioClip _sandPlantClip;
        private AudioClip _standRustleClip;
        private AudioClip _settleBreathClip;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            CachePlayerComponents();

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.playOnAwake = false;

            _voiceAudio = gameObject.AddComponent<AudioSource>();
            _voiceAudio.spatialBlend = 0f;
            _voiceAudio.playOnAwake = false;
            _voiceAudio.loop = false;

            _ringingClip = BuildPostCrashRingingClip();
            _wakeupGaspClip = BuildWakeupGaspClip();
            _sandPlantClip = BuildSandHandPlantClip();
            _standRustleClip = BuildStandUpRustleClip();
            _settleBreathClip = BuildSettleBreathClip();

            if (ShouldAutoPlayCutscene())
            {
                IsPlayingIntroCutscene = true;
            }
        }

        private void Start()
        {
            if (ShouldAutoPlayCutscene())
            {
                BeginCutscene();
            }
            else
            {
                IsPlayingIntroCutscene = false;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsPlayingIntroCutscene = false;
            }
            CleanupPlaneVideoAndAudio();
            CleanupRuntimeOverlay();
            if (_ringingClip != null) Destroy(_ringingClip);
            if (_wakeupGaspClip != null) Destroy(_wakeupGaspClip);
            if (_sandPlantClip != null) Destroy(_sandPlantClip);
            if (_standRustleClip != null) Destroy(_standRustleClip);
            if (_settleBreathClip != null) Destroy(_settleBreathClip);
        }

        private bool ShouldAutoPlayCutscene()
        {
            if (!playOnGameStart) return false;
            PrisonWakeSequenceController prison = FindFirstObjectByType<PrisonWakeSequenceController>();
            if (prison != null && prison.startGameInPrison) return false;
            return true;
        }

        private void CachePlayerComponents()
        {
            _fpController = GetComponent<FirstPersonController>() ?? FindFirstObjectByType<FirstPersonController>();
            if (_fpController == null) return;

            GameObject pGo = _fpController.gameObject;
            _bodyView = pGo.GetComponent<FirstPersonBodyView>();
            _handsView = pGo.GetComponent<FirstPersonHandsView>();
            _axeController = pGo.GetComponent<FirstPersonAxeController>();
            _torchController = pGo.GetComponent<FirstPersonTorchController>();
            _ledgeClimb = pGo.GetComponent<FirstPersonLedgeClimb>();
            _interactor = pGo.GetComponent<PlayerInteractor>();

            _playerCamera = _fpController.playerCamera != null
                ? _fpController.playerCamera
                : pGo.GetComponentInChildren<Camera>();
            _cameraPivot = _fpController.cameraPivot != null
                ? _fpController.cameraPivot
                : (_playerCamera != null ? _playerCamera.transform.parent : null);
            _modelRoot = _bodyView != null && _bodyView.characterModelRoot != null
                ? _bodyView.characterModelRoot
                : (_fpController.characterAnimator != null ? _fpController.characterAnimator.transform : null);
        }

        public void BeginCutscene()
        {
            CachePlayerComponents();
            if (_fpController == null || _cameraPivot == null) return;

            if (_planeVideoRoutine != null)
            {
                StopCoroutine(_planeVideoRoutine);
                _planeVideoRoutine = null;
            }
            CleanupPlaneVideoAndAudio();

            IsPlayingIntroCutscene = true;
            _playing = false;
            _playingPlaneVideo = false;
            _elapsed = 0f;
            _playedMainVoiceOver = false;
            _playedCueVoiceIndices.Clear();
            _playedBreath = false;
            _playedRightHandSand = false;
            _playedLeftHandSand = false;
            _playedStandEffort = false;
            _playedSettleBreath = false;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            // Capture player's exact standing position & orientation
            _basePos = _fpController.transform.position;
            _baseYaw = _fpController.transform.eulerAngles.y;
            _standingEyeHeight = _fpController.standingEyeHeight > 0.5f ? _fpController.standingEyeHeight : 1.73f;
            _baseFov = _fpController.baseFov > 20f ? _fpController.baseFov : 68f;
            _baseModelLocalPos = _bodyView != null
                ? _bodyView.firstPersonModelOffset
                : (_modelRoot != null ? _modelRoot.localPosition : new Vector3(0f, 0f, -0.10f));

            Quaternion baseYawRot = Quaternion.Euler(0f, _baseYaw, 0f);
            Vector3 fwd = baseYawRot * Vector3.forward;
            Vector3 right = baseYawRot * Vector3.right;

            Vector3 rSpot = _basePos + fwd * 0.44f + right * 0.21f;
            Vector3 lSpot = _basePos + fwd * 0.40f - right * 0.22f;
            rSpot.y = SampleGroundHeight(rSpot, _basePos.y) + 0.042f;
            lSpot.y = SampleGroundHeight(lSpot, _basePos.y) + 0.042f;
            _rightHandGroundPos = rSpot;
            _leftHandGroundPos = lSpot;

            _fpController.enabled = false;
            if (_bodyView != null)
            {
                _bodyView.SetThirdPersonPreview(false);
                _bodyView.suppressBodyOffsetUpdates = true;
            }
            if (_axeController != null) { _wasAxeEnabled = _axeController.enabled; _axeController.enabled = false; }
            if (_torchController != null) { _wasTorchEnabled = _torchController.enabled; _torchController.enabled = false; }
            if (_ledgeClimb != null) { _wasLedgeEnabled = _ledgeClimb.enabled; _ledgeClimb.enabled = false; }
            if (_interactor != null) { _wasInteractorEnabled = _interactor.enabled; _interactor.enabled = false; }

            if (_fpController.characterAnimator != null)
            {
                _fpController.characterAnimator.SetFloat("Speed", 0f);
                _fpController.characterAnimator.SetBool("IsCrouching", false);
                _fpController.characterAnimator.SetBool("IsGrounded", true);
            }

            BuildRuntimeOverlayUI();
            if (_voiceAudio != null && _voiceAudio.isPlaying)
            {
                _voiceAudio.Stop();
            }

            EvaluateCutsceneFrame(0f);
            onCutsceneStarted?.Invoke();

            if (introPlaneVideoClip != null || planeCrashVideoClip != null)
            {
                _planeVideoRoutine = StartCoroutine(PlayOpeningVideosThenWakeRoutine());
            }
            else
            {
                StartBeachWakeSequence();
            }
        }

        private void StartBeachWakeSequence()
        {
            _playingPlaneVideo = false;
            _playing = true;
            _elapsed = 0f;

            if (_audio != null && _ringingClip != null)
            {
                _audio.PlayOneShot(_ringingClip, sfxVolume * 0.48f);
            }

            EvaluateCutsceneFrame(0f);
        }

        private IEnumerator PlayOpeningVideosThenWakeRoutine()
        {
            if (_uiCanvasRoot == null)
            {
                StartBeachWakeSequence();
                yield break;
            }

            _playingPlaneVideo = true;

            MuteSceneAudioForVideo();

            try
            {
                bool hasVideo1 = introPlaneVideoClip != null;
                bool hasVideo2 = planeCrashVideoClip != null;

                // VIDEO 1: Player inside the plane
                if (hasVideo1)
                {
                    yield return PlaySingleIntroVideoRoutine(
                        introPlaneVideoClip,
                        fadeInSec: 0.35f,
                        fadeOutSec: hasVideo2 ? 0.35f : 0.65f
                    );

                    if (hasVideo2)
                    {
                        yield return new WaitForSeconds(0.10f);
                    }
                }

                // VIDEO 2: Plane crash video
                if (hasVideo2)
                {
                    yield return PlaySingleIntroVideoRoutine(
                        planeCrashVideoClip,
                        fadeInSec: hasVideo1 ? 0.25f : 0.35f,
                        fadeOutSec: 0.65f
                    );
                }
            }
            finally
            {
                CleanupPlaneVideoAndAudio();
            }

            yield return new WaitForSeconds(0.25f);
            _planeVideoRoutine = null;
            StartBeachWakeSequence();
        }

        private IEnumerator PlaySingleIntroVideoRoutine(VideoClip clip, float fadeInSec, float fadeOutSec)
        {
            if (_uiCanvasRoot == null || clip == null) yield break;

            CleanupSinglePlaneVideoPlayerOnly();

            int w = clip.width > 0 ? (int)clip.width : 1920;
            int h = clip.height > 0 ? (int)clip.height : 1080;
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 0)
            {
                sRGB = true,
                useMipMap = true,
                autoGenerateMips = false,
                msaaSamples = 1
            };
            _planeVideoRT = new RenderTexture(desc)
            {
                name = "IntroPlaneVideo_RT_HD",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
                mipMapBias = -0.35f
            };
            _planeVideoRT.Create();
            RenderTexture prevRT = RenderTexture.active;
            RenderTexture.active = _planeVideoRT;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = prevRT;
            _planeVideoRT.GenerateMips();

            GameObject videoGo = new GameObject("IntroPlaneVideo_RawImage");
            videoGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform vRect = videoGo.AddComponent<RectTransform>();
            StretchFull(vRect);
            _planeVideoRawImg = videoGo.AddComponent<RawImage>();
            _planeVideoRawImg.texture = _planeVideoRT;
            _planeVideoRawImg.color = Color.black;
            _planeVideoRawImg.raycastTarget = false;

            AspectRatioFitter fitter = videoGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = w / (float)h;
            videoGo.transform.SetAsLastSibling();

            GameObject vpGo = new GameObject("IntroPlaneVideo_Player");
            vpGo.transform.SetParent(_uiCanvasRoot.transform, false);
            AudioSource vpAudio = vpGo.AddComponent<AudioSource>();
            vpAudio.spatialBlend = 0f;
            vpAudio.playOnAwake = false;
            vpAudio.volume = Mathf.Clamp(introPlaneVideoVolume, 0f, 1.5f);

            _planeVideoPlayer = vpGo.AddComponent<VideoPlayer>();
            _planeVideoPlayer.clip = clip;
            _planeVideoPlayer.isLooping = false;
            _planeVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _planeVideoPlayer.targetTexture = _planeVideoRT;
            _planeVideoPlayer.aspectRatio = VideoAspectRatio.Stretch;
            _planeVideoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _planeVideoPlayer.SetTargetAudioSource(0, vpAudio);
            _planeVideoPlayer.Prepare();

            _planeVideoMipCallback = () =>
            {
                if (_planeVideoRT != null && _planeVideoRT.IsCreated() &&
                    _planeVideoPlayer != null && _planeVideoPlayer.isPlaying && _planeVideoPlayer.frame >= 0)
                {
                    _planeVideoRT.GenerateMips();
                }
            };
            Canvas.willRenderCanvases += _planeVideoMipCallback;

            try
            {
                float waitPrep = 0f;
                while (!_planeVideoPlayer.isPrepared && waitPrep < 4.0f)
                {
                    waitPrep += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (_planeVideoPlayer.isPrepared)
                {
                    if (_planeVideoPlayer.width > 0 && _planeVideoPlayer.height > 0)
                    {
                        fitter.aspectRatio = _planeVideoPlayer.width / (float)_planeVideoPlayer.height;
                    }

                    _planeVideoPlayer.Play();
                    float dur = (float)clip.length;
                    float t = 0f;

                    while (PauseMenuController.IsPaused || _planeVideoPlayer.isPlaying || t < Mathf.Min(dur, 0.5f))
                    {
                        if (PauseMenuController.IsPaused)
                        {
                            yield return null;
                            continue;
                        }

                        t += Time.deltaTime;

                        float brightness = 1f;
                        if (fadeInSec > 0.01f && t < fadeInSec)
                        {
                            brightness = SmoothStep(Mathf.Clamp01(t / fadeInSec));
                        }
                        if (fadeOutSec > 0.01f && dur > fadeOutSec + 0.35f && t > dur - fadeOutSec)
                        {
                            float fadeOutU = Mathf.Clamp01((t - (dur - fadeOutSec)) / fadeOutSec);
                            brightness = Mathf.Min(brightness, 1f - SmoothStep(fadeOutU));
                        }
                        if (_planeVideoRawImg != null)
                        {
                            _planeVideoRawImg.color = Color.Lerp(Color.black, Color.white, brightness);
                        }

                        if (allowSkipPlaneVideo && t > 0.6f && Keyboard.current != null &&
                            (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                        {
                            break;
                        }

                        if (t > dur + 1.0f) break;
                        yield return null;
                    }
                }
            }
            finally
            {
                CleanupSinglePlaneVideoPlayerOnly();
            }
        }

        private void MuteSceneAudioForVideo()
        {
            RestoreMutedSceneAudio();
            AudioSource[] allSources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            for (int i = 0; i < allSources.Length; i++)
            {
                AudioSource src = allSources[i];
                if (src == null || src == _audio || src == _voiceAudio) continue;
                if (src.gameObject.name == "LastSignal_PauseMenu") continue;
                _mutedSceneAudio.Add((src, src.mute));
                src.mute = true;
            }
        }

        private void RestoreMutedSceneAudio()
        {
            for (int i = 0; i < _mutedSceneAudio.Count; i++)
            {
                if (_mutedSceneAudio[i].source != null)
                {
                    _mutedSceneAudio[i].source.mute = _mutedSceneAudio[i].wasMuted;
                }
            }
            _mutedSceneAudio.Clear();
        }

        private void CleanupSinglePlaneVideoPlayerOnly()
        {
            if (_planeVideoMipCallback != null)
            {
                Canvas.willRenderCanvases -= _planeVideoMipCallback;
                _planeVideoMipCallback = null;
            }
            if (_planeVideoPlayer != null)
            {
                _planeVideoPlayer.Stop();
                _planeVideoPlayer.targetTexture = null;
                Destroy(_planeVideoPlayer.gameObject);
                _planeVideoPlayer = null;
            }
            if (_planeVideoRawImg != null)
            {
                Destroy(_planeVideoRawImg.gameObject);
                _planeVideoRawImg = null;
            }
            if (_planeVideoRT != null)
            {
                _planeVideoRT.Release();
                Destroy(_planeVideoRT);
                _planeVideoRT = null;
            }
        }

        private void CleanupPlaneVideoAndAudio()
        {
            _playingPlaneVideo = false;
            CleanupSinglePlaneVideoPlayerOnly();
            RestoreMutedSceneAudio();
        }

        private void Update()
        {
            if (!_playing) return;

            if (allowSkipWithEscape && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                FinishCutscene();
                return;
            }

            _elapsed += Time.deltaTime;
            TriggerAudioCues(_elapsed);

            if (_elapsed >= totalDuration)
            {
                FinishCutscene();
            }
        }

        private void LateUpdate()
        {
            if (!_playing) return;
            EvaluateCutsceneFrame(_elapsed);
        }

        private void EvaluateCutsceneFrame(float t)
        {
            float eyelidOpen;
            if (t < 0.65f)
            {
                eyelidOpen = 0f;
            }
            else if (t < 2.25f)
            {
                // First groggy crack open
                eyelidOpen = Mathf.Lerp(0f, 0.44f, SmootherStep((t - 0.65f) / 1.60f));
            }
            else if (t < 2.85f)
            {
                // Heavy slow blink partially shut
                eyelidOpen = Mathf.Lerp(0.44f, 0.16f, SmoothStep((t - 2.25f) / 0.60f));
            }
            else if (t < 4.45f)
            {
                eyelidOpen = Mathf.Lerp(0.16f, 1.0f, SmootherStep((t - 2.85f) / 1.60f));
            }
            else if (t >= 6.00f && t < 6.42f)
            {
                // Subtle natural blink while bracing hands on ground
                float blinkU = (t - 6.00f) / 0.42f;
                eyelidOpen = 1f - Mathf.Sin(blinkU * Mathf.PI) * 0.28f;
            }
            else
            {
                eyelidOpen = 1f;
            }

            UpdateEyelidVisuals(eyelidOpen, t);

            float lyingY = 0.24f;
            float braceY = 0.48f;
            float kneelY = 1.02f;
            float eyeY;

            if (t < 4.20f)
            {
                // Lying on ground with soft labored chest breathing
                eyeY = lyingY + Mathf.Sin(t * 2.1f) * 0.008f;
            }
            else if (t < 6.20f)
            {
                float u = SmootherStep((t - 4.20f) / 2.00f);
                eyeY = Mathf.Lerp(lyingY, braceY, u);
            }
            else if (t < 7.85f)
            {
                // Pushing heavy weight upward off the sand toward one knee
                float u = SmootherStep((t - 6.20f) / 1.65f);
                eyeY = Mathf.Lerp(braceY, kneelY, u);
            }
            else if (t < 9.95f)
            {
                float u = SmootherStep((t - 7.85f) / 2.10f);
                float weightSway = -Mathf.Sin(u * Mathf.PI) * 0.025f;
                eyeY = Mathf.Lerp(kneelY, _standingEyeHeight, u) + weightSway;
            }
            else
            {
                // Standing upright, catching breath
                float settleU = SmoothStep((t - 9.95f) / 1.45f);
                float breath = Mathf.Sin(t * 2.4f) * 0.006f * (1f - settleU);
                eyeY = _standingEyeHeight + breath;
            }

            float rollDeg;
            if (t < 3.85f)
            {
                rollDeg = -56f + Mathf.Sin(t * 1.4f) * 1.8f;
            }
            else if (t < 6.20f)
            {
                rollDeg = Mathf.Lerp(-56f, -13f, SmootherStep((t - 3.85f) / 2.35f));
            }
            else if (t < 8.40f)
            {
                rollDeg = Mathf.Lerp(-13f, 4.5f, SmootherStep((t - 6.20f) / 2.20f));
            }
            else if (t < 10.10f)
            {
                rollDeg = Mathf.Lerp(4.5f, 0f, SmootherStep((t - 8.40f) / 1.70f));
            }
            else
            {
                rollDeg = 0f;
            }

            float pitchDeg;
            if (t < 3.45f)
            {
                pitchDeg = Mathf.Lerp(-8f, -4f, SmoothStep(t / 3.45f));
            }
            else if (t < 5.75f)
            {
                pitchDeg = Mathf.Lerp(-4f, 43f, SmootherStep((t - 3.45f) / 2.30f));
            }
            else if (t < 8.05f)
            {
                // Keep watching the ground & hands push away as torso rises
                pitchDeg = Mathf.Lerp(43f, 26f, SmootherStep((t - 5.75f) / 2.30f));
            }
            else if (t < 10.20f)
            {
                // Lift gaze smoothly up to horizon & smoking plane wreck
                pitchDeg = Mathf.Lerp(26f, 2f, SmootherStep((t - 8.05f) / 2.15f));
            }
            else
            {
                pitchDeg = Mathf.Lerp(2f, 0f, SmootherStep((t - 10.20f) / 1.20f));
            }

            float yawOffset;
            if (t < 3.60f)
            {
                yawOffset = Mathf.Lerp(-18f, -12f, SmoothStep(t / 3.60f));
            }
            else if (t < 6.30f)
            {
                yawOffset = Mathf.Lerp(-12f, 7f, SmootherStep((t - 3.60f) / 2.70f));
            }
            else if (t < 9.50f)
            {
                yawOffset = Mathf.Lerp(7f, -9f, SmootherStep((t - 6.30f) / 3.20f));
            }
            else
            {
                yawOffset = Mathf.Lerp(-9f, 0f, SmootherStep((t - 9.50f) / 1.90f));
            }

            if (_playerCamera != null)
            {
                float fovT = SmootherStep(Mathf.Clamp01((t - 1.2f) / 5.5f));
                _playerCamera.fieldOfView = Mathf.Lerp(_baseFov - 6.5f, _baseFov, fovT);
                _playerCamera.transform.localPosition = Vector3.zero;
                _playerCamera.transform.localRotation = Quaternion.identity;
            }

            // Apply smooth camera pivot position & orientation
            float eyeForward = _fpController != null ? _fpController.eyeForwardOffset : 0.09f;
            float sideShift = Mathf.Lerp(-0.08f, 0f, SmootherStep(Mathf.Clamp01((t - 4.0f) / 3.8f)));
            _cameraPivot.localPosition = new Vector3(sideShift, eyeY, eyeForward);
            _cameraPivot.localRotation = Quaternion.Euler(pitchDeg, yawOffset, rollDeg);

            if (_modelRoot != null)
            {
                float riseNorm = Mathf.Clamp01((eyeY - lyingY) / Mathf.Max(0.1f, _standingEyeHeight - lyingY));
                float bodyZ = Mathf.Lerp(-0.26f, _baseModelLocalPos.z, SmootherStep(riseNorm));
                _modelRoot.localPosition = new Vector3(_baseModelLocalPos.x, eyeY - _standingEyeHeight, bodyZ);
            }

            if (_handsView != null)
            {
                float rightW = ComputeHandWeight(t, reachStart: 4.10f, plantDone: 5.20f, liftStart: 8.15f, liftDone: 9.35f);
                float leftW  = ComputeHandWeight(t, reachStart: 4.55f, plantDone: 5.65f, liftStart: 8.00f, liftDone: 9.15f);

                if (rightW > 0.001f || leftW > 0.001f)
                {
                    Quaternion yawRot = Quaternion.Euler(0f, _baseYaw, 0f);
                    Vector3 fwd = yawRot * Vector3.forward;
                    Vector3 right = yawRot * Vector3.right;

                    float rHover = ComputeHandHoverArc(t, 4.10f, 5.20f, 8.15f, 9.35f);
                    float lHover = ComputeHandHoverArc(t, 4.55f, 5.65f, 8.00f, 9.15f);

                    Vector3 rWrist = _rightHandGroundPos + Vector3.up * rHover;
                    Vector3 lWrist = _leftHandGroundPos + Vector3.up * lHover;

                    Vector3 rFwd = (fwd - right * 0.22f).normalized;
                    Vector3 lFwd = (fwd + right * 0.22f).normalized;
                    Vector3 palmBackUp = Vector3.up;

                    Vector3 rElbow = rWrist + right * 0.34f - fwd * 0.24f + Vector3.up * 0.22f;
                    Vector3 lElbow = lWrist - right * 0.34f - fwd * 0.24f + Vector3.up * 0.22f;

                    _handsView.SetWorldHandTargets(
                        leftW, rightW,
                        lWrist, lFwd, palmBackUp, lElbow,
                        rWrist, rFwd, palmBackUp, rElbow,
                        fingerGripCurlDeg: 6f
                    );
                }
                else
                {
                    _handsView.ClearWorldHandTargets();
                }
            }

            UpdateSubtitles(t);
        }

        public void AbortCutsceneImmediate()
        {
            if (!_playing && !_playingPlaneVideo && !IsPlayingIntroCutscene) return;
            if (_planeVideoRoutine != null)
            {
                StopCoroutine(_planeVideoRoutine);
                _planeVideoRoutine = null;
            }
            CleanupPlaneVideoAndAudio();
            _playing = false;
            IsPlayingIntroCutscene = false;
            if (_handsView != null) _handsView.ClearWorldHandTargets();
            if (_modelRoot != null) _modelRoot.localPosition = _baseModelLocalPos;
            if (_bodyView != null) _bodyView.suppressBodyOffsetUpdates = false;
            if (_audio != null) _audio.Stop();
            if (_voiceAudio != null) _voiceAudio.Stop();
            CleanupRuntimeOverlay();
        }

        private void FinishCutscene()
        {
            if (!_playing) return;
            _playing = false;
            IsPlayingIntroCutscene = false;

            if (_handsView != null) _handsView.ClearWorldHandTargets();

            if (_modelRoot != null) _modelRoot.localPosition = _baseModelLocalPos;
            if (_cameraPivot != null)
            {
                float eyeFwd = _fpController != null ? _fpController.eyeForwardOffset : 0.09f;
                _cameraPivot.localPosition = new Vector3(0f, _standingEyeHeight, eyeFwd);
                _cameraPivot.localRotation = Quaternion.identity;
            }
            if (_playerCamera != null)
            {
                _playerCamera.fieldOfView = _baseFov;
                _playerCamera.transform.localPosition = Vector3.zero;
                _playerCamera.transform.localRotation = Quaternion.identity;
            }

            // Restore gameplay controls cleanly
            if (_bodyView != null) _bodyView.suppressBodyOffsetUpdates = false;
            if (_fpController != null)
            {
                _fpController.TeleportTo(_basePos, _baseYaw, 0f);
                _fpController.enabled = true;
            }
            if (_axeController != null) _axeController.enabled = _wasAxeEnabled;
            if (_torchController != null) _torchController.enabled = _wasTorchEnabled;
            if (_ledgeClimb != null) _ledgeClimb.enabled = _wasLedgeEnabled;
            if (_interactor != null) _interactor.enabled = _wasInteractorEnabled;

            CleanupRuntimeOverlay();

            if (ObjectiveManager.Instance != null && ObjectiveManager.Instance.objectives != null && ObjectiveManager.Instance.objectives.Count > 0)
            {
                ObjectiveManager.Instance.StartObjectiveAt(0);
            }

            onCutsceneFinished?.Invoke();
        }

        private void BuildRuntimeOverlayUI()
        {
            CleanupRuntimeOverlay();

            _uiCanvasRoot = new GameObject("IntroCutscene_FullScreenOverlay");
            Canvas canvas = _uiCanvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;

            CanvasScaler scaler = _uiCanvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _upperEyelidTex = BuildSoftEyelidTexture(topOpaque: true);
            _lowerEyelidTex = BuildSoftEyelidTexture(topOpaque: false);

            GameObject blackGo = new GameObject("WakeBlackVeil");
            blackGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform blackRect = blackGo.AddComponent<RectTransform>();
            StretchFull(blackRect);
            _fullBlackImg = blackGo.AddComponent<RawImage>();
            _fullBlackImg.color = Color.black;
            _fullBlackImg.raycastTarget = false;

            // Soft feathered Upper Eyelid
            GameObject upGo = new GameObject("UpperEyelid");
            upGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform upRect = upGo.AddComponent<RectTransform>();
            upRect.anchorMin = new Vector2(0f, 0.5f);
            upRect.anchorMax = new Vector2(1f, 1f);
            upRect.offsetMin = Vector2.zero;
            upRect.offsetMax = Vector2.zero;
            _upperEyelidImg = upGo.AddComponent<RawImage>();
            _upperEyelidImg.texture = _upperEyelidTex;
            _upperEyelidImg.color = Color.white;
            _upperEyelidImg.raycastTarget = false;

            // Soft feathered Lower Eyelid
            GameObject lowGo = new GameObject("LowerEyelid");
            lowGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform lowRect = lowGo.AddComponent<RectTransform>();
            lowRect.anchorMin = new Vector2(0f, 0f);
            lowRect.anchorMax = new Vector2(1f, 0.5f);
            lowRect.offsetMin = Vector2.zero;
            lowRect.offsetMax = Vector2.zero;
            _lowerEyelidImg = lowGo.AddComponent<RawImage>();
            _lowerEyelidImg.texture = _lowerEyelidTex;
            _lowerEyelidImg.color = Color.white;
            _lowerEyelidImg.raycastTarget = false;

            GameObject subGo = new GameObject("Cutscene_Subtitle");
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
            _subtitleText.font = ResolveTimesNewRomanFont();
            _subtitleText.fontSize = subtitleFontSize;
            _subtitleText.fontStyle = subtitleFontStyle;
            _subtitleText.color = subtitleColor;
            _subtitleText.alignment = TextAnchor.MiddleCenter;
            _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitleText.raycastTarget = false;
            _subtitleText.text = string.Empty;
        }

        private void UpdateEyelidVisuals(float openAmount, float t)
        {
            if (_fullBlackImg != null)
            {
                float veilAlpha = 1f - SmootherStep(Mathf.Clamp01((t - 0.55f) / 1.45f));
                _fullBlackImg.color = new Color(0f, 0f, 0f, veilAlpha);
                _fullBlackImg.enabled = veilAlpha > 0.004f;
            }

            float spread = Mathf.Lerp(0.46f, 1.38f, openAmount);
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

            string activeText = string.Empty;
            float alpha = 0f;

            for (int i = 0; i < subtitles.Count; i++)
            {
                SubtitleCue cue = subtitles[i];
                if (t >= cue.startTime && t <= cue.endTime && !string.IsNullOrWhiteSpace(cue.text))
                {
                    activeText = cue.text;
                    float fadeIn = Mathf.Clamp01((t - cue.startTime) / 0.42f);
                    float fadeOut = Mathf.Clamp01((cue.endTime - t) / 0.45f);
                    alpha = SmoothStep(Mathf.Min(fadeIn, fadeOut));
                    break;
                }
            }

            _subtitleText.text = activeText;
            _subtitleText.color = subtitleColor;
            _subtitleGroup.alpha = alpha;
        }

        private Font ResolveTimesNewRomanFont()
        {
            if (subtitleFont != null) return subtitleFont;
            Font osFont = Font.CreateDynamicFontFromOSFont("Times New Roman Bold", Mathf.Max(28, subtitleFontSize))
                       ?? Font.CreateDynamicFontFromOSFont("Times New Roman", Mathf.Max(28, subtitleFontSize));
            if (osFont != null) return osFont;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void CleanupRuntimeOverlay()
        {
            if (_uiCanvasRoot != null) { Destroy(_uiCanvasRoot); _uiCanvasRoot = null; }
            if (_upperEyelidTex != null) { Destroy(_upperEyelidTex); _upperEyelidTex = null; }
            if (_lowerEyelidTex != null) { Destroy(_lowerEyelidTex); _lowerEyelidTex = null; }
            _upperEyelidImg = null;
            _lowerEyelidImg = null;
            _fullBlackImg = null;
            _subtitleText = null;
            _subtitleGroup = null;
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
                // y = 0 is bottom of texture, y = h-1 is top of texture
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

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private void TriggerAudioCues(float t)
        {
            if (!_playedMainVoiceOver && voiceOverClip != null && _voiceAudio != null && t >= Mathf.Max(0f, voiceOverStartDelay))
            {
                _playedMainVoiceOver = true;
                _voiceAudio.PlayOneShot(voiceOverClip, voiceOverVolume);
            }

            bool hasAnyCustomVoice = voiceOverClip != null;
            if (subtitles != null && _voiceAudio != null)
            {
                for (int i = 0; i < subtitles.Count; i++)
                {
                    if (subtitles[i].voiceClip != null)
                    {
                        hasAnyCustomVoice = true;
                        if (!_playedCueVoiceIndices.Contains(i) && t >= subtitles[i].startTime)
                        {
                            _playedCueVoiceIndices.Add(i);
                            _voiceAudio.PlayOneShot(subtitles[i].voiceClip, voiceOverVolume);
                        }
                    }
                }
            }

            if (_audio == null) return;

            if (!_playedBreath && t >= 2.05f)
            {
                _playedBreath = true;
                float breathVol = hasAnyCustomVoice ? sfxVolume * 0.28f : sfxVolume * 0.72f;
                if (_wakeupGaspClip != null) _audio.PlayOneShot(_wakeupGaspClip, breathVol);
            }
            if (!_playedRightHandSand && t >= 5.10f)
            {
                _playedRightHandSand = true;
                if (_sandPlantClip != null) _audio.PlayOneShot(_sandPlantClip, sfxVolume * 0.85f);
            }
            if (!_playedLeftHandSand && t >= 5.58f)
            {
                _playedLeftHandSand = true;
                if (_sandPlantClip != null)
                {
                    _audio.pitch = 0.92f;
                    _audio.PlayOneShot(_sandPlantClip, sfxVolume * 0.68f);
                    _audio.pitch = 1f;
                }
            }
            if (!_playedStandEffort && t >= 6.85f)
            {
                _playedStandEffort = true;
                if (_standRustleClip != null) _audio.PlayOneShot(_standRustleClip, sfxVolume * 0.76f);
            }
            if (!_playedSettleBreath && t >= 9.60f)
            {
                _playedSettleBreath = true;
                if (_settleBreathClip != null) _audio.PlayOneShot(_settleBreathClip, sfxVolume * 0.62f);
            }
        }

        private float SampleGroundHeight(Vector3 worldXZ, float fallbackY)
        {
            Vector3 rayOrigin = new Vector3(worldXZ.x, fallbackY + 1.5f, worldXZ.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 4.5f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (_fpController != null && hits[i].collider.transform.IsChildOf(_fpController.transform)) continue;
                if (hits[i].point.y <= fallbackY + 0.55f && hits[i].point.y > bestY)
                {
                    bestY = hits[i].point.y;
                }
            }
            if (bestY > float.MinValue) return bestY;

            Terrain terrain = FindFirstObjectByType<Terrain>();
            if (terrain != null && terrain.terrainData != null)
            {
                return terrain.transform.position.y + terrain.SampleHeight(worldXZ);
            }
            return fallbackY;
        }

        private static float ComputeHandWeight(float t, float reachStart, float plantDone, float liftStart, float liftDone)
        {
            if (t < reachStart || t > liftDone) return 0f;
            if (t < plantDone) return SmootherStep((t - reachStart) / Mathf.Max(0.01f, plantDone - reachStart));
            if (t <= liftStart) return 1f;
            return 1f - SmootherStep((t - liftStart) / Mathf.Max(0.01f, liftDone - liftStart));
        }

        private static float ComputeHandHoverArc(float t, float reachStart, float plantDone, float liftStart, float liftDone)
        {
            if (t < plantDone)
            {
                float u = Mathf.Clamp01((t - reachStart) / Mathf.Max(0.01f, plantDone - reachStart));
                return Mathf.Lerp(0.14f, 0f, SmootherStep(u));
            }
            if (t > liftStart)
            {
                float u = Mathf.Clamp01((t - liftStart) / Mathf.Max(0.01f, liftDone - liftStart));
                return Mathf.Lerp(0f, 0.16f, SmootherStep(u));
            }
            return 0f;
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

        private static AudioClip BuildPostCrashRingingClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 3.8f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Clamp01(t / 0.35f) * Mathf.Pow(1f - u, 1.8f);
                float ring = Mathf.Sin(2f * Mathf.PI * 2850f * t) * 0.14f
                           + Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.06f;
                float rumble = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.18f * Mathf.Exp(-t * 0.9f);
                data[i] = Mathf.Clamp((ring + rumble) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Intro_PostCrashRing", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildWakeupGaspClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.85f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float breath = (Mathf.PerlinNoise(t * 420f, 1.1f) - 0.5f) * 0.36f
                             + (Mathf.PerlinNoise(t * 180f, 4.7f) - 0.5f) * 0.24f;
                float tone = Mathf.Sin(2f * Mathf.PI * (145f - u * 35f) * t) * 0.09f;
                data[i] = Mathf.Clamp((breath + tone) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Intro_WakeupBreath", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildSandHandPlantClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.32f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float thud = Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 24f) * 0.42f;
                float grit = (Mathf.PerlinNoise(t * 1450f, 2.8f) - 0.5f) * Mathf.Exp(-t * 15f) * 0.55f;
                float brush = (Mathf.PerlinNoise(t * 640f, 6.2f) - 0.5f) * Mathf.Exp(-t * 11f) * 0.30f;
                data[i] = Mathf.Clamp(thud + grit + brush, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Intro_SandHandPlant", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildStandUpRustleClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.15f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float cloth = (Mathf.PerlinNoise(t * 520f, 3.5f) - 0.5f) * 0.34f;
                float gravel = (Mathf.PerlinNoise(t * 1280f, 8.1f) - 0.5f) * 0.22f * Mathf.Sin(u * Mathf.PI * 2f);
                data[i] = Mathf.Clamp((cloth + gravel) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Intro_StandRustle", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildSettleBreathClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.72f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float exhale = (Mathf.PerlinNoise(t * 360f, 9.4f) - 0.5f) * 0.28f;
                data[i] = Mathf.Clamp(exhale * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Intro_SettleBreath", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

