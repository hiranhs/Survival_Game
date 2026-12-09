using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public class SleepBedInteractable : MonoBehaviour, IInteractable
    {
        [Header("Interaction")]
        public string promptText = "SLEEP";
        public float interactionRange = 3.0f;

        [Header("Story Objective")]
        public string sleepObjectiveId = "sleep_in_bed";
        public bool requireObjectiveActive = true;

        [Header("Slow Blackout Sleep Transition")]
        public float fadeToBlackDuration = 3.6f;
        public float lieDownCameraDip = 0.24f;
        public float lieDownPitchDroop = 8f;

        [Header("Next Story Beat Hook")]
        public UnityEvent onSleepStarted;
        public UnityEvent onScreenFullyBlack;

        public float InteractionRange => interactionRange;
        public bool IsSleeping => _state != SleepState.Awake;
        public bool IsFullyBlack => _state == SleepState.FullyBlack;
        public float BlackoutAlpha => _blackAlpha;

        private enum SleepState
        {
            Awake,
            FadingToBlack,
            FullyBlack,
            FadingFromBlack
        }

        private SleepState _state = SleepState.Awake;
        private float _fadeTimer;
        private float _blackAlpha;
        private float _wakeFadeDuration = 2.0f;
        private Collider _col;
        private Texture2D _blackTex;

        private FirstPersonController _fpCtrl;
        private FirstPersonAxeController _axeCtrl;
        private Camera _cam;
        private Vector3 _camStartLocalPos;
        private Quaternion _camStartLocalRot;
        private bool _capturedCam;

        private AudioSource _audio;
        private AudioClip _bedRustleClip;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();

            _blackTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _blackTex.SetPixel(0, 0, Color.black);
            _blackTex.Apply();

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.7f;
                _audio.playOnAwake = false;
            }

            _bedRustleClip = BuildBedRustleClip();
        }

        private void OnDestroy()
        {
            if (_blackTex != null) Destroy(_blackTex);
            if (_bedRustleClip != null) Destroy(_bedRustleClip);
        }

        public bool CanInteract()
        {
            if (_state != SleepState.Awake || !enabled || !gameObject.activeInHierarchy) return false;

            if (requireObjectiveActive)
            {
                bool unlocked = false;

                if (ObjectiveManager.Instance != null)
                {
                    StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                    if (cur != null && string.Equals(cur.id, sleepObjectiveId, System.StringComparison.OrdinalIgnoreCase))
                    {
                        unlocked = true;
                    }
                }

                if (!unlocked)
                {
                    InteractiveCampfire campfire = FindFirstObjectByType<InteractiveCampfire>();
                    if (campfire != null && campfire.CurrentStage == InteractiveCampfire.CampfireStage.Finished)
                    {
                        unlocked = true;
                    }
                }

                if (!unlocked) return false;
            }

            return true;
        }

        public string GetPromptText()
        {
            return promptText;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 0.45f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            _fpCtrl = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            if (_fpCtrl == null) _fpCtrl = FindFirstObjectByType<FirstPersonController>();

            _axeCtrl = interactor != null ? interactor.GetComponent<FirstPersonAxeController>() : null;
            if (_axeCtrl == null) _axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            _cam = _fpCtrl != null ? _fpCtrl.GetComponentInChildren<Camera>() : Camera.main;
            if (_cam != null)
            {
                _camStartLocalPos = _cam.transform.localPosition;
                _camStartLocalRot = _cam.transform.localRotation;
                _capturedCam = true;
            }

            if (_fpCtrl != null) _fpCtrl.enabled = false;
            if (_axeCtrl != null) _axeCtrl.enabled = false;

            if (_audio != null && _bedRustleClip != null)
            {
                _audio.PlayOneShot(_bedRustleClip, 0.72f);
            }

            _state = SleepState.FadingToBlack;
            _fadeTimer = 0f;
            _blackAlpha = 0f;

            onSleepStarted?.Invoke();

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(sleepObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(sleepObjectiveId);
            }
        }

        public void ClearBlackoutImmediate()
        {
            _blackAlpha = 0f;
            _state = SleepState.Awake;
            if (_capturedCam && _cam != null)
            {
                _cam.transform.localPosition = _camStartLocalPos;
                _cam.transform.localRotation = _camStartLocalRot;
            }
        }

        public void WakeUpFromBlack(float fadeInDuration = 2.4f)
        {
            _wakeFadeDuration = Mathf.Max(0.25f, fadeInDuration);
            _fadeTimer = 0f;
            _state = SleepState.FadingFromBlack;

            if (_capturedCam && _cam != null)
            {
                _cam.transform.localPosition = _camStartLocalPos;
                _cam.transform.localRotation = _camStartLocalRot;
            }
        }

        private void Update()
        {
            if (_state == SleepState.FadingToBlack)
            {
                _fadeTimer += Time.deltaTime;
                float u = Mathf.Clamp01(_fadeTimer / Mathf.Max(0.25f, fadeToBlackDuration));
                float eased = u * u * (3f - 2f * u);
                _blackAlpha = eased;

                if (_capturedCam && _cam != null)
                {
                    _cam.transform.localPosition = _camStartLocalPos - Vector3.up * (lieDownCameraDip * eased);
                    _cam.transform.localRotation = _camStartLocalRot * Quaternion.Euler(lieDownPitchDroop * eased, 0f, 0f);
                }

                if (u >= 1f)
                {
                    _blackAlpha = 1f;
                    _state = SleepState.FullyBlack;
                    onScreenFullyBlack?.Invoke();
                }
            }
            else if (_state == SleepState.FadingFromBlack)
            {
                _fadeTimer += Time.deltaTime;
                float u = Mathf.Clamp01(_fadeTimer / Mathf.Max(0.25f, _wakeFadeDuration));
                float eased = u * u * (3f - 2f * u);
                _blackAlpha = 1f - eased;

                if (u >= 1f)
                {
                    _blackAlpha = 0f;
                    _state = SleepState.Awake;
                    if (_fpCtrl != null) _fpCtrl.enabled = true;
                    if (_axeCtrl != null) _axeCtrl.enabled = true;
                }
            }
        }

        private void OnGUI()
        {
            if (_blackAlpha <= 0.001f || _blackTex == null) return;

            GUI.depth = -1000;
            Color prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _blackAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _blackTex);
            GUI.color = prev;
        }

        private static AudioClip BuildBedRustleClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.85f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.85f));
                float cloth = (Mathf.PerlinNoise(t * 75f, 3.2f) - 0.5f) * 0.42f;
                float creak = Mathf.Sin(2f * Mathf.PI * (82f - t * 14f) * t) * 0.14f * Mathf.Exp(-t * 2.4f);
                data[i] = Mathf.Clamp((cloth + creak) * env * 0.7f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("BedSleepRustle", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

