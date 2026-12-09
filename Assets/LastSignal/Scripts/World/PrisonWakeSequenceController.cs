using System.Collections;
using System.Collections.Generic;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace LastSignal.World
{
    public class PrisonWakeSequenceController : MonoBehaviour
    {
        public static PrisonWakeSequenceController Instance { get; private set; }

        public static bool HasEnteredPrison { get; private set; }

        public static bool IsPlayingPrisonWakeCutscene { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticStateOnReload()
        {
            Instance = null;
            HasEnteredPrison = false;
            IsPlayingPrisonWakeCutscene = false;
        }

        public static void ResetStaticPrisonPhase()
        {
            HasEnteredPrison = false;
            IsPlayingPrisonWakeCutscene = false;
        }

        [Header("Spawn Target Inside Temple Prison Cage")]
        public Transform wakeSpawnPoint;

        [Header("Scene References (Auto-Detected if Empty)")]
        public SleepBedInteractable sleepBed;
        public PrisonCellDoorLockpick cellDoorLockpick;

        [Header("Start Mode")]
        public bool startGameInPrison = false;

        [Header("Prison Wake-Up Cutscene (Eyes Open -> Confused -> 'I Need To Get Out!')")]
        public bool playPrisonWakeCutscene = true;
        public AudioClip prisonWakeVoiceOverClip;
        public AudioClip prisonWakeVoiceLine2Clip;
        [Range(0f, 1.5f)] public float prisonWakeVoiceVolume = 1.0f;
        public float prisonWakeVoiceStartDelay = 1.55f;
        public float prisonWakeCutsceneDuration = 7.8f;
        [TextArea(1, 3)]
        public string prisonWakeSubtitleLine1 = "Ugh... my head... Where am I?!";
        [TextArea(1, 3)]
        public string prisonWakeSubtitleLine2 = "I'm locked in a cage... I need to get out of here!";
        public int subtitleFontSize = 38;
        public Color subtitleColor = new Color(1.0f, 0.86f, 0.16f, 1f);

        [Header("Transition Timing")]
        public float blackHoldSeconds = 1.8f;
        public float wakeFadeInDuration = 2.8f;

        [Header("First Prison Objective")]
        public string prisonObjectiveId = "picklock_prison_cell";

        [Header("Story Events (Optional)")]
        public UnityEvent onWokeUpInPrison;

        public bool HasWokenInPrison => _hasTriggered;

        private bool _hasTriggered;
        private bool _subscribed;
        private bool _playingCutscene;
        private AudioSource _audio;
        private AudioSource _voiceAudio;
        private AudioClip _cageClangClip;
        private AudioClip _groggyGaspClip;

        private GameObject _uiCanvasRoot;
        private RawImage _fullBlackImg;
        private RawImage _upperEyelidImg;
        private RawImage _lowerEyelidImg;
        private Texture2D _upperEyelidTex;
        private Texture2D _lowerEyelidTex;
        private Text _subtitleText;
        private CanvasGroup _subtitleGroup;
        private Light _tempCellFillLight;
        private readonly List<Renderer> _hiddenPlayerRenderers = new List<Renderer>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }

            _voiceAudio = gameObject.AddComponent<AudioSource>();
            _voiceAudio.spatialBlend = 0f;
            _voiceAudio.playOnAwake = false;
            _voiceAudio.loop = false;

            _cageClangClip = BuildCageClangClip();
            _groggyGaspClip = BuildGroggyGaspClip();
        }

        private void Start()
        {
            if (cellDoorLockpick == null)
            {
                cellDoorLockpick = GetComponentInChildren<PrisonCellDoorLockpick>(true)
                    ?? FindFirstObjectByType<PrisonCellDoorLockpick>();
            }
            TrySubscribeToBed();

            if (startGameInPrison)
            {
                StartCoroutine(StartDirectlyInPrisonRoutine());
            }
        }

        private IEnumerator StartDirectlyInPrisonRoutine()
        {
            yield return null;
            if (IntroWakeCutsceneController.Instance != null)
            {
                IntroWakeCutsceneController.Instance.AbortCutsceneImmediate();
            }

            if (playPrisonWakeCutscene)
            {
                PreparePrisonStateUnderBlackout();
                BeginPrisonWakeCutsceneFromBlack();
            }
            else
            {
                WakeUpInPrisonImmediately();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsPlayingPrisonWakeCutscene = false;
            }
            if (_subscribed && sleepBed != null)
            {
                sleepBed.onScreenFullyBlack.RemoveListener(HandleBedFullyBlack);
            }
            CleanupPrisonCutsceneOverlay();
            CleanupTempCellLight();
            RestoreHiddenPlayerRenderers();
            if (_cageClangClip != null) Destroy(_cageClangClip);
            if (_groggyGaspClip != null) Destroy(_groggyGaspClip);
        }

        private void Update()
        {
            if (!_subscribed)
            {
                TrySubscribeToBed();
            }
        }

        private void TrySubscribeToBed()
        {
            if (_subscribed) return;
            if (sleepBed == null) sleepBed = FindFirstObjectByType<SleepBedInteractable>();
            if (sleepBed == null) return;

            sleepBed.onScreenFullyBlack.AddListener(HandleBedFullyBlack);
            _subscribed = true;
        }

        private void HandleBedFullyBlack()
        {
            if (_hasTriggered) return;

            CabinPriestAmbushCutscene ambush = CabinPriestAmbushCutscene.Instance
                ?? FindFirstObjectByType<CabinPriestAmbushCutscene>();
            if (ambush != null && ambush.enabled && ambush.playAfterCabinSleep && !ambush.HasPlayed)
            {
                ambush.BeginAmbushCutscene(handoffToPrison: true);
                return;
            }

            _hasTriggered = true;
            StartCoroutine(RunWakeInPrisonRoutine());
        }

        public void PreparePrisonStateUnderBlackout()
        {
            _hasTriggered = true;
            HasEnteredPrison = true;

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.TransitionToNight(0.25f);
            }

            StripPrePrisonGear();
            EnsureCellDoorClosedAndLocked();
            EnsurePlayerKeepsTorch();
            TeleportPlayerIntoCage();
            ActivatePrisonObjective();
        }

        public void BeginPrisonWakeCutsceneFromBlack()
        {
            if (_playingCutscene) return;
            if (!playPrisonWakeCutscene)
            {
                NotifyWokeUpInPrisonToast();
                return;
            }

            _playingCutscene = true;
            IsPlayingPrisonWakeCutscene = true;
            StartCoroutine(RunPrisonWakeCutsceneRoutine());
        }

        public void NotifyWokeUpInPrisonToast()
        {
            onWokeUpInPrison?.Invoke();
        }

        public void WakeUpInPrisonImmediately()
        {
            _hasTriggered = true;
            HasEnteredPrison = true;

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.TransitionToNight(0.35f);
            }

            StripPrePrisonGear();
            EnsureCellDoorClosedAndLocked();
            EnsurePlayerKeepsTorch();
            TeleportPlayerIntoCage();
            ActivatePrisonObjective();
            onWokeUpInPrison?.Invoke();
        }

        public void RestorePrisonCheckpoint()
        {
            _hasTriggered = true;
            HasEnteredPrison = true;

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.TransitionToNight(0.25f);
            }

            StripPrePrisonGear();
            VillageItemPickup.ResetAllTempleItems();
            EnsureCellDoorClosedAndLocked();
            EnsurePlayerKeepsTorch();
            TeleportPlayerIntoCage();

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(prisonObjectiveId))
            {
                ObjectiveManager.Instance.ResetFromObjectiveId(prisonObjectiveId);
            }

            FirstPersonAxeController axe = FindFirstObjectByType<FirstPersonAxeController>();
            if (axe != null)
            {
                axe.ShowLogToast("LAST CHECKPOINT LOADED - TEMPLE PRISON CELL", 3.5f);
            }
        }

        private IEnumerator RunWakeInPrisonRoutine()
        {
            if (_audio != null && _cageClangClip != null)
            {
                _audio.PlayOneShot(_cageClangClip, 0.55f);
            }

            if (IslandTimeOfDayController.Instance != null)
            {
                IslandTimeOfDayController.Instance.TransitionToNight(0.35f);
            }

            yield return new WaitForSeconds(Mathf.Max(0.4f, blackHoldSeconds));

            PreparePrisonStateUnderBlackout();

            if (playPrisonWakeCutscene)
            {
                if (sleepBed != null)
                {
                    sleepBed.ClearBlackoutImmediate();
                }
                BeginPrisonWakeCutsceneFromBlack();
                yield break;
            }

            if (sleepBed != null)
            {
                sleepBed.WakeUpFromBlack(wakeFadeInDuration);
            }

            yield return new WaitForSeconds(wakeFadeInDuration * 0.5f);
            NotifyWokeUpInPrisonToast();
        }

        private IEnumerator RunPrisonWakeCutsceneRoutine()
        {
            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            if (fp == null)
            {
                _playingCutscene = false;
                IsPlayingPrisonWakeCutscene = false;
                NotifyWokeUpInPrisonToast();
                yield break;
            }

            FirstPersonBodyView bodyView = fp.GetComponent<FirstPersonBodyView>();
            FirstPersonAxeController axeCtrl = fp.GetComponent<FirstPersonAxeController>();
            FirstPersonTorchController torchCtrl = fp.GetComponent<FirstPersonTorchController>();
            FirstPersonLedgeClimb ledgeCtrl = fp.GetComponent<FirstPersonLedgeClimb>();
            PlayerInteractor interactor = fp.GetComponent<PlayerInteractor>();
            Camera playerCam = fp.playerCamera != null ? fp.playerCamera : fp.GetComponentInChildren<Camera>();
            Transform camPivot = fp.cameraPivot != null
                ? fp.cameraPivot
                : (playerCam != null ? playerCam.transform.parent : null);

            if (camPivot == null)
            {
                _playingCutscene = false;
                IsPlayingPrisonWakeCutscene = false;
                NotifyWokeUpInPrisonToast();
                yield break;
            }

            bool wasAxeEnabled = axeCtrl != null && axeCtrl.enabled;
            bool wasTorchEnabled = torchCtrl != null && torchCtrl.enabled;
            bool wasLedgeEnabled = ledgeCtrl != null && ledgeCtrl.enabled;
            bool wasInteractorEnabled = interactor != null && interactor.enabled;
            float savedFov = playerCam != null ? playerCam.fieldOfView : 68f;
            float standEyeY = fp.standingEyeHeight > 0.5f ? fp.standingEyeHeight : 1.73f;
            float eyeFwd = fp.eyeForwardOffset;

            // Lock gameplay controls cleanly during the wake-up cutscene
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            fp.enabled = false;
            if (bodyView != null)
            {
                bodyView.SetThirdPersonPreview(false);
                bodyView.suppressBodyOffsetUpdates = true;
            }
            if (axeCtrl != null) axeCtrl.enabled = false;
            if (torchCtrl != null) torchCtrl.enabled = false;
            if (ledgeCtrl != null) ledgeCtrl.enabled = false;
            if (interactor != null) interactor.enabled = false;

            HidePlayerRenderers(fp);

            BuildPrisonCutsceneOverlay();
            SetBlackVeil(1f);
            SetEyelids(0f);

            Vector3 standPos = fp.transform.position;
            float baseYaw = fp.transform.eulerAngles.y;
            if (cellDoorLockpick != null)
            {
                Vector3 toDoor = Vector3.ProjectOnPlane(cellDoorLockpick.GetInteractionCenter() - standPos, Vector3.up);
                if (toDoor.sqrMagnitude > 0.04f)
                {
                    baseYaw = Quaternion.LookRotation(toDoor.normalized, Vector3.up).eulerAngles.y;
                }
            }
            fp.transform.rotation = Quaternion.Euler(0f, baseYaw, 0f);

            Vector3 standEyeWorld = standPos + Vector3.up * standEyeY + fp.transform.forward * eyeFwd;
            CreateTempCellFillLight(standPos + Vector3.up * 1.95f);

            float vStart1 = Mathf.Max(0.9f, prisonWakeVoiceStartDelay);
            bool hasLine1Audio = prisonWakeVoiceOverClip != null;
            bool hasLine2Audio = prisonWakeVoiceLine2Clip != null;

            float line1Dur;
            float line2Start;
            float line2Dur;
            float totalDur;

            if (hasLine1Audio && hasLine2Audio)
            {
                line1Dur = Mathf.Max(2.2f, prisonWakeVoiceOverClip.length);
                line2Start = vStart1 + line1Dur + 0.55f;
                line2Dur = Mathf.Max(2.4f, prisonWakeVoiceLine2Clip.length);
                totalDur = Mathf.Max(prisonWakeCutsceneDuration, line2Start + line2Dur + 0.75f);
            }
            else if (hasLine1Audio)
            {
                float clipLen = Mathf.Max(4.2f, prisonWakeVoiceOverClip.length);
                line1Dur = clipLen * 0.44f;
                line2Start = vStart1 + line1Dur + 0.20f;
                line2Dur = Mathf.Max(2.0f, clipLen - line1Dur - 0.15f);
                totalDur = Mathf.Max(prisonWakeCutsceneDuration, vStart1 + clipLen + 0.75f);
            }
            else
            {
                line1Dur = 2.4f;
                line2Start = vStart1 + 2.65f;
                line2Dur = 2.95f;
                totalDur = Mathf.Max(7.4f, prisonWakeCutsceneDuration);
            }

            // Camera choreography anchors inside Temple_PrisonCage
            Quaternion baseYawRot = Quaternion.Euler(0f, baseYaw, 0f);
            Vector3 slumpedEyeWorld = standPos + Vector3.up * Mathf.Max(0.72f, standEyeY - 0.56f) + fp.transform.forward * 0.08f;

            Quaternion rotGroggyStart = baseYawRot * Quaternion.Euler(22f, -10f, -15f);
            Quaternion rotLookLeftBars = baseYawRot * Quaternion.Euler(5f, -46f, -4f);
            Quaternion rotLookRightBars = baseYawRot * Quaternion.Euler(-4f, 40f, 3f);
            Quaternion rotLockOnDoor = baseYawRot * Quaternion.Euler(4f, 0f, 0f);

            bool playedGasp = false;
            bool playedVoice1 = false;
            bool playedVoice2 = false;

            float t = 0f;
            while (t < totalDur)
            {
                t += Time.deltaTime;
                float uTotal = Mathf.Clamp01(t / totalDur);

                // Subtle groggy breath as eyes crack open
                if (!playedGasp && t >= 0.45f)
                {
                    playedGasp = true;
                    if (_audio != null && _groggyGaspClip != null)
                    {
                        _audio.PlayOneShot(_groggyGaspClip, 0.55f);
                    }
                }

                if (!playedVoice1 && t >= vStart1)
                {
                    playedVoice1 = true;
                    if (prisonWakeVoiceOverClip != null && _voiceAudio != null)
                    {
                        _voiceAudio.Stop();
                        _voiceAudio.clip = prisonWakeVoiceOverClip;
                        _voiceAudio.volume = Mathf.Clamp(prisonWakeVoiceVolume, 0f, 1.5f);
                        _voiceAudio.Play();
                    }
                }

                // Optional Voiceover Line 2 MP3
                if (!playedVoice2 && hasLine2Audio && t >= line2Start)
                {
                    playedVoice2 = true;
                    if (prisonWakeVoiceLine2Clip != null && _voiceAudio != null)
                    {
                        _voiceAudio.Stop();
                        _voiceAudio.clip = prisonWakeVoiceLine2Clip;
                        _voiceAudio.volume = Mathf.Clamp(prisonWakeVoiceVolume, 0f, 1.5f);
                        _voiceAudio.Play();
                    }
                }

                float veilAlpha = 1f - SmootherStep(Mathf.Clamp01((t - 0.35f) / 1.10f));
                float eyelidOpen;
                if (t < 0.30f) eyelidOpen = 0f;
                else if (t < 1.35f) eyelidOpen = Mathf.Lerp(0f, 0.52f, SmootherStep((t - 0.30f) / 1.05f));
                else if (t < 1.70f) eyelidOpen = Mathf.Lerp(0.52f, 0.22f, SmoothStep((t - 1.35f) / 0.35f));
                else if (t < 2.60f) eyelidOpen = Mathf.Lerp(0.22f, 1.0f, SmootherStep((t - 1.70f) / 0.90f));
                else eyelidOpen = 1f;

                SetBlackVeil(veilAlpha);
                SetEyelids(eyelidOpen);

                float riseU = SmootherStep(Mathf.Clamp01((t - 0.95f) / 2.35f));
                Vector3 curPos = Vector3.Lerp(slumpedEyeWorld, standEyeWorld, riseU);
                float swayFade = 1f - SmootherStep(Mathf.Clamp01((uTotal - 0.78f) / 0.22f));
                curPos += fp.transform.right * (Mathf.Sin(t * 1.9f) * 0.016f * swayFade)
                        + Vector3.up * (Mathf.Sin(t * 2.5f) * 0.010f * swayFade);

                Quaternion curRot;
                float curFov = savedFov;

                float tLeftEnd = totalDur * 0.44f;
                float tRightEnd = totalDur * 0.72f;
                float tDoorEnd = totalDur * 0.90f;

                if (t < 1.35f)
                {
                    float u = SmootherStep(Mathf.Clamp01(t / 1.35f));
                    curRot = Quaternion.Slerp(rotGroggyStart, Quaternion.Slerp(rotGroggyStart, rotLookLeftBars, 0.25f), u);
                }
                else if (t < tLeftEnd)
                {
                    // Confused glance LEFT across the dark iron bars
                    float u = SmootherStep(Mathf.Clamp01((t - 1.35f) / Mathf.Max(0.4f, tLeftEnd - 1.35f)));
                    curRot = Quaternion.Slerp(Quaternion.Slerp(rotGroggyStart, rotLookLeftBars, 0.25f), rotLookLeftBars, u);
                }
                else if (t < tRightEnd)
                {
                    // Confused scan RIGHT across the moonlit Temple courtyard
                    float u = SmootherStep(Mathf.Clamp01((t - tLeftEnd) / Mathf.Max(0.4f, tRightEnd - tLeftEnd)));
                    curRot = Quaternion.Slerp(rotLookLeftBars, rotLookRightBars, u);
                }
                else if (t < tDoorEnd)
                {
                    float u = SmootherStep(Mathf.Clamp01((t - tRightEnd) / Mathf.Max(0.4f, tDoorEnd - tRightEnd)));
                    curRot = Quaternion.Slerp(rotLookRightBars, rotLockOnDoor, u);
                    curFov = Mathf.Lerp(savedFov, savedFov - 4.5f, Mathf.Sin(u * Mathf.PI * 0.85f));
                }
                else
                {
                    float u = SmootherStep(Mathf.Clamp01((t - tDoorEnd) / Mathf.Max(0.25f, totalDur - tDoorEnd)));
                    curRot = Quaternion.Slerp(rotLockOnDoor, baseYawRot, u);
                    curFov = Mathf.Lerp(savedFov - 2.0f, savedFov, u);
                }

                camPivot.position = curPos;
                camPivot.rotation = curRot;
                if (playerCam != null)
                {
                    playerCam.fieldOfView = curFov;
                    playerCam.transform.localPosition = Vector3.zero;
                    playerCam.transform.localRotation = Quaternion.identity;
                }

                if (_tempCellFillLight != null)
                {
                    float lightFade = 1f - SmootherStep(Mathf.Clamp01((t - (totalDur - 1.2f)) / 1.2f));
                    _tempCellFillLight.intensity = 18000f * lightFade;
                }

                UpdatePrisonWakeSubtitles(t, vStart1, vStart1 + line1Dur, line2Start, line2Start + line2Dur);

                yield return null;
            }

            CleanupPrisonCutsceneOverlay();
            CleanupTempCellLight();
            RestoreHiddenPlayerRenderers();

            camPivot.localPosition = new Vector3(0f, standEyeY, eyeFwd);
            camPivot.localRotation = Quaternion.identity;
            if (playerCam != null)
            {
                playerCam.fieldOfView = savedFov;
                playerCam.transform.localPosition = Vector3.zero;
                playerCam.transform.localRotation = Quaternion.identity;
            }

            if (bodyView != null) bodyView.suppressBodyOffsetUpdates = false;
            fp.TeleportTo(standPos, baseYaw, 0f);
            fp.RestoreFullStamina();
            fp.enabled = true;
            fp.SetCursorLock(true);

            if (axeCtrl != null) axeCtrl.enabled = wasAxeEnabled;
            if (torchCtrl != null) torchCtrl.enabled = wasTorchEnabled;
            if (ledgeCtrl != null) ledgeCtrl.enabled = wasLedgeEnabled;
            if (interactor != null) interactor.enabled = wasInteractorEnabled;

            _playingCutscene = false;
            IsPlayingPrisonWakeCutscene = false;

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(prisonObjectiveId))
            {
                ObjectiveManager.Instance.ResetFromObjectiveId(prisonObjectiveId);
            }

            NotifyWokeUpInPrisonToast();
        }

        private void UpdatePrisonWakeSubtitles(float t, float l1Start, float l1End, float l2Start, float l2End)
        {
            if (_subtitleText == null || _subtitleGroup == null) return;

            string text = string.Empty;
            float alpha = 0f;

            if (!string.IsNullOrWhiteSpace(prisonWakeSubtitleLine1) && t >= l1Start && t <= l1End)
            {
                text = prisonWakeSubtitleLine1;
                float fin = Mathf.Clamp01((t - l1Start) / 0.30f);
                float fout = Mathf.Clamp01((l1End - t) / 0.35f);
                alpha = SmoothStep(Mathf.Min(fin, fout));
            }
            else if (!string.IsNullOrWhiteSpace(prisonWakeSubtitleLine2) && t >= l2Start && t <= l2End)
            {
                text = prisonWakeSubtitleLine2;
                float fin = Mathf.Clamp01((t - l2Start) / 0.30f);
                float fout = Mathf.Clamp01((l2End - t) / 0.40f);
                alpha = SmoothStep(Mathf.Min(fin, fout));
            }

            _subtitleText.text = text;
            _subtitleText.color = subtitleColor;
            _subtitleGroup.alpha = alpha;
        }

        private static void StripPrePrisonGear()
        {
            FirstPersonAxeController axe = FindFirstObjectByType<FirstPersonAxeController>();
            if (axe != null)
            {
                axe.hasAxe = false;
                axe.axeEquipped = false;
                axe.firewoodCount = 0;
                axe.rabbitMeatCount = 0;
                axe.SetAxeVisible(false);
            }

            FirstPersonTorchController torch = FindFirstObjectByType<FirstPersonTorchController>();
            if (torch != null)
            {
                torch.hasLighter = false;
            }
        }

        private void EnsureCellDoorClosedAndLocked()
        {
            if (cellDoorLockpick == null)
            {
                cellDoorLockpick = GetComponentInChildren<PrisonCellDoorLockpick>(true)
                    ?? FindFirstObjectByType<PrisonCellDoorLockpick>();
            }
            if (cellDoorLockpick != null)
            {
                cellDoorLockpick.ResetToLockedClosed();
            }
        }

        private static void EnsurePlayerKeepsTorch()
        {
            FirstPersonTorchController torchCtrl = FindFirstObjectByType<FirstPersonTorchController>();
            if (torchCtrl != null && !torchCtrl.hasTorch)
            {
                torchCtrl.CollectTorch();
            }
        }

        private void TeleportPlayerIntoCage()
        {
            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            if (fp == null) return;

            Transform target = wakeSpawnPoint != null ? wakeSpawnPoint : transform;
            Vector3 spawnPos = target.position;
            float spawnYaw = target.eulerAngles.y;

            if (cellDoorLockpick != null)
            {
                Vector3 toDoor = Vector3.ProjectOnPlane(cellDoorLockpick.GetInteractionCenter() - spawnPos, Vector3.up);
                if (toDoor.sqrMagnitude > 0.04f)
                {
                    spawnYaw = Quaternion.LookRotation(toDoor.normalized, Vector3.up).eulerAngles.y;
                }
            }

            fp.TeleportTo(spawnPos, spawnYaw, 0f);
            fp.RestoreFullStamina();
        }

        private void ActivatePrisonObjective()
        {
            if (ObjectiveManager.Instance == null || string.IsNullOrEmpty(prisonObjectiveId)) return;
            var list = ObjectiveManager.Instance.objectives;
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null &&
                    string.Equals(list[i].id, prisonObjectiveId, System.StringComparison.OrdinalIgnoreCase))
                {
                    if (ObjectiveManager.Instance.CurrentIndex != i)
                    {
                        ObjectiveManager.Instance.StartObjectiveAt(i);
                    }
                    break;
                }
            }
        }

        private void BuildPrisonCutsceneOverlay()
        {
            CleanupPrisonCutsceneOverlay();

            _uiCanvasRoot = new GameObject("PrisonWake_FullScreenOverlay");
            Canvas canvas = _uiCanvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 165;

            CanvasScaler scaler = _uiCanvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _upperEyelidTex = BuildSoftEyelidTexture(topOpaque: true);
            _lowerEyelidTex = BuildSoftEyelidTexture(topOpaque: false);

            _upperEyelidImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "UpperEyelid", _upperEyelidTex, Color.white);
            _lowerEyelidImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "LowerEyelid", _lowerEyelidTex, Color.white);

            // Full-screen black wake veil
            _fullBlackImg = CreateOverlayRawImage(_uiCanvasRoot.transform, "WakeBlackVeil", null, Color.black);

            // Borderless Bold Yellow Times New Roman Subtitle
            GameObject subGo = new GameObject("PrisonWake_Subtitle");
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
            _subtitleText.fontStyle = FontStyle.Bold;
            _subtitleText.color = subtitleColor;
            _subtitleText.alignment = TextAnchor.MiddleCenter;
            _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitleText.raycastTarget = false;
            _subtitleText.text = string.Empty;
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

        private void CleanupPrisonCutsceneOverlay()
        {
            if (_uiCanvasRoot != null) { Destroy(_uiCanvasRoot); _uiCanvasRoot = null; }
            if (_upperEyelidTex != null) { Destroy(_upperEyelidTex); _upperEyelidTex = null; }
            if (_lowerEyelidTex != null) { Destroy(_lowerEyelidTex); _lowerEyelidTex = null; }
            _fullBlackImg = null;
            _upperEyelidImg = null;
            _lowerEyelidImg = null;
            _subtitleText = null;
            _subtitleGroup = null;
        }

        private void CreateTempCellFillLight(Vector3 worldPos)
        {
            CleanupTempCellLight();
            GameObject go = new GameObject("PrisonWake_TempMoonFill");
            go.transform.position = worldPos;
            _tempCellFillLight = go.AddComponent<Light>();
            _tempCellFillLight.type = LightType.Point;
            _tempCellFillLight.color = new Color(0.68f, 0.82f, 1.0f);
            _tempCellFillLight.range = 7.5f;
            _tempCellFillLight.shadows = LightShadows.None;
            go.AddComponent<HDAdditionalLightData>();
            _tempCellFillLight.lightUnit = LightUnit.Candela;
            _tempCellFillLight.intensity = 18000f;
        }

        private void CleanupTempCellLight()
        {
            if (_tempCellFillLight != null)
            {
                Destroy(_tempCellFillLight.gameObject);
                _tempCellFillLight = null;
            }
        }

        private void HidePlayerRenderers(FirstPersonController fp)
        {
            RestoreHiddenPlayerRenderers();
            if (fp == null) return;
            Renderer[] rends = fp.GetComponentsInChildren<Renderer>(true);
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

        private static RawImage CreateOverlayRawImage(Transform parent, string name, Texture tex, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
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

        private Font ResolveTimesNewRomanBoldFont()
        {
#if UNITY_EDITOR
            Font bundled = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/LastSignal/MainMenu/Fonts/TimesNewRomanBold.ttf");
            if (bundled != null) return bundled;
#endif
            Font osFont = Font.CreateDynamicFontFromOSFont("Times New Roman Bold", Mathf.Max(28, subtitleFontSize))
                       ?? Font.CreateDynamicFontFromOSFont("Times New Roman", Mathf.Max(28, subtitleFontSize));
            if (osFont != null) return osFont;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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

        private static AudioClip BuildCageClangClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.4f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 3.1f);
                float clang = Mathf.Sin(2f * Mathf.PI * 138f * t) * 0.45f
                            + Mathf.Sin(2f * Mathf.PI * 295f * t) * 0.32f
                            + Mathf.Sin(2f * Mathf.PI * 612f * t) * 0.18f;
                float hit = (Mathf.PerlinNoise(t * 260f, 1.4f) - 0.5f) * 0.5f * Mathf.Exp(-t * 28f);
                data[i] = Mathf.Clamp((clang * env + hit) * 0.65f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PrisonCageDoorClang", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildGroggyGaspClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.95f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.18f) * Mathf.Exp(-Mathf.Max(0f, t - 0.18f) * 3.8f);
                float breath = (Mathf.PerlinNoise(t * 950f, 4.7f) - 0.5f) * 0.42f;
                float groan = Mathf.Sin(2f * Mathf.PI * (128f - t * 24f) * t) * 0.22f;
                data[i] = Mathf.Clamp((breath + groan) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PrisonWake_GroggyBreath", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
