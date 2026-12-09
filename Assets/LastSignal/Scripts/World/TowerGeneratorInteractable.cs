using System.Collections;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public class TowerGeneratorInteractable : MonoBehaviour, IInteractable
    {
        public enum GeneratorStage
        {
            Empty,
            PouringFuel,
            Fueled,
            CablePlugged,
            Running
        }

        [Header("Interaction Prompts")]
        public string addFuelPromptText = "ADD FUEL TO GENERATOR";
        public string connectCablePromptText = "CONNECT POWER CABLE TO GENERATOR";
        public float interactionRange = 3.2f;

        [Header("Visuals & Sockets")]
        public float pourDurationSeconds = 3.2f;
        public GameObject pouringFuelCanVisual;
        public GameObject cableStubVisual;
        public GameObject pluggedConnectorVisual;
        public Transform cableOutputSocket;
        public Transform engineVibrationTarget;
        public Light statusLight;

        [Header("Story Objectives")]
        public string addFuelObjectiveId = "add_fuel_generator";
        public string connectCableObjectiveId = "connect_cable_generator";
        public bool requireFuelCanCollected = true;

        [Header("Story Events (Optional)")]
        public UnityEvent onFuelPourStarted;
        public UnityEvent onGeneratorFueled;
        public UnityEvent onCableConnectedToGenerator;
        public UnityEvent onGeneratorStartedRunning;

        public GeneratorStage CurrentStage => _stage;
        public bool IsFueled => _stage >= GeneratorStage.Fueled;
        public bool IsCablePlugged => _stage >= GeneratorStage.CablePlugged;
        public bool IsRunning => _stage == GeneratorStage.Running;
        public float InteractionRange => interactionRange;

        private GeneratorStage _stage = GeneratorStage.Empty;
        private float _pourProgress;
        private Collider _col;
        private Vector3 _vibRestLocalPos;
        private bool _capturedVibRest;
        private FirstPersonController _fpCtrl;
        private FirstPersonAxeController _axeCtrl;
        private AudioSource _audio;
        private AudioSource _engineLoopAudio;
        private AudioClip _pourClip;
        private AudioClip _capLockClip;
        private AudioClip _plugClip;
        private AudioClip _engineLoopClip;
        private Texture2D _pixelTex;
        private GUIStyle _labelStyle;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
            if (pouringFuelCanVisual != null) pouringFuelCanVisual.SetActive(false);
            if (cableStubVisual != null) cableStubVisual.SetActive(false);
            if (pluggedConnectorVisual != null) pluggedConnectorVisual.SetActive(false);

            if (engineVibrationTarget != null)
            {
                _vibRestLocalPos = engineVibrationTarget.localPosition;
                _capturedVibRest = true;
            }

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.65f;
                _audio.minDistance = 1.8f;
                _audio.maxDistance = 24f;
                _audio.playOnAwake = false;
            }

            _engineLoopAudio = gameObject.AddComponent<AudioSource>();
            _engineLoopAudio.spatialBlend = 0.85f;
            _engineLoopAudio.minDistance = 2.5f;
            _engineLoopAudio.maxDistance = 38f;
            _engineLoopAudio.loop = true;
            _engineLoopAudio.playOnAwake = false;
            _engineLoopAudio.volume = 0.55f;

            _pourClip = BuildFuelPourClip(pourDurationSeconds);
            _capLockClip = BuildCapLockClip();
            _plugClip = BuildHeavyPlugClip();
            _engineLoopClip = BuildGeneratorHumLoopClip();

            _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();

            UpdateStatusLightVisual();
        }

        private void OnDestroy()
        {
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_pourClip != null) Destroy(_pourClip);
            if (_capLockClip != null) Destroy(_capLockClip);
            if (_plugClip != null) Destroy(_plugClip);
            if (_engineLoopClip != null) Destroy(_engineLoopClip);
        }

        private void Update()
        {
            if (_stage == GeneratorStage.Running && engineVibrationTarget != null && _capturedVibRest)
            {
                float vx = Mathf.Sin(Time.time * 74f) * 0.0022f;
                float vy = Mathf.Cos(Time.time * 92f) * 0.0016f;
                engineVibrationTarget.localPosition = _vibRestLocalPos + new Vector3(vx, vy, 0f);
            }
        }

        public bool CanInteract()
        {
            if (!enabled || !gameObject.activeInHierarchy) return false;

            if (_stage == GeneratorStage.Empty)
            {
                if (!requireFuelCanCollected) return true;
                bool objActive = IsObjectiveCurrently(addFuelObjectiveId);
                bool hasAll =
                    VillageItemRegistry.HasItem("power_cable") &&
                    VillageItemRegistry.HasItem("battery") &&
                    VillageItemRegistry.HasItem("fuel_can") &&
                    VillageItemRegistry.HasItem("electronic_fuse");
                return objActive || hasAll;
            }

            if (_stage == GeneratorStage.Fueled)
            {
                bool objActive = IsObjectiveCurrently(connectCableObjectiveId);
                bool hasCable = VillageItemRegistry.HasItem("power_cable");
                return objActive || hasCable || !requireFuelCanCollected;
            }

            return false;
        }

        public string GetPromptText()
        {
            if (_stage == GeneratorStage.Empty) return addFuelPromptText;
            if (_stage == GeneratorStage.Fueled) return connectCablePromptText;
            return string.Empty;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 0.65f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            _fpCtrl = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            if (_fpCtrl == null) _fpCtrl = FindFirstObjectByType<FirstPersonController>();

            _axeCtrl = interactor != null ? interactor.GetComponent<FirstPersonAxeController>() : null;
            if (_axeCtrl == null) _axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            if (_stage == GeneratorStage.Empty)
            {
                StartCoroutine(PourFuelRoutine());
            }
            else if (_stage == GeneratorStage.Fueled)
            {
                ConnectPowerCableToGenerator();
            }
        }

        public Vector3 GetCableSocketWorldPosition()
        {
            return cableOutputSocket != null
                ? cableOutputSocket.position
                : transform.position + Vector3.up * 0.65f;
        }

        public Vector3 GetCableOutwardDirection()
        {
            return cableOutputSocket != null
                ? cableOutputSocket.forward
                : -transform.right;
        }

        public void HideLooseCableStub()
        {
            if (cableStubVisual != null) cableStubVisual.SetActive(false);
        }

        public void StartGeneratorPowerOnline()
        {
            _stage = GeneratorStage.Running;
            UpdateStatusLightVisual();

            if (_engineLoopAudio != null && _engineLoopClip != null && !_engineLoopAudio.isPlaying)
            {
                _engineLoopAudio.clip = _engineLoopClip;
                _engineLoopAudio.Play();
            }

            onGeneratorStartedRunning?.Invoke();
        }

        private void ConnectPowerCableToGenerator()
        {
            _stage = GeneratorStage.CablePlugged;
            if (cableStubVisual != null) cableStubVisual.SetActive(true);
            if (pluggedConnectorVisual != null) pluggedConnectorVisual.SetActive(true);
            UpdateStatusLightVisual();

            if (_audio != null && _plugClip != null)
            {
                _audio.PlayOneShot(_plugClip, 0.92f);
            }

            if (_axeCtrl != null)
            {
                _axeCtrl.ShowLogToast("POWER CABLE CONNECTED TO GENERATOR - NOW RUN IT TO THE POWER BOX!", 3.4f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(connectCableObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(connectCableObjectiveId);
            }

            onCableConnectedToGenerator?.Invoke();
        }

        private IEnumerator PourFuelRoutine()
        {
            _stage = GeneratorStage.PouringFuel;
            _pourProgress = 0f;

            if (_fpCtrl != null) _fpCtrl.enabled = false;
            if (_axeCtrl != null) _axeCtrl.enabled = false;
            if (pouringFuelCanVisual != null) pouringFuelCanVisual.SetActive(true);

            if (_audio != null && _pourClip != null)
            {
                _audio.PlayOneShot(_pourClip, 0.88f);
            }

            onFuelPourStarted?.Invoke();

            float dur = Mathf.Max(0.8f, pourDurationSeconds);
            float elapsed = 0f;
            Quaternion startCanRot = pouringFuelCanVisual != null ? pouringFuelCanVisual.transform.localRotation : Quaternion.identity;

            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                _pourProgress = Mathf.Clamp01(elapsed / dur);

                if (pouringFuelCanVisual != null)
                {
                    float tilt = Mathf.Sin(_pourProgress * Mathf.PI) * 14f + Mathf.Sin(elapsed * 9f) * 1.8f;
                    pouringFuelCanVisual.transform.localRotation = startCanRot * Quaternion.Euler(0f, 0f, tilt);
                }

                yield return null;
            }

            if (pouringFuelCanVisual != null)
            {
                pouringFuelCanVisual.transform.localRotation = startCanRot;
                pouringFuelCanVisual.SetActive(false);
            }

            if (_audio != null && _capLockClip != null)
            {
                _audio.PlayOneShot(_capLockClip, 0.90f);
            }

            _stage = GeneratorStage.Fueled;
            _pourProgress = 1f;
            UpdateStatusLightVisual();

            if (_fpCtrl != null) _fpCtrl.enabled = true;
            if (_axeCtrl != null) _axeCtrl.enabled = true;

            if (_axeCtrl != null)
            {
                _axeCtrl.ShowLogToast("GENERATOR FUELED - CONNECT THE POWER CABLE [E]!", 3.2f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(addFuelObjectiveId))
            {
                if (!IsObjectiveCurrently(addFuelObjectiveId) && ObjectiveManager.Instance.objectives != null)
                {
                    int curIdx = ObjectiveManager.Instance.CurrentIndex;
                    for (int i = Mathf.Max(0, curIdx + 1); i < ObjectiveManager.Instance.objectives.Count; i++)
                    {
                        StoryObjective cand = ObjectiveManager.Instance.objectives[i];
                        if (cand != null && string.Equals(cand.id, addFuelObjectiveId, System.StringComparison.OrdinalIgnoreCase))
                        {
                            ObjectiveManager.Instance.StartObjectiveAt(i);
                            break;
                        }
                    }
                }

                ObjectiveManager.Instance.CompleteObjectiveById(addFuelObjectiveId);
            }

            onGeneratorFueled?.Invoke();
        }

        private static bool IsObjectiveCurrently(string id)
        {
            if (ObjectiveManager.Instance == null || string.IsNullOrEmpty(id)) return false;
            StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
            return cur != null && string.Equals(cur.id, id, System.StringComparison.OrdinalIgnoreCase);
        }

        private void UpdateStatusLightVisual()
        {
            if (statusLight == null) return;
            switch (_stage)
            {
                case GeneratorStage.Empty:
                case GeneratorStage.PouringFuel:
                    statusLight.color = new Color(1.0f, 0.24f, 0.14f);
                    break;
                case GeneratorStage.Fueled:
                    statusLight.color = new Color(1.0f, 0.72f, 0.18f);
                    break;
                case GeneratorStage.CablePlugged:
                    statusLight.color = new Color(0.45f, 0.86f, 1.0f);
                    break;
                case GeneratorStage.Running:
                    statusLight.color = new Color(0.24f, 1.0f, 0.42f);
                    break;
            }
        }

        private void OnGUI()
        {
            if (_stage != GeneratorStage.PouringFuel || _pixelTex == null) return;

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1.0f, 0.90f, 0.42f, 1f) }
                };
            }

            float w = 340f;
            float h = 64f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.64f;

            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.06f, 0.07f, 0.86f);
            GUI.DrawTexture(new Rect(x, y, w, h), _pixelTex);

            GUI.color = Color.white;
            int pct = Mathf.RoundToInt(_pourProgress * 100f);
            GUI.Label(new Rect(x, y + 8f, w, 24f), $"POURING FUEL INTO GENERATOR...  {pct}%", _labelStyle);

            Rect barBg = new Rect(x + 22f, y + 38f, w - 44f, 14f);
            GUI.color = new Color(0.18f, 0.20f, 0.22f, 0.95f);
            GUI.DrawTexture(barBg, _pixelTex);

            GUI.color = new Color(0.96f, 0.66f, 0.16f, 0.98f);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * _pourProgress, barBg.height), _pixelTex);

            GUI.color = prev;
        }

        private static AudioClip BuildFuelPourClip(float durationSec)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * Mathf.Clamp(durationSec, 1.0f, 5.0f));
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Clamp01(t * 6f) * Mathf.Clamp01((1f - u) * 8f);
                float glugRate = 6.8f + u * 2.4f;
                float glug = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * glugRate * t);
                float toneFreq = 260f + u * 220f + Mathf.Sin(2f * Mathf.PI * glugRate * t) * 55f;
                float bubble = Mathf.Sin(2f * Mathf.PI * toneFreq * t) * 0.26f * glug;
                float rush = (Mathf.PerlinNoise(t * 620f, 1.7f) - 0.5f) * 0.42f * glug;
                data[i] = Mathf.Clamp((bubble + rush) * env * 0.85f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("GeneratorFuelPour", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildCapLockClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.35f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float clunk = Mathf.Sin(2f * Mathf.PI * 185f * t) * Mathf.Exp(-t * 20f) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 34f) * 0.35f;
                data[i] = Mathf.Clamp(clunk, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("GeneratorFuelCapLock", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHeavyPlugClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.28f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float thud = Mathf.Sin(2f * Mathf.PI * 130f * t) * Mathf.Exp(-t * 22f) * 0.55f;
                float latch = Mathf.Sin(2f * Mathf.PI * 940f * t) * Mathf.Exp(-t * 42f) * 0.40f;
                data[i] = Mathf.Clamp(thud + latch, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("GeneratorCablePlug", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildGeneratorHumLoopClip()
        {
            const int sr = 22050;
            int n = sr * 2;
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float chug = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 13f * t);
                float engine = (Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.42f
                              + Mathf.Sin(2f * Mathf.PI * 104f * t) * 0.24f
                              + Mathf.Sin(2f * Mathf.PI * 156f * t) * 0.14f) * chug;
                float buzz = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.10f;
                data[i] = Mathf.Clamp((engine + buzz) * 0.72f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("GeneratorEngineLoop", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
