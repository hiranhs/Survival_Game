using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastSignal.World
{
    [DefaultExecutionOrder(14)]
    public class RadioRescueFinaleCutscene : MonoBehaviour
    {
        [Serializable]
        public struct DialogueCue
        {
            public float startTime;
            public float endTime;
            public bool isRadioReply;
            [TextArea(1, 3)]
            public string text;
            public AudioClip voiceClip;
        }

        public static RadioRescueFinaleCutscene Instance { get; private set; }
        public static bool IsPlayingRescueFinale { get; private set; }
        public static bool IsEndingScreenActive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            IsPlayingRescueFinale = false;
            IsEndingScreenActive = false;
        }

        [Header("Scene Anchors (Auto-Wired on LastSignal_TowerRadioStation)")]
        public Transform radioStationRoot;
        public Transform cameraAnchor;
        public Transform mainRadioLookTarget;
        public Transform gpsLookTarget;
        public Light radioDeskLight;
        public Transform morningPlayerSpot;

        [Header("HDRP Summit Console Lighting")]
        [Range(0.25f, 3.0f)] public float finaleLightMultiplier = 1.0f;

        [Header("Subtitles (Times New Roman Bold, Borderless)")]
        public Font subtitleFont;
        public int subtitleFontSize = 36;
        public FontStyle subtitleFontStyle = FontStyle.Bold;
        public Color playerSubtitleColor = new Color(1.0f, 0.86f, 0.16f, 1f);
        public Color rescueRadioSubtitleColor = new Color(0.68f, 0.96f, 1.0f, 1f);

        public List<DialogueCue> dialogueLines = new List<DialogueCue>
        {
            new DialogueCue
            {
                startTime = 1.2f,
                endTime = 5.2f,
                isRadioReply = false,
                text = "Mayday... Mayday! Is anyone out there? Can anyone hear me?!"
            },
            new DialogueCue
            {
                startTime = 6.6f,
                endTime = 10.9f,
                isRadioReply = true,
                text = "[RESCUE CONTROL] This is Rescue 7-we copy you! Survivor, give us your coordinates!"
            },
            new DialogueCue
            {
                startTime = 11.7f,
                endTime = 23.7f,
                isRadioReply = false,
                text = "I'm at the northern summit radio tower-coordinates 34° 18' North, 127° 42' East! Please hurry!"
            },
            new DialogueCue
            {
                startTime = 24.5f,
                endTime = 32.5f,
                isRadioReply = true,
                text = "[RESCUE CONTROL] Coordinates locked-34° 18' N, 127° 42' E. Stay by the beacon, chopper is inbound!"
            }
        };

        [Header("Voiceover Auto-Sync & Optional Ending Video")]
        public bool autoSyncToVoiceClips = true;
        public float pauseBetweenLines = 0.80f;
        public AudioClip fullVoiceOverClip;
        public float fullVoiceOverStartDelay = 1.1f;
        [Range(0f, 1.5f)] public float voiceOverVolume = 1.0f;
        [Range(0f, 1f)] public float sfxVolume = 0.84f;

        [Header("Helicopter Rescue Video (Plays Right After Radio Dialogues!)")]
        public VideoClip helicopterVideoClip;
        [HideInInspector] public VideoClip endingVideoClip;

        [Header("Morning Behind-Shot Epilogue (Plays Right After Helicopter Video!)")]
        public bool playMorningBehindShot = true;
        [TextArea(1, 3)]
        public string morningSubtitleText = "Finally... I'm safe. It's over.";
        public AudioClip morningVoiceOverClip;
        public float morningVoiceStartDelay = 1.9f;
        public float morningShotDuration = 8.5f;

        [Header("Victory Ending Screen (Play Again / Main Menu / Exit Game)")]
        public bool showVictoryScreenAtEnd = true;
        public string victoryKickerText = "THE END";
        public string victoryTitleText = "YOU SUCCESSFULLY ESCAPED THE CURSED ISLAND";
        public string gameplaySceneName = "Game";
        public bool returnToMainMenuAtEnd = true;
        public string mainMenuSceneName = "MainMenu";

        [Header("Events")]
        public UnityEvent onFinaleStarted;
        public UnityEvent onRescueReplied;
        public UnityEvent onCoordinatesSent;
        public UnityEvent onFinaleCompleted;

        public bool IsPlaying => _playing;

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
        private readonly List<Renderer> _hiddenPlayerRenderers = new List<Renderer>();

        private GameObject _finaleLightsRoot;
        private Light _consoleEmeraldLight;
        private Light _summitMoonFillLight;

        // Runtime full-screen borderless Canvas
        private GameObject _uiCanvasRoot;
        private RawImage _fadeBlackImg;
        private RawImage _videoRawImg;
        private VideoPlayer _videoPlayer;
        private RenderTexture _videoRT;
        private Text _subtitleText;
        private CanvasGroup _subtitleGroup;

        // Procedural radio & morning ambiance audio
        private AudioSource _sfxAudio;
        private AudioSource _voiceAudio;
        private AudioClip _pttClickClip;
        private AudioClip _radioStaticBedClip;
        private AudioClip _incomingSquelchClip;
        private AudioClip _confirmToneClip;
        private AudioClip _hopeChopperSwellClip;
        private AudioClip _morningBreezeBirdsClip;
        private AudioClip _menuHoverClip;
        private AudioClip _menuClickClip;

        // Victory ending menu UI state
        private sealed class EndingMenuButtonEntry
        {
            public RectTransform HitRect;
            public RectTransform VisualRect;
            public Text Label;
            public Image AccentBar;
            public float HoverBlend;
        }

        private GameObject _endingPanelRoot;
        private CanvasGroup _endingContentGroup;
        private CanvasGroup _endingButtonsGroup;
        private CanvasGroup _endingTransitionFadeGroup;
        private readonly List<EndingMenuButtonEntry> _endingButtons = new List<EndingMenuButtonEntry>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (radioStationRoot == null) radioStationRoot = transform;

            _sfxAudio = gameObject.AddComponent<AudioSource>();
            _sfxAudio.spatialBlend = 0f;
            _sfxAudio.playOnAwake = false;

            _voiceAudio = gameObject.AddComponent<AudioSource>();
            _voiceAudio.spatialBlend = 0f;
            _voiceAudio.playOnAwake = false;

            _pttClickClip = BuildPttMicClickClip();
            _radioStaticBedClip = BuildRadioStaticCracklesClip();
            _incomingSquelchClip = BuildIncomingRadioSquelchClip();
            _confirmToneClip = BuildRescueConfirmToneClip();
            _hopeChopperSwellClip = BuildEndingChopperHopeClip();
            _morningBreezeBirdsClip = BuildMorningBreezeBirdsClip();
            _menuHoverClip = BuildMenuHoverClip();
            _menuClickClip = BuildMenuClickClip();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsPlayingRescueFinale = false;
                IsEndingScreenActive = false;
            }
            CleanupRuntimeOverlay();
            CleanupFinaleLights();
            RestoreHiddenPlayerRenderers();
            if (_pttClickClip != null) Destroy(_pttClickClip);
            if (_radioStaticBedClip != null) Destroy(_radioStaticBedClip);
            if (_incomingSquelchClip != null) Destroy(_incomingSquelchClip);
            if (_confirmToneClip != null) Destroy(_confirmToneClip);
            if (_hopeChopperSwellClip != null) Destroy(_hopeChopperSwellClip);
            if (_morningBreezeBirdsClip != null) Destroy(_morningBreezeBirdsClip);
            if (_menuHoverClip != null) Destroy(_menuHoverClip);
            if (_menuClickClip != null) Destroy(_menuClickClip);
        }

        public void BeginRescueCutscene()
        {
            if (_playing) return;

            if (IntroWakeCutsceneController.Instance != null)
            {
                IntroWakeCutsceneController.Instance.AbortCutsceneImmediate();
            }

            _playing = true;
            IsPlayingRescueFinale = true;
            StartCoroutine(RunRescueFinaleRoutine());
        }

        public void BeginMorningEpiloguePreview(bool includeHelicopterVideo = false)
        {
            if (_playing) return;

            if (IntroWakeCutsceneController.Instance != null)
            {
                IntroWakeCutsceneController.Instance.AbortCutsceneImmediate();
            }

            _playing = true;
            IsPlayingRescueFinale = true;
            StartCoroutine(RunMorningPreviewRoutine(includeHelicopterVideo));
        }

        private IEnumerator RunMorningPreviewRoutine(bool includeHelicopterVideo)
        {
            CachePlayerComponents();
            if (_fpCtrl == null || _cameraPivot == null)
            {
                _playing = false;
                IsPlayingRescueFinale = false;
                yield break;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            FreezePlayerControls();
            BuildRuntimeOverlayUI();
            SetBlackFade(1f);

            VideoClip heliClip = helicopterVideoClip != null ? helicopterVideoClip : endingVideoClip;
            if (includeHelicopterVideo && heliClip != null)
            {
                yield return PlayFullScreenEndingVideoRoutine(heliClip);
            }

            yield return RunMorningBehindShotRoutine();

            onFinaleCompleted?.Invoke();
            yield return FinishOrReturnToMainMenuRoutine();
        }

        private IEnumerator RunRescueFinaleRoutine()
        {
            CachePlayerComponents();
            if (_fpCtrl == null || _cameraPivot == null)
            {
                _playing = false;
                IsPlayingRescueFinale = false;
                yield break;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            FreezePlayerControls();
            BuildRuntimeOverlayUI();

            Transform st = radioStationRoot != null ? radioStationRoot : transform;
            Vector3 camBasePos = cameraAnchor != null
                ? cameraAnchor.position
                : st.TransformPoint(new Vector3(-0.08f, 1.56f, 1.18f));
            Vector3 mainRadioPos = mainRadioLookTarget != null
                ? mainRadioLookTarget.position
                : st.TransformPoint(new Vector3(-0.34f, 1.08f, 0.04f));
            Vector3 gpsTargetPos = gpsLookTarget != null
                ? gpsLookTarget.position
                : st.TransformPoint(new Vector3(0.14f, 1.04f, 0.14f));
            Vector3 horizonTargetPos = st.TransformPoint(new Vector3(0.0f, 1.85f, -6.0f));

            _fpCtrl.TeleportTo(new Vector3(camBasePos.x, st.position.y + 0.05f, camBasePos.z), _fpCtrl.transform.eulerAngles.y, 0f);
            BuildFinaleLights(st, mainRadioPos, camBasePos);

            Vector3 startCamPos = _cameraPivot.position;
            Quaternion startCamRot = _cameraPivot.rotation;

            Quaternion rotLookMainRadio = Quaternion.LookRotation((mainRadioPos - camBasePos).normalized, Vector3.up);
            Vector3 closeMicPos = Vector3.Lerp(camBasePos, mainRadioPos, 0.24f) + Vector3.up * 0.05f;
            Quaternion rotLookCloseMic = Quaternion.LookRotation((mainRadioPos - closeMicPos).normalized, Vector3.up);

            Vector3 gpsCamPos = camBasePos + st.right * 0.22f - Vector3.up * 0.06f;
            Quaternion rotLookGps = Quaternion.LookRotation((gpsTargetPos - gpsCamPos).normalized, Vector3.up);

            Vector3 horizonCamPos = camBasePos + Vector3.up * 0.14f - st.forward * 0.12f;
            Quaternion rotLookHorizon = Quaternion.LookRotation((horizonTargetPos - horizonCamPos).normalized, Vector3.up);

            onFinaleStarted?.Invoke();

            int lineCount = dialogueLines != null ? dialogueLines.Count : 0;
            float[] lineStarts = new float[lineCount];
            float[] lineEnds = new float[lineCount];
            float prevEnd = 0f;

            for (int i = 0; i < lineCount; i++)
            {
                DialogueCue cue = dialogueLines[i];
                float start = cue.startTime;
                if (autoSyncToVoiceClips && i > 0)
                {
                    start = Mathf.Max(start, prevEnd + Mathf.Max(0.25f, pauseBetweenLines));
                }

                float manualDur = Mathf.Max(0.8f, cue.endTime - cue.startTime);
                float clipDur = (autoSyncToVoiceClips && cue.voiceClip != null) ? cue.voiceClip.length : 0f;
                float actualDur = Mathf.Max(manualDur, clipDur);

                lineStarts[i] = start;
                lineEnds[i] = start + actualDur;
                prevEnd = lineEnds[i];
            }

            float tLine1Start = lineCount > 1 ? lineStarts[1] : 6.6f;
            float tLine2Start = lineCount > 2 ? lineStarts[2] : 11.7f;
            float tLine3Start = lineCount > 3 ? lineStarts[3] : Mathf.Max(24.5f, prevEnd);
            float dialogueEnd = Mathf.Max(22.0f, prevEnd + 0.9f);
            float fadeStart = dialogueEnd;
            float fadeDuration = 2.4f;
            float totalCutsceneTime = fadeStart + fadeDuration;

            float elapsed = 0f;
            bool playedFullVoice = false;
            bool playedStaticIntro = false;
            bool playedReplyEvent = false;
            bool playedCoordEvent = false;
            bool playedHopeSwell = false;
            var playedLineIndices = new HashSet<int>();

            while (elapsed < totalCutsceneTime)
            {
                elapsed += Time.deltaTime;
                float t = elapsed;

                if (!playedStaticIntro && t >= 0.45f)
                {
                    playedStaticIntro = true;
                    PlaySfx(_pttClickClip, 0.90f);
                    PlaySfx(_radioStaticBedClip, 0.55f);
                }

                if (!playedFullVoice && fullVoiceOverClip != null && _voiceAudio != null && t >= Mathf.Max(0f, fullVoiceOverStartDelay))
                {
                    playedFullVoice = true;
                    _voiceAudio.PlayOneShot(fullVoiceOverClip, voiceOverVolume);
                }

                bool radioCurrentlyTalking = false;
                if (dialogueLines != null)
                {
                    for (int i = 0; i < lineCount; i++)
                    {
                        DialogueCue cue = dialogueLines[i];
                        if (t >= lineStarts[i] && t <= lineEnds[i] && cue.isRadioReply)
                        {
                            radioCurrentlyTalking = true;
                        }

                        if (!playedLineIndices.Contains(i) && t >= lineStarts[i])
                        {
                            playedLineIndices.Add(i);

                            if (cue.isRadioReply)
                            {
                                PlaySfx(i == lineCount - 1 ? _confirmToneClip : _incomingSquelchClip, 0.88f);
                                if (!playedReplyEvent)
                                {
                                    playedReplyEvent = true;
                                    onRescueReplied?.Invoke();
                                }
                            }
                            else
                            {
                                PlaySfx(_pttClickClip, 0.85f);
                                if (i >= 2 && !playedCoordEvent)
                                {
                                    playedCoordEvent = true;
                                    onCoordinatesSent?.Invoke();
                                }
                            }

                            if (cue.voiceClip != null && _voiceAudio != null)
                            {
                                _voiceAudio.Stop();
                                _voiceAudio.clip = cue.voiceClip;
                                _voiceAudio.volume = voiceOverVolume;
                                _voiceAudio.Play();
                            }
                        }
                    }
                }

                if (!playedHopeSwell && t >= fadeStart - 2.6f)
                {
                    playedHopeSwell = true;
                    PlaySfx(_hopeChopperSwellClip, 0.92f);
                }

                Vector3 curPos;
                Quaternion curRot;
                float curFov = _savedFov;

                float gentleBreathY = Mathf.Sin(t * 1.9f) * 0.008f;
                float subtleSwayYaw = Mathf.Sin(t * 0.75f) * 0.9f;

                if (t < 1.35f)
                {
                    float u = SmootherStep(t / 1.35f);
                    curPos = Vector3.Lerp(startCamPos, camBasePos, u);
                    curRot = Quaternion.Slerp(startCamRot, rotLookMainRadio, u);
                    curFov = Mathf.Lerp(_savedFov, _savedFov - 6f, u);
                }
                else if (t < tLine1Start)
                {
                    float u = SmootherStep(Mathf.Clamp01((t - 1.35f) / Mathf.Max(0.5f, tLine1Start - 1.35f)));
                    curPos = Vector3.Lerp(camBasePos, closeMicPos, u) + Vector3.up * gentleBreathY;
                    curRot = Quaternion.Slerp(rotLookMainRadio, rotLookCloseMic, u) * Quaternion.Euler(0f, subtleSwayYaw, 0f);
                    curFov = Mathf.Lerp(_savedFov - 6f, _savedFov - 10f, u);
                }
                else if (t < tLine2Start)
                {
                    float u = SmootherStep(Mathf.Clamp01((t - tLine1Start) / 1.6f));
                    curPos = closeMicPos + Vector3.up * gentleBreathY;
                    curRot = rotLookCloseMic * Quaternion.Euler(Mathf.Sin(t * 1.4f) * 0.5f, subtleSwayYaw * 0.6f, 0f);
                    curFov = Mathf.Lerp(_savedFov - 10f, _savedFov - 12f, u);
                }
                else if (t < tLine3Start)
                {
                    float phaseLen = Mathf.Max(2.5f, tLine3Start - tLine2Start);
                    float toGps = SmootherStep(Mathf.Clamp01((t - tLine2Start) / Mathf.Min(1.6f, phaseLen * 0.25f)));
                    float backStart = tLine3Start - Mathf.Min(2.2f, phaseLen * 0.25f);
                    float backToMic = SmootherStep(Mathf.Clamp01((t - backStart) / Mathf.Max(0.5f, tLine3Start - backStart)));
                    Vector3 p = Vector3.Lerp(closeMicPos, gpsCamPos, toGps);
                    p = Vector3.Lerp(p, closeMicPos, backToMic);
                    Quaternion r = Quaternion.Slerp(rotLookCloseMic, rotLookGps, toGps);
                    r = Quaternion.Slerp(r, rotLookCloseMic, backToMic);
                    curPos = p + Vector3.up * gentleBreathY;
                    curRot = r * Quaternion.Euler(0f, subtleSwayYaw * 0.5f, 0f);
                    curFov = Mathf.Lerp(_savedFov - 12f, _savedFov - 9f, toGps * (1f - backToMic));
                }
                else
                {
                    float u = SmootherStep(Mathf.Clamp01((t - tLine3Start) / Mathf.Max(1.0f, totalCutsceneTime - tLine3Start)));
                    curPos = Vector3.Lerp(closeMicPos, horizonCamPos, u) + Vector3.up * gentleBreathY;
                    curRot = Quaternion.Slerp(rotLookCloseMic, rotLookHorizon, u);
                    curFov = Mathf.Lerp(_savedFov - 10f, _savedFov + 4f, u);
                }

                _cameraPivot.position = curPos;
                _cameraPivot.rotation = curRot;
                if (_playerCamera != null)
                {
                    _playerCamera.fieldOfView = curFov;
                    _playerCamera.transform.localPosition = Vector3.zero;
                    _playerCamera.transform.localRotation = Quaternion.identity;
                }

                UpdateFinaleLightsFrame(t, radioCurrentlyTalking);

                UpdateSubtitlesSynced(t, lineStarts, lineEnds);

                float fadeAlpha = t >= fadeStart
                    ? SmootherStep(Mathf.Clamp01((t - fadeStart) / fadeDuration))
                    : 0f;
                SetBlackFade(fadeAlpha);

                yield return null;
            }

            SetBlackFade(1f);
            if (_subtitleGroup != null) _subtitleGroup.alpha = 0f;
            CleanupFinaleLights();

            if (_voiceAudio != null) _voiceAudio.Stop();

            VideoClip heliClip = helicopterVideoClip != null ? helicopterVideoClip : endingVideoClip;
            if (heliClip != null)
            {
                yield return PlayFullScreenEndingVideoRoutine(heliClip);
                SetBlackFade(1f);
                yield return new WaitForSeconds(0.35f);
            }
            else
            {
                yield return new WaitForSeconds(0.65f);
            }

            if (playMorningBehindShot)
            {
                yield return RunMorningBehindShotRoutine();
            }

            onFinaleCompleted?.Invoke();
            yield return FinishOrReturnToMainMenuRoutine();
        }

        private IEnumerator RunMorningBehindShotRoutine()
        {
            ResolveMorningStandPose(out Vector3 standPos, out float standYaw);

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.SetMorningSunriseImmediate(standYaw + 12f);
            }

            if (radioDeskLight != null) radioDeskLight.enabled = false;
            RadioTowerBeaconLight beacon = FindFirstObjectByType<RadioTowerBeaconLight>();
            if (beacon != null)
            {
                beacon.enabled = false;
                foreach (Light bl in beacon.GetComponentsInChildren<Light>(true))
                {
                    if (bl != null) bl.enabled = false;
                }
            }

            RestoreHiddenPlayerRenderers();
            if (_fpCtrl != null)
            {
                foreach (Light pLight in _fpCtrl.GetComponentsInChildren<Light>(true))
                {
                    if (pLight != null) pLight.enabled = false;
                }
            }
            if (_bodyView != null)
            {
                _bodyView.SetThirdPersonPreview(true);
                if (_bodyView.characterModelRoot != null)
                {
                    _bodyView.characterModelRoot.localPosition = Vector3.zero;
                    _bodyView.characterModelRoot.localRotation = Quaternion.identity;
                }
            }
            if (_fpCtrl != null && _fpCtrl.characterAnimator != null)
            {
                _fpCtrl.characterAnimator.SetFloat("Speed", 0f);
                _fpCtrl.characterAnimator.SetBool("IsCrouching", false);
                _fpCtrl.characterAnimator.SetBool("IsGrounded", true);
            }

            _fpCtrl.TeleportTo(standPos, standYaw, 0f);
            yield return null;

            Quaternion standRot = Quaternion.Euler(0f, standYaw, 0f);
            Vector3 playerFwd = standRot * Vector3.forward;
            Vector3 playerRight = standRot * Vector3.right;

            Transform headBone = (_fpCtrl != null && _fpCtrl.characterAnimator != null && _fpCtrl.characterAnimator.isHuman)
                ? _fpCtrl.characterAnimator.GetBoneTransform(HumanBodyBones.Head)
                : null;
            Vector3 headCenter = headBone != null
                ? headBone.position + Vector3.up * 0.06f
                : standPos + Vector3.up * 1.66f;

            Vector3 camStartWorld = headCenter - playerFwd * 0.78f - playerRight * 0.13f - Vector3.up * 0.08f;
            Vector3 camEndWorld   = headCenter - playerFwd * 0.94f + playerRight * 0.14f - Vector3.up * 0.05f;

            Vector3 lookStartWorld = headCenter + playerFwd * 10.0f + Vector3.up * 1.95f;
            Vector3 lookEndWorld   = headCenter + playerFwd * 10.0f + Vector3.up * 2.55f;

            float voiceDelay = Mathf.Max(0.8f, morningVoiceStartDelay);
            float voiceDur = morningVoiceOverClip != null ? morningVoiceOverClip.length : 4.2f;
            float subEnd = voiceDelay + Mathf.Max(3.6f, voiceDur);
            float totalDur = Mathf.Max(morningShotDuration, subEnd + 2.4f);
            const float fadeInDur = 1.8f;
            const float fadeOutDur = 2.3f;
            float fadeOutStart = totalDur - fadeOutDur;

            PlaySfx(_morningBreezeBirdsClip, 0.78f);

            float elapsed = 0f;
            bool playedMorningVoice = false;

            while (elapsed < totalDur)
            {
                elapsed += Time.deltaTime;
                float t = elapsed;
                float u = SmootherStep(Mathf.Clamp01(t / totalDur));

                Vector3 curPos = Vector3.Lerp(camStartWorld, camEndWorld, u);
                curPos.y += Mathf.Sin(t * 1.1f) * 0.006f;
                Vector3 curLook = Vector3.Lerp(lookStartWorld, lookEndWorld, u);
                Quaternion curRot = Quaternion.LookRotation((curLook - curPos).normalized, Vector3.up);

                _cameraPivot.position = curPos;
                _cameraPivot.rotation = curRot;
                if (_playerCamera != null)
                {
                    _playerCamera.fieldOfView = Mathf.Lerp(40f, 44f, u);
                    _playerCamera.transform.localPosition = Vector3.zero;
                    _playerCamera.transform.localRotation = Quaternion.identity;
                }

                if (!playedMorningVoice && t >= voiceDelay)
                {
                    playedMorningVoice = true;
                    if (morningVoiceOverClip != null && _voiceAudio != null)
                    {
                        _voiceAudio.Stop();
                        _voiceAudio.clip = morningVoiceOverClip;
                        _voiceAudio.volume = voiceOverVolume;
                        _voiceAudio.Play();
                    }
                }

                if (_subtitleText != null && _subtitleGroup != null)
                {
                    if (t >= voiceDelay && t <= subEnd && !string.IsNullOrWhiteSpace(morningSubtitleText))
                    {
                        float fin = Mathf.Clamp01((t - voiceDelay) / 0.35f);
                        float fout = Mathf.Clamp01((subEnd - t) / 0.45f);
                        _subtitleText.text = morningSubtitleText;
                        _subtitleText.color = playerSubtitleColor;
                        _subtitleGroup.alpha = SmoothStep(Mathf.Min(fin, fout));
                    }
                    else
                    {
                        _subtitleGroup.alpha = 0f;
                    }
                }

                float fadeAlpha = 0f;
                if (t < fadeInDur)
                {
                    fadeAlpha = 1f - SmootherStep(t / fadeInDur);
                }
                else if (t >= fadeOutStart)
                {
                    fadeAlpha = SmootherStep(Mathf.Clamp01((t - fadeOutStart) / fadeOutDur));
                }
                SetBlackFade(fadeAlpha);

                yield return null;
            }

            SetBlackFade(1f);
            if (_subtitleGroup != null) _subtitleGroup.alpha = 0f;
            yield return new WaitForSeconds(0.45f);
        }

        private IEnumerator FinishOrReturnToMainMenuRoutine()
        {
            if (showVictoryScreenAtEnd)
            {
                yield return ShowEscapeVictoryMenuRoutine();
                yield break;
            }

            if (returnToMainMenuAtEnd &&
                !string.IsNullOrEmpty(mainMenuSceneName) &&
                Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                IsPlayingRescueFinale = false;
                IsEndingScreenActive = false;
                _playing = false;
                VillageItemRegistry.Clear();
                PrisonWakeSequenceController.ResetStaticPrisonPhase();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Time.timeScale = 1f;
                SceneManager.LoadScene(mainMenuSceneName);
                yield break;
            }

            if (_bodyView != null) _bodyView.SetThirdPersonPreview(false);
            Transform st = radioStationRoot != null ? radioStationRoot : transform;
            RestoreCameraAndPlayer(st.position, st);
            float unFade = 0f;
            while (unFade < 1.0f)
            {
                unFade += Time.deltaTime;
                SetBlackFade(1f - SmootherStep(unFade));
                yield return null;
            }

            CleanupRuntimeOverlay();
            _playing = false;
            IsPlayingRescueFinale = false;
            IsEndingScreenActive = false;
        }

        private IEnumerator ShowEscapeVictoryMenuRoutine()
        {
            IsEndingScreenActive = true;
            Time.timeScale = 1f;
            AudioListener.pause = false;

            if (_uiCanvasRoot == null) BuildRuntimeOverlayUI();
            SetBlackFade(1f);
            if (_subtitleGroup != null) _subtitleGroup.alpha = 0f;

            BuildEscapeVictoryMenuUI();

            float t = 0f;
            bool cursorUnlocked = false;
            int hoveredIdx = -1;
            int selectedIdx = 0;
            bool usingKeyboardNav = false;
            int chosenAction = -1;

            Color normalCol = Color.white;
            Color hoverCol = new Color(0.90f, 0.16f, 0.14f, 1f);

            while (chosenAction < 0)
            {
                float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                t += dt;

                if (_endingContentGroup != null)
                {
                    float u = Mathf.Clamp01(t / 1.05f);
                    _endingContentGroup.alpha = u * u * (3f - 2f * u);
                }

                if (_endingButtonsGroup != null)
                {
                    float bu = Mathf.Clamp01((t - 0.85f) / 0.60f);
                    _endingButtonsGroup.alpha = bu * bu * (3f - 2f * bu);
                }

                bool interactive = t >= 0.95f;
                if (interactive && !cursorUnlocked)
                {
                    cursorUnlocked = true;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                if (interactive)
                {
                    if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                    if (!Cursor.visible) Cursor.visible = true;

                    int activeHover = -1;
                    bool clickedMouse = false;
                    if (Mouse.current != null)
                    {
                        Vector2 mousePos = Mouse.current.position.ReadValue();
                        for (int i = 0; i < _endingButtons.Count; i++)
                        {
                            if (_endingButtons[i].HitRect != null &&
                                RectTransformUtility.RectangleContainsScreenPoint(_endingButtons[i].HitRect, mousePos, null))
                            {
                                activeHover = i;
                                break;
                            }
                        }
                        clickedMouse = Mouse.current.leftButton.wasPressedThisFrame;
                    }

                    bool keyboardConfirm = false;
                    var kb = Keyboard.current;
                    if (kb != null && _endingButtons.Count > 0)
                    {
                        if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
                        {
                            usingKeyboardNav = true;
                            selectedIdx = (selectedIdx + 1) % _endingButtons.Count;
                            PlayMenuSfx(_menuHoverClip, 0.72f, UnityEngine.Random.Range(0.97f, 1.03f));
                        }
                        else if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
                        {
                            usingKeyboardNav = true;
                            selectedIdx = (selectedIdx - 1 + _endingButtons.Count) % _endingButtons.Count;
                            PlayMenuSfx(_menuHoverClip, 0.72f, UnityEngine.Random.Range(0.97f, 1.03f));
                        }

                        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                        {
                            keyboardConfirm = true;
                        }
                    }

                    if (activeHover >= 0)
                    {
                        usingKeyboardNav = false;
                        if (activeHover != hoveredIdx)
                        {
                            selectedIdx = activeHover;
                            PlayMenuSfx(_menuHoverClip, 0.72f, UnityEngine.Random.Range(0.97f, 1.03f));
                        }
                    }
                    hoveredIdx = activeHover;

                    int litIdx = activeHover >= 0 ? activeHover : (usingKeyboardNav ? selectedIdx : -1);
                    for (int i = 0; i < _endingButtons.Count; i++)
                    {
                        EndingMenuButtonEntry entry = _endingButtons[i];
                        entry.HoverBlend = Mathf.MoveTowards(entry.HoverBlend, litIdx == i ? 1f : 0f, dt * 11f);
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
                        chosenAction = activeHover;
                    }
                    else if (keyboardConfirm && selectedIdx >= 0 && selectedIdx < _endingButtons.Count)
                    {
                        chosenAction = selectedIdx;
                    }
                }

                yield return null;
            }

            PlayMenuSfx(_menuClickClip, 0.85f, 1f);

            float fadeDur = 0.55f;
            float fadeT = 0f;
            while (fadeT < fadeDur)
            {
                fadeT += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(fadeT / fadeDur);
                if (_endingTransitionFadeGroup != null)
                {
                    _endingTransitionFadeGroup.alpha = u * u * (3f - 2f * u);
                }
                yield return null;
            }
            if (_endingTransitionFadeGroup != null) _endingTransitionFadeGroup.alpha = 1f;

            Time.timeScale = 1f;
            AudioListener.pause = false;
            VillageItemRegistry.Clear();
            PrisonWakeSequenceController.ResetStaticPrisonPhase();
            IsPlayingRescueFinale = false;
            IsEndingScreenActive = false;
            _playing = false;

            if (chosenAction == 0) // Play Again
            {
                string sceneToReload = !string.IsNullOrEmpty(gameplaySceneName) && Application.CanStreamedLevelBeLoaded(gameplaySceneName)
                    ? gameplaySceneName
                    : SceneManager.GetActiveScene().name;
                AsyncOperation op = SceneManager.LoadSceneAsync(sceneToReload);
                while (op != null && !op.isDone) yield return null;
            }
            else if (chosenAction == 1) // Main Menu
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (!string.IsNullOrEmpty(mainMenuSceneName) && Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
                {
                    AsyncOperation op = SceneManager.LoadSceneAsync(mainMenuSceneName);
                    while (op != null && !op.isDone) yield return null;
                }
                else
                {
                    Debug.LogError($"Could not load scene '{mainMenuSceneName}'. Check Build Settings.");
                }
            }
            else // Exit Game
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void BuildEscapeVictoryMenuUI()
        {
            if (_endingPanelRoot != null) Destroy(_endingPanelRoot);
            _endingButtons.Clear();

            Font timesBold = ResolveTimesNewRomanBoldFont();
            Font timesRegular = ResolveTimesNewRomanRegularFont();

            _endingPanelRoot = new GameObject("EscapeVictory_MenuRoot");
            _endingPanelRoot.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform rootRect = _endingPanelRoot.AddComponent<RectTransform>();
            StretchFull(rootRect);
            _endingPanelRoot.transform.SetAsLastSibling();

            Image bg = _endingPanelRoot.AddComponent<Image>();
            bg.color = new Color(0.015f, 0.015f, 0.020f, 0.98f);
            bg.raycastTarget = false;

            GameObject contentGo = new GameObject("Victory_Content");
            contentGo.transform.SetParent(_endingPanelRoot.transform, false);
            RectTransform cRect = contentGo.AddComponent<RectTransform>();
            StretchFull(cRect);
            _endingContentGroup = contentGo.AddComponent<CanvasGroup>();
            _endingContentGroup.alpha = 0f;
            _endingContentGroup.blocksRaycasts = false;

            if (!string.IsNullOrWhiteSpace(victoryKickerText))
            {
                GameObject kickGo = new GameObject("Victory_Kicker");
                kickGo.transform.SetParent(contentGo.transform, false);
                RectTransform kRect = kickGo.AddComponent<RectTransform>();
                kRect.anchorMin = new Vector2(0.5f, 0.5f);
                kRect.anchorMax = new Vector2(0.5f, 0.5f);
                kRect.pivot = new Vector2(0.5f, 0.5f);
                kRect.anchoredPosition = new Vector2(0f, 250f);
                kRect.sizeDelta = new Vector2(900f, 44f);

                Text kTxt = kickGo.AddComponent<Text>();
                kTxt.font = timesRegular;
                kTxt.fontSize = 24;
                kTxt.alignment = TextAnchor.MiddleCenter;
                kTxt.color = new Color(0.96f, 0.80f, 0.30f, 0.92f);
                kTxt.text = victoryKickerText;
                kTxt.raycastTarget = false;
            }

            GameObject titleGo = new GameObject("Victory_Title");
            titleGo.transform.SetParent(contentGo.transform, false);
            RectTransform tRect = titleGo.AddComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0.5f, 0.5f);
            tRect.anchorMax = new Vector2(0.5f, 0.5f);
            tRect.pivot = new Vector2(0.5f, 0.5f);
            tRect.anchoredPosition = new Vector2(0f, 168f);
            tRect.sizeDelta = new Vector2(1680f, 120f);

            Text tTxt = titleGo.AddComponent<Text>();
            tTxt.font = timesBold;
            tTxt.fontSize = 54;
            tTxt.fontStyle = FontStyle.Bold;
            tTxt.alignment = TextAnchor.MiddleCenter;
            tTxt.color = new Color(1.0f, 0.95f, 0.80f, 1f);
            tTxt.text = string.IsNullOrWhiteSpace(victoryTitleText)
                ? "YOU SUCCESSFULLY ESCAPED THE CURSED ISLAND"
                : victoryTitleText;
            tTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            tTxt.verticalOverflow = VerticalWrapMode.Overflow;
            tTxt.raycastTarget = false;

            Shadow tShadow = titleGo.AddComponent<Shadow>();
            tShadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            tShadow.effectDistance = new Vector2(3f, -3f);

            // Warm sunrise-gold divider line
            GameObject divGo = new GameObject("Victory_Divider");
            divGo.transform.SetParent(contentGo.transform, false);
            RectTransform dRect = divGo.AddComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0.5f, 0.5f);
            dRect.anchorMax = new Vector2(0.5f, 0.5f);
            dRect.pivot = new Vector2(0.5f, 0.5f);
            dRect.anchoredPosition = new Vector2(0f, 88f);
            dRect.sizeDelta = new Vector2(520f, 2.5f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.color = new Color(0.96f, 0.78f, 0.24f, 0.85f);
            divImg.raycastTarget = false;

            GameObject btnsGo = new GameObject("Victory_Buttons");
            btnsGo.transform.SetParent(_endingPanelRoot.transform, false);
            RectTransform bRect = btnsGo.AddComponent<RectTransform>();
            StretchFull(bRect);
            _endingButtonsGroup = btnsGo.AddComponent<CanvasGroup>();
            _endingButtonsGroup.alpha = 0f;
            _endingButtonsGroup.blocksRaycasts = false;

            _endingButtons.Add(CreateEndingButton(btnsGo.transform, "PlayAgain_Button", "Play Again", new Vector2(0f, -6f), timesRegular, 46));
            _endingButtons.Add(CreateEndingButton(btnsGo.transform, "MainMenu_Button", "Main Menu", new Vector2(0f, -94f), timesRegular, 46));
            _endingButtons.Add(CreateEndingButton(btnsGo.transform, "ExitGame_Button", "Exit Game", new Vector2(0f, -182f), timesRegular, 46));

            // Black transition fade-out veil on top
            GameObject fadeGo = new GameObject("Victory_TransitionFade");
            fadeGo.transform.SetParent(_endingPanelRoot.transform, false);
            RectTransform fRect = fadeGo.AddComponent<RectTransform>();
            StretchFull(fRect);
            Image fImg = fadeGo.AddComponent<Image>();
            fImg.color = Color.black;
            fImg.raycastTarget = false;
            _endingTransitionFadeGroup = fadeGo.AddComponent<CanvasGroup>();
            _endingTransitionFadeGroup.alpha = 0f;
            _endingTransitionFadeGroup.blocksRaycasts = false;
        }

        private EndingMenuButtonEntry CreateEndingButton(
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
            StretchFull(visualRect);

            GameObject txtGo = new GameObject("Label");
            txtGo.transform.SetParent(visualGo.transform, false);
            RectTransform txtRect = txtGo.AddComponent<RectTransform>();
            StretchFull(txtRect);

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
            barRect.sizeDelta = new Vector2(240f, 2.5f);

            Image barImg = barGo.AddComponent<Image>();
            barImg.color = new Color(0.90f, 0.16f, 0.14f, 0f);
            barImg.raycastTarget = false;

            return new EndingMenuButtonEntry
            {
                HitRect = hitRect,
                VisualRect = visualRect,
                Label = txt,
                AccentBar = barImg,
                HoverBlend = 0f
            };
        }

        private void PlayMenuSfx(AudioClip clip, float vol, float pitch)
        {
            if (_sfxAudio != null && clip != null)
            {
                _sfxAudio.pitch = pitch;
                _sfxAudio.PlayOneShot(clip, vol);
            }
        }

        private static Font ResolveTimesNewRomanRegularFont()
        {
#if UNITY_EDITOR
            Font bundled = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/LastSignal/MainMenu/Fonts/TimesNewRoman.ttf");
            if (bundled != null) return bundled;
#endif
            Font osFont = Font.CreateDynamicFontFromOSFont("Times New Roman", 46);
            if (osFont != null) return osFont;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void ResolveMorningStandPose(out Vector3 standPos, out float standYaw)
        {
            Transform st = radioStationRoot != null ? radioStationRoot : transform;

            if (morningPlayerSpot != null && morningPlayerSpot.position.y >= st.position.y - 2.5f)
            {
                standPos = morningPlayerSpot.position;
                standYaw = morningPlayerSpot.eulerAngles.y;
                return;
            }

            GameObject tower = GameObject.Find("LastSignal_RadioTower");
            Vector3 towerCenter = tower != null ? tower.transform.position : (st.position + st.forward * 2.1f);

            standPos = st.position + st.forward * 1.25f + st.right * 1.15f;
            standPos.y = st.position.y + 0.04f;

            Vector3 outwardToSky = Vector3.ProjectOnPlane(standPos - towerCenter, Vector3.up);
            if (outwardToSky.sqrMagnitude < 0.04f) outwardToSky = -st.forward;
            standYaw = Quaternion.LookRotation(outwardToSky.normalized, Vector3.up).eulerAngles.y;
        }

        private static float SampleTerrainY(Vector3 worldPos, float fallbackY)
        {
            Terrain t = FindFirstObjectByType<Terrain>();
            if (t != null && t.terrainData != null)
            {
                return t.transform.position.y + t.SampleHeight(worldPos);
            }
            return fallbackY;
        }

        private void BuildFinaleLights(Transform st, Vector3 mainRadioPos, Vector3 camPos)
        {
            CleanupFinaleLights();
            _finaleLightsRoot = new GameObject("RadioFinale_HDRP_LightingRig");

            _consoleEmeraldLight = CreateHDRPPointLight(
                _finaleLightsRoot.transform,
                "Finale_ConsoleEmeraldGlow",
                mainRadioPos + Vector3.up * 0.55f + st.forward * 0.22f,
                new Color(0.45f, 1.0f, 0.68f),
                range: 7.5f,
                candela: 22000f * finaleLightMultiplier
            );

            _summitMoonFillLight = CreateHDRPPointLight(
                _finaleLightsRoot.transform,
                "Finale_SummitMoonFill",
                camPos + Vector3.up * 0.45f,
                new Color(0.74f, 0.86f, 1.0f),
                range: 12f,
                candela: 18000f * finaleLightMultiplier
            );
        }

        private void UpdateFinaleLightsFrame(float t, bool radioReplying)
        {
            float mult = Mathf.Max(0.1f, finaleLightMultiplier);
            if (_consoleEmeraldLight != null)
            {
                float mod = radioReplying
                    ? (0.75f + 0.45f * Mathf.Abs(Mathf.Sin(t * 22f)) * Mathf.PerlinNoise(t * 14f, 2.1f))
                    : (0.94f + 0.06f * Mathf.Sin(t * 3.2f));
                _consoleEmeraldLight.intensity = 24000f * mod * mult;
            }
            if (radioDeskLight != null)
            {
                radioDeskLight.color = radioReplying
                    ? new Color(0.32f, 1.0f, 0.68f)
                    : new Color(0.24f, 0.96f, 0.52f);
            }
        }

        private void CleanupFinaleLights()
        {
            if (_finaleLightsRoot != null)
            {
                Destroy(_finaleLightsRoot);
                _finaleLightsRoot = null;
            }
            _consoleEmeraldLight = null;
            _summitMoonFillLight = null;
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

        private void CachePlayerComponents()
        {
            _fpCtrl = FindFirstObjectByType<FirstPersonController>();
            if (_fpCtrl == null) return;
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
            if (_playerCamera != null)
            {
                _savedFov = _fpCtrl != null && _fpCtrl.baseFov > 20f ? _fpCtrl.baseFov : _playerCamera.fieldOfView;
            }
            HidePlayerRenderers();
        }

        private void RestoreCameraAndPlayer(Vector3 standNearPos, Transform st)
        {
            RestoreHiddenPlayerRenderers();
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
            if (_bodyView != null) _bodyView.suppressBodyOffsetUpdates = false;
            if (_fpCtrl != null)
            {
                Vector3 backPos = st.position + st.forward * 1.65f + Vector3.up * 0.08f;
                Vector3 lookDir = Vector3.ProjectOnPlane(st.position - backPos, Vector3.up);
                float yaw = lookDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(lookDir.normalized, Vector3.up).eulerAngles.y : 0f;
                _fpCtrl.TeleportTo(backPos, yaw, 0f);
                _fpCtrl.enabled = true;
            }
            if (_axeCtrl != null) _axeCtrl.enabled = _wasAxeEnabled;
            if (_torchCtrl != null) _torchCtrl.enabled = _wasTorchEnabled;
            if (_ledgeClimb != null) _ledgeClimb.enabled = _wasLedgeEnabled;
            if (_interactor != null) _interactor.enabled = _wasInteractorEnabled;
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
                if (_hiddenPlayerRenderers[i] != null) _hiddenPlayerRenderers[i].enabled = true;
            }
            _hiddenPlayerRenderers.Clear();
        }

        private void BuildRuntimeOverlayUI()
        {
            CleanupRuntimeOverlay();

            _uiCanvasRoot = new GameObject("RadioRescueFinale_FullScreenOverlay");
            Canvas canvas = _uiCanvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 170;

            CanvasScaler scaler = _uiCanvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Font boldTimes = ResolveTimesNewRomanBoldFont();

            GameObject subGo = new GameObject("Finale_Subtitle");
            subGo.transform.SetParent(_uiCanvasRoot.transform, false);
            RectTransform subRect = subGo.AddComponent<RectTransform>();
            subRect.anchorMin = new Vector2(0.06f, 0.055f);
            subRect.anchorMax = new Vector2(0.94f, 0.175f);
            subRect.offsetMin = Vector2.zero;
            subRect.offsetMax = Vector2.zero;

            _subtitleGroup = subGo.AddComponent<CanvasGroup>();
            _subtitleGroup.alpha = 0f;
            _subtitleGroup.blocksRaycasts = false;

            _subtitleText = subGo.AddComponent<Text>();
            _subtitleText.font = boldTimes;
            _subtitleText.fontSize = subtitleFontSize;
            _subtitleText.fontStyle = subtitleFontStyle;
            _subtitleText.color = playerSubtitleColor;
            _subtitleText.alignment = TextAnchor.MiddleCenter;
            _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitleText.raycastTarget = false;
            _subtitleText.text = string.Empty;

            _fadeBlackImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "Finale_BlackFade", null, new Color(0f, 0f, 0f, 0f));
            _fadeBlackImg.enabled = false;
        }

        private IEnumerator PlayFullScreenEndingVideoRoutine(VideoClip clip)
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
                name = "HelicopterVideo_RT_HD",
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

            _videoRawImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "HelicopterVideo_RawImage", _videoRT, Color.white);
            AspectRatioFitter fitter = _videoRawImg.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = w / (float)h;
            _videoRawImg.transform.SetAsLastSibling();

            GameObject vpGo = new GameObject("HelicopterVideo_Player");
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
                while (!_videoPlayer.isPrepared && waitPrep < 3.5f)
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
                    float t = 0f;
                    while (LastSignal.UI.PauseMenuController.IsPaused || _videoPlayer.isPlaying || t < Mathf.Min(dur, 0.5f))
                    {
                        if (LastSignal.UI.PauseMenuController.IsPaused)
                        {
                            yield return null;
                            continue;
                        }
                        t += Time.deltaTime;
                        if (dur > 1.0f && t > dur - 0.65f)
                        {
                            float fadeOutU = Mathf.Clamp01((t - (dur - 0.65f)) / 0.65f);
                            _videoRawImg.color = Color.Lerp(Color.white, Color.black, SmoothStep(fadeOutU));
                        }
                        if (t > dur + 1.0f) break;
                        yield return null;
                    }
                }
            }
            finally
            {
                Canvas.willRenderCanvases -= genMips;
            }

            if (_videoRawImg != null) _videoRawImg.enabled = false;
            if (_fadeBlackImg != null) _fadeBlackImg.transform.SetAsLastSibling();
            if (_subtitleGroup != null) _subtitleGroup.transform.SetAsLastSibling();
        }

        private void UpdateSubtitlesSynced(float t, float[] starts, float[] ends)
        {
            if (_subtitleText == null || _subtitleGroup == null || dialogueLines == null) return;
            string active = string.Empty;
            float alpha = 0f;
            Color col = playerSubtitleColor;

            for (int i = 0; i < dialogueLines.Count && i < starts.Length; i++)
            {
                DialogueCue c = dialogueLines[i];
                if (t >= starts[i] && t <= ends[i] && !string.IsNullOrWhiteSpace(c.text))
                {
                    active = c.text;
                    col = c.isRadioReply ? rescueRadioSubtitleColor : playerSubtitleColor;
                    float fin = Mathf.Clamp01((t - starts[i]) / 0.28f);
                    float fout = Mathf.Clamp01((ends[i] - t) / 0.32f);
                    alpha = SmoothStep(Mathf.Min(fin, fout));
                    break;
                }
            }

            _subtitleText.text = active;
            _subtitleText.color = col;
            _subtitleGroup.alpha = alpha;
        }

        private void SetBlackFade(float alpha)
        {
            if (_fadeBlackImg == null) return;
            float a = Mathf.Clamp01(alpha);
            _fadeBlackImg.color = new Color(0f, 0f, 0f, a);
            _fadeBlackImg.enabled = a > 0.004f;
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
            _fadeBlackImg = null;
            _videoRawImg = null;
            _subtitleText = null;
            _subtitleGroup = null;
        }

        private static RawImage CreateOverlayRawImage(Transform parent, string name, Texture tex, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform r = go.AddComponent<RectTransform>();
            StretchFull(r);
            RawImage img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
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

        private static AudioClip BuildPttMicClickClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.16f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float click = Mathf.Sin(2f * Mathf.PI * 1550f * t) * Mathf.Exp(-t * 62f) * 0.48f
                            + Mathf.Sin(2f * Mathf.PI * 420f * t) * Mathf.Exp(-t * 45f) * 0.32f;
                float burst = (Mathf.PerlinNoise(t * 2800f, 1.5f) - 0.5f) * Mathf.Exp(-t * 28f) * 0.34f;
                data[i] = Mathf.Clamp(click + burst, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_PTTClick", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildRadioStaticCracklesClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 3.8f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Sin(u * Mathf.PI);
                float hiss = (Mathf.PerlinNoise(t * 1950f, 4.1f) - 0.5f) * 0.24f;
                float carrier = Mathf.Sin(2f * Mathf.PI * 62f * t) * 0.05f;
                data[i] = Mathf.Clamp((hiss + carrier) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_RadioStatic", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildIncomingRadioSquelchClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.52f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float squelch = (Mathf.PerlinNoise(t * 3200f, 2.7f) - 0.5f) * Mathf.Exp(-t * 9f) * 0.52f;
                float beep = (t > 0.08f && t < 0.22f) ? Mathf.Sin(2f * Mathf.PI * 1040f * t) * 0.28f : 0f;
                data[i] = Mathf.Clamp(squelch + beep, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_IncomingSquelch", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildRescueConfirmToneClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.65f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float squelch = (Mathf.PerlinNoise(t * 2900f, 5.2f) - 0.5f) * Mathf.Exp(-t * 11f) * 0.42f;
                float tone1 = (t > 0.06f && t < 0.18f) ? Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.30f : 0f;
                float tone2 = (t > 0.22f && t < 0.42f) ? Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.32f : 0f;
                data[i] = Mathf.Clamp(squelch + tone1 + tone2, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_ConfirmTone", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildEndingChopperHopeClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 6.5f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Clamp01(t / 1.8f) * Mathf.Clamp01((1f - u) / 0.25f);
                float pad = (Mathf.Sin(2f * Mathf.PI * 146.8f * t) * 0.22f
                           + Mathf.Sin(2f * Mathf.PI * 220.0f * t) * 0.16f
                           + Mathf.Sin(2f * Mathf.PI * 293.7f * t) * 0.14f
                           + Mathf.Sin(2f * Mathf.PI * 370.0f * t) * 0.08f) * 0.75f;
                float bladePulse = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 7.5f * t), 3f);
                float rotor = (Mathf.Sin(2f * Mathf.PI * 64f * t) * 0.26f
                             + (Mathf.PerlinNoise(t * 280f, 8.2f) - 0.5f) * 0.18f) * bladePulse * Mathf.Clamp01((t - 1.2f) / 2.5f);
                data[i] = Mathf.Clamp((pad + rotor) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_ChopperHopeSwell", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMorningBreezeBirdsClip()
        {
            const int sr = 22050;
            int n = sr * 9;
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Clamp01(t / 1.4f) * Mathf.Clamp01((1f - u) / 0.18f);
                float breeze = (Mathf.PerlinNoise(t * 210f, 2.3f) - 0.5f) * 0.16f
                             + (Mathf.PerlinNoise(t * 95f, 7.1f) - 0.5f) * 0.12f;
                // Gentle distant morning bird chirps at ~1.6s, ~4.2s, ~6.8s
                float bird = 0f;
                float[] chirpStarts = { 1.4f, 1.72f, 4.1f, 4.38f, 6.7f };
                for (int c = 0; c < chirpStarts.Length; c++)
                {
                    float dt = t - chirpStarts[c];
                    if (dt >= 0f && dt < 0.18f)
                    {
                        float bu = dt / 0.18f;
                        float freq = 2650f + Mathf.Sin(bu * Mathf.PI * 2f) * 480f + c * 90f;
                        bird += Mathf.Sin(2f * Mathf.PI * freq * dt) * Mathf.Sin(bu * Mathf.PI) * 0.11f;
                    }
                }
                // Warm hopeful sunrise harmonic pad
                float pad = (Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.08f
                           + Mathf.Sin(2f * Mathf.PI * 293.7f * t) * 0.07f
                           + Mathf.Sin(2f * Mathf.PI * 392f * t) * 0.05f);
                data[i] = Mathf.Clamp((breeze + bird + pad) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Finale_MorningBreezeBirds", n, 1, sr, false);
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
            AudioClip clip = AudioClip.Create("VictoryMenu_HoverSFX", n, 1, sr, false);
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
            AudioClip clip = AudioClip.Create("VictoryMenu_ClickSFX", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

