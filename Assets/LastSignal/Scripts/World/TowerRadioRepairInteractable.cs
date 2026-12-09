using System.Collections;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public class TowerRadioRepairInteractable : MonoBehaviour, IInteractable
    {
        [Header("Interaction")]
        public string repairPromptText = "REPAIR RADIO & INSTALL BATTERY";
        public string callForHelpPromptText = "CALL FOR HELP";
        public float interactionRange = 3.5f;
        public float repairDurationSeconds = 4.2f;

        [Header("Scene Links")]
        public TowerPowerBoxInteractable powerBox;
        public RadioRescueFinaleCutscene rescueCutscene;
        public GameObject installedBatteryVisual;
        public Light radioStatusLight;

        [Header("Story Objectives")]
        public string repairObjectiveId = "repair_tower_radio";
        public string callForHelpObjectiveId = "call_for_help_radio";
        public bool requireTowerPowerRestored = true;

        [Header("Story Events (Optional)")]
        public UnityEvent onRepairStarted;
        public UnityEvent onRadioRepaired;
        public UnityEvent onCallForHelpTriggered;

        public bool IsRepairing => _isRepairing;
        public bool IsRepaired => _isRepaired;
        public bool HasCalledForHelp => _hasCalledForHelp;
        public float InteractionRange => interactionRange;

        private bool _isRepairing;
        private bool _isRepaired;
        private bool _hasCalledForHelp;
        private float _progress;
        private Collider _col;
        private FirstPersonController _fpCtrl;
        private FirstPersonAxeController _axeCtrl;
        private AudioSource _audio;
        private AudioSource _carrierLoopAudio;
        private AudioClip _batteryThudClip;
        private AudioClip _wrenchSparkClip;
        private AudioClip _signalLockClip;
        private AudioClip _carrierLoopClip;
        private Texture2D _pixelTex;
        private GUIStyle _titleStyle;
        private GUIStyle _subStyle;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
            if (installedBatteryVisual != null) installedBatteryVisual.SetActive(false);

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.65f;
                _audio.minDistance = 1.8f;
                _audio.maxDistance = 24f;
                _audio.playOnAwake = false;
            }

            _carrierLoopAudio = gameObject.AddComponent<AudioSource>();
            _carrierLoopAudio.spatialBlend = 0.85f;
            _carrierLoopAudio.minDistance = 2.0f;
            _carrierLoopAudio.maxDistance = 28f;
            _carrierLoopAudio.loop = true;
            _carrierLoopAudio.playOnAwake = false;
            _carrierLoopAudio.volume = 0.34f;

            _batteryThudClip = BuildBatteryInstallClip();
            _wrenchSparkClip = BuildTransceiverSparkClip();
            _signalLockClip = BuildRadioSignalLockClip();
            _carrierLoopClip = BuildOnlineRadioCarrierLoop();

            _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();
        }

        private void Start()
        {
            if (powerBox == null) powerBox = FindFirstObjectByType<TowerPowerBoxInteractable>();
            if (rescueCutscene == null) rescueCutscene = GetComponent<RadioRescueFinaleCutscene>() ?? FindFirstObjectByType<RadioRescueFinaleCutscene>();
        }

        private void OnDestroy()
        {
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_batteryThudClip != null) Destroy(_batteryThudClip);
            if (_wrenchSparkClip != null) Destroy(_wrenchSparkClip);
            if (_signalLockClip != null) Destroy(_signalLockClip);
            if (_carrierLoopClip != null) Destroy(_carrierLoopClip);
        }

        public bool CanInteract()
        {
            if (_isRepairing || _hasCalledForHelp || !enabled || !gameObject.activeInHierarchy) return false;

            if (_isRepaired)
            {
                return true;
            }

            if (!requireTowerPowerRestored) return true;

            if (powerBox == null) powerBox = FindFirstObjectByType<TowerPowerBoxInteractable>();
            if (powerBox != null && powerBox.IsPowerRestored) return true;

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(repairObjectiveId))
            {
                StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                if (cur != null && string.Equals(cur.id, repairObjectiveId, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public string GetPromptText()
        {
            return _isRepaired ? callForHelpPromptText : repairPromptText;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 1.05f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            _fpCtrl = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            if (_fpCtrl == null) _fpCtrl = FindFirstObjectByType<FirstPersonController>();

            _axeCtrl = interactor != null ? interactor.GetComponent<FirstPersonAxeController>() : null;
            if (_axeCtrl == null) _axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            if (!_isRepaired)
            {
                StartCoroutine(RepairRadioRoutine());
            }
            else
            {
                TriggerCallForHelpFinale();
            }
        }

        public void ForceRepairedReadyToCallHelp()
        {
            _isRepairing = false;
            _isRepaired = true;
            _hasCalledForHelp = false;
            if (installedBatteryVisual != null) installedBatteryVisual.SetActive(true);
            if (radioStatusLight != null)
            {
                radioStatusLight.color = new Color(0.24f, 1.0f, 0.54f);
                radioStatusLight.intensity = Mathf.Max(radioStatusLight.intensity, 180f);
            }
            if (_carrierLoopAudio != null && _carrierLoopClip != null && !_carrierLoopAudio.isPlaying)
            {
                _carrierLoopAudio.clip = _carrierLoopClip;
                _carrierLoopAudio.Play();
            }
        }

        private void TriggerCallForHelpFinale()
        {
            _hasCalledForHelp = true;

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(callForHelpObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(callForHelpObjectiveId);
            }

            if (rescueCutscene == null)
            {
                rescueCutscene = GetComponent<RadioRescueFinaleCutscene>() ?? FindFirstObjectByType<RadioRescueFinaleCutscene>();
            }

            onCallForHelpTriggered?.Invoke();

            if (rescueCutscene != null)
            {
                rescueCutscene.BeginRescueCutscene();
            }
            else
            {
                Debug.LogWarning("RadioRescueFinaleCutscene component not found.");
            }
        }

        private IEnumerator RepairRadioRoutine()
        {
            _isRepairing = true;
            _progress = 0f;

            if (_fpCtrl != null) _fpCtrl.enabled = false;
            if (_axeCtrl != null) _axeCtrl.enabled = false;
            onRepairStarted?.Invoke();

            float dur = Mathf.Max(1.5f, repairDurationSeconds);
            float elapsed = 0f;
            bool playedBattery = false;
            bool playedSpark = false;
            bool playedLock = false;

            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                _progress = Mathf.Clamp01(elapsed / dur);

                if (!playedBattery && _progress >= 0.22f)
                {
                    playedBattery = true;
                    if (installedBatteryVisual != null) installedBatteryVisual.SetActive(true);
                    if (_audio != null && _batteryThudClip != null) _audio.PlayOneShot(_batteryThudClip, 0.90f);
                }

                if (!playedSpark && _progress >= 0.50f)
                {
                    playedSpark = true;
                    if (_audio != null && _wrenchSparkClip != null) _audio.PlayOneShot(_wrenchSparkClip, 0.88f);
                }

                if (!playedLock && _progress >= 0.80f)
                {
                    playedLock = true;
                    if (_audio != null && _signalLockClip != null) _audio.PlayOneShot(_signalLockClip, 0.92f);
                }

                yield return null;
            }

            _isRepairing = false;
            _isRepaired = true;
            _progress = 1f;

            if (installedBatteryVisual != null) installedBatteryVisual.SetActive(true);

            if (radioStatusLight != null)
            {
                radioStatusLight.color = new Color(0.24f, 1.0f, 0.54f);
                radioStatusLight.intensity = Mathf.Max(radioStatusLight.intensity, 180f);
            }

            if (_carrierLoopAudio != null && _carrierLoopClip != null && !_carrierLoopAudio.isPlaying)
            {
                _carrierLoopAudio.clip = _carrierLoopClip;
                _carrierLoopAudio.Play();
            }

            if (_fpCtrl != null) _fpCtrl.enabled = true;
            if (_axeCtrl != null) _axeCtrl.enabled = true;

            if (_axeCtrl != null)
            {
                _axeCtrl.ShowLogToast("RADIO REPAIRED - PRESS [E] TO CALL FOR HELP!", 4.2f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(repairObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(repairObjectiveId);
            }

            onRadioRepaired?.Invoke();
        }

        private void OnGUI()
        {
            if (!_isRepairing || _pixelTex == null) return;

            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.42f, 1.0f, 0.62f, 1f) }
                };
            }
            if (_subStyle == null)
            {
                _subStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.86f, 0.92f, 0.88f, 0.95f) }
                };
            }

            string phaseText = _progress < 0.35f
                ? "INSTALLING 12V BATTERY INTO TRANSCEIVER..."
                : (_progress < 0.72f
                    ? "RECONNECTING AMPFILTER & ANTENNA LEADS..."
                    : "CALIBRATING EMERGENCY FREQUENCY...");

            float w = 390f;
            float h = 82f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.64f;

            Color prev = GUI.color;
            GUI.color = new Color(0.04f, 0.06f, 0.05f, 0.88f);
            GUI.DrawTexture(new Rect(x, y, w, h), _pixelTex);

            GUI.color = Color.white;
            int pct = Mathf.RoundToInt(_progress * 100f);
            GUI.Label(new Rect(x, y + 7f, w, 22f), $"REPAIRING MILITARY RADIO...  {pct}%", _titleStyle);
            GUI.Label(new Rect(x, y + 29f, w, 18f), phaseText, _subStyle);

            Rect barBg = new Rect(x + 22f, y + 54f, w - 44f, 14f);
            GUI.color = new Color(0.16f, 0.22f, 0.18f, 0.95f);
            GUI.DrawTexture(barBg, _pixelTex);

            GUI.color = new Color(0.24f, 0.96f, 0.50f, 0.98f);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * _progress, barBg.height), _pixelTex);

            GUI.color = prev;
        }

        private static AudioClip BuildBatteryInstallClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.36f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float thud = Mathf.Sin(2f * Mathf.PI * 120f * t) * Mathf.Exp(-t * 18f) * 0.58f;
                float click = t > 0.12f
                    ? Mathf.Sin(2f * Mathf.PI * 1080f * (t - 0.12f)) * Mathf.Exp(-(t - 0.12f) * 45f) * 0.40f
                    : 0f;
                data[i] = Mathf.Clamp(thud + click, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RadioBatteryInstall", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildTransceiverSparkClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.55f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float clink1 = Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 42f) * 0.35f;
                float clink2 = t > 0.22f
                    ? Mathf.Sin(2f * Mathf.PI * 1380f * (t - 0.22f)) * Mathf.Exp(-(t - 0.22f) * 38f) * 0.35f
                    : 0f;
                float staticBurst = (Mathf.PerlinNoise(t * 1100f, 3.1f) - 0.5f) * 0.42f
                                  * Mathf.Clamp01(t * 8f) * Mathf.Exp(-t * 6.5f);
                data[i] = Mathf.Clamp(clink1 + clink2 + staticBurst, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RadioTransceiverRepair", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildRadioSignalLockClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.95f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float sweep = Mathf.Sin(2f * Mathf.PI * (420f + t * 520f) * t) * Mathf.Exp(-t * 3.8f) * 0.24f;
                float env = 0f;
                if (t >= 0.20f && t < 0.30f) env = 1f;
                else if (t >= 0.38f && t < 0.48f) env = 1f;
                else if (t >= 0.56f && t < 0.84f) env = 1f;
                float beep = Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.36f * env;
                data[i] = Mathf.Clamp(sweep + beep, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RadioSignalLock", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildOnlineRadioCarrierLoop()
        {
            const int sr = 22050;
            int n = sr * 3;
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float hum = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.08f
                          + Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.04f;
                float softStatic = (Mathf.PerlinNoise(t * 780f, 7.3f) - 0.5f) * 0.09f;
                float ping = (t >= 0.15f && t < 0.30f)
                    ? Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Sin((t - 0.15f) / 0.15f * Mathf.PI) * 0.20f
                    : 0f;
                data[i] = Mathf.Clamp(hum + softStatic + ping, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RadioOnlineCarrierLoop", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

