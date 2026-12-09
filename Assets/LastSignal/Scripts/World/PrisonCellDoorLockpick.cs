using System.Collections;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace LastSignal.World
{
    public class PrisonCellDoorLockpick : MonoBehaviour, IInteractable
    {
        public enum DoorState
        {
            Locked,
            Lockpicking,
            Opening,
            Open
        }

        [Header("Interaction")]
        public string promptText = "PICKLOCK CELL DOOR";
        public float interactionRange = 3.0f;

        [Header("Door Swing Settings")]
        public float openAngleDeg = 108f;
        public float openDurationSeconds = 1.45f;
        public Transform lockVisualPoint;

        [Header("3-Pin Lockpick Minigame")]
        [Range(1, 5)] public int totalPins = 3;
        public float baseNeedleSpeed = 1.05f;
        public float baseSweetHalfWidth = 0.135f;

        [Header("Story Objective")]
        public string picklockObjectiveId = "picklock_prison_cell";

        [Header("Story Events (Optional)")]
        public UnityEvent onLockpickStarted;
        public UnityEvent onDoorUnlockedAndOpened;

        public DoorState CurrentState => _state;
        public bool IsOpen => _state == DoorState.Open || _state == DoorState.Opening;
        public bool IsLockpicking => _state == DoorState.Lockpicking;
        public float InteractionRange => interactionRange;
        public static int LastEscapeConsumedFrame { get; private set; } = -1;

        private DoorState _state = DoorState.Locked;
        private Quaternion _closedWorldRot;
        private Vector3 _closedWorldPos;
        private bool _capturedClosedPose;
        private float _swingSign = 1f;
        private float _currentOpenAngle;

        // Lockpick minigame state
        private int _currentPin;
        private float _needlePos;        // 0..1
        private float _needleDir = 1f;   // +1 or -1
        private float _sweetCenter = 0.5f;
        private float _sweetHalfWidth = 0.135f;
        private float _needleSpeed = 1.05f;
        private float _feedbackTimer;
        private string _feedbackText = "";
        private Color _feedbackColor = Color.white;
        private float _shakeTimer;
        private int _startFrame;

        private FirstPersonController _fpCtrl;
        private FirstPersonAxeController _axeCtrl;
        private AudioSource _audio;
        private AudioClip _pinClickClip;
        private AudioClip _pinFailClip;
        private AudioClip _unlockOpenClip;

        private Texture2D _pixelTex;
        private GUIStyle _titleStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _pinLabelStyle;
        private GUIStyle _feedbackStyle;

        private void Awake()
        {
            CaptureClosedPose();
            ResolveLockVisualPoint();

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.65f;
                _audio.minDistance = 1.5f;
                _audio.maxDistance = 18f;
                _audio.playOnAwake = false;
            }

            _pinClickClip = BuildPinClickClip();
            _pinFailClip = BuildPinFailClip();
            _unlockOpenClip = BuildDoorCreakOpenClip();

            _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();
        }

        private void OnDestroy()
        {
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_pinClickClip != null) Destroy(_pinClickClip);
            if (_pinFailClip != null) Destroy(_pinFailClip);
            if (_unlockOpenClip != null) Destroy(_unlockOpenClip);
        }

        private void Update()
        {
            if (_state == DoorState.Lockpicking)
            {
                UpdateLockpickMinigame();
            }
            else if (_state == DoorState.Opening)
            {
                UpdateDoorOpening();
            }
        }

        public bool CanInteract()
        {
            return _state == DoorState.Locked && enabled && gameObject.activeInHierarchy;
        }

        public string GetPromptText()
        {
            return promptText;
        }

        public Vector3 GetInteractionCenter()
        {
            if (lockVisualPoint != null) return lockVisualPoint.position;

            Renderer r = GetComponent<Renderer>();
            if (r != null) return r.bounds.center;

            return transform.position + Vector3.up * 1.1f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            CaptureClosedPose();
            ComputeOutwardSwingDirection();

            _fpCtrl = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            if (_fpCtrl == null) _fpCtrl = FindFirstObjectByType<FirstPersonController>();

            _axeCtrl = interactor != null ? interactor.GetComponent<FirstPersonAxeController>() : null;
            if (_axeCtrl == null) _axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            if (_fpCtrl != null) _fpCtrl.enabled = false;
            if (_axeCtrl != null) _axeCtrl.enabled = false;

            _state = DoorState.Lockpicking;
            _startFrame = Time.frameCount;
            _currentPin = 0;
            _feedbackTimer = 0f;
            _shakeTimer = 0f;
            SetupPinChallenge(0);

            onLockpickStarted?.Invoke();
        }

        public void ResetToLockedClosed()
        {
            CaptureClosedPose();
            RestorePlayerControl();

            _state = DoorState.Locked;
            _currentOpenAngle = 0f;
            transform.position = _closedWorldPos;
            transform.rotation = _closedWorldRot;
            Physics.SyncTransforms();
        }

        public void UnlockAndOpenDoor()
        {
            CaptureClosedPose();
            ComputeOutwardSwingDirection();
            RestorePlayerControl();

            _state = DoorState.Opening;
            _currentOpenAngle = 0f;

            if (_audio != null && _unlockOpenClip != null)
            {
                _audio.spatialBlend = 0.25f;
                _audio.PlayOneShot(_unlockOpenClip, 0.90f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(picklockObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(picklockObjectiveId);
            }

            FirstPersonAxeController axe = _axeCtrl ?? FindFirstObjectByType<FirstPersonAxeController>();
            if (axe != null)
            {
                axe.ShowLogToast("CELL UNLOCKED - WATCH OUT FOR THE CURSED PRIEST!", 3.2f);
            }

            onDoorUnlockedAndOpened?.Invoke();
        }

        private void SetupPinChallenge(int pinIndex)
        {
            _currentPin = pinIndex;
            _needlePos = (pinIndex % 2 == 0) ? 0.08f : 0.92f;
            _needleDir = (pinIndex % 2 == 0) ? 1f : -1f;

            _needleSpeed = baseNeedleSpeed + pinIndex * 0.24f;
            _sweetHalfWidth = Mathf.Max(0.075f, baseSweetHalfWidth - pinIndex * 0.018f);

            float[] presetCenters = { 0.52f, 0.36f, 0.66f, 0.44f, 0.58f };
            float baseC = presetCenters[pinIndex % presetCenters.Length];
            _sweetCenter = Mathf.Clamp(baseC + Random.Range(-0.07f, 0.07f), 0.26f, 0.74f);
        }

        private void UpdateLockpickMinigame()
        {
            if (_feedbackTimer > 0f) _feedbackTimer -= Time.deltaTime;
            if (_shakeTimer > 0f) _shakeTimer -= Time.deltaTime;

            // Smooth ping-pong sweep across the tumbler bar
            _needlePos += _needleDir * _needleSpeed * Time.deltaTime;
            if (_needlePos >= 1f)
            {
                _needlePos = 1f;
                _needleDir = -1f;
            }
            else if (_needlePos <= 0f)
            {
                _needlePos = 0f;
                _needleDir = 1f;
            }

            // Ignore input on the exact frame [E] opened the minigame
            if (Time.frameCount <= _startFrame) return;

            // Cancel out anytime with [Esc] or Right-Click
            bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            bool cancelPressed =
                escPressed ||
                (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame);

            if (cancelPressed)
            {
                if (escPressed) LastEscapeConsumedFrame = Time.frameCount;
                _state = DoorState.Locked;
                RestorePlayerControl();
                return;
            }

            // Strike the pin with [Space], Left-Click, or [E]
            bool strikePressed =
                (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame)) ||
                (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);

            if (!strikePressed) return;

            float distFromSweet = Mathf.Abs(_needlePos - _sweetCenter);
            if (distFromSweet <= _sweetHalfWidth)
            {
                if (_audio != null && _pinClickClip != null)
                {
                    _audio.spatialBlend = 0f;
                    _audio.pitch = 0.94f + _currentPin * 0.09f;
                    _audio.PlayOneShot(_pinClickClip, 0.92f);
                }

                _currentPin++;
                if (_currentPin >= totalPins)
                {
                    UnlockAndOpenDoor();
                }
                else
                {
                    _feedbackText = $"PIN {_currentPin} SET!";
                    _feedbackColor = new Color(0.55f, 0.96f, 0.50f, 1f);
                    _feedbackTimer = 0.85f;
                    SetupPinChallenge(_currentPin);
                }
            }
            else
            {
                if (_audio != null && _pinFailClip != null)
                {
                    _audio.spatialBlend = 0f;
                    _audio.pitch = Random.Range(0.92f, 1.08f);
                    _audio.PlayOneShot(_pinFailClip, 0.78f);
                }

                _shakeTimer = 0.28f;
                _feedbackText = "SLIPPED - TIME THE GOLDEN ZONE!";
                _feedbackColor = new Color(1.0f, 0.42f, 0.32f, 1f);
                _feedbackTimer = 0.95f;
            }
        }

        private void UpdateDoorOpening()
        {
            float speed = openAngleDeg / Mathf.Max(0.25f, openDurationSeconds);
            _currentOpenAngle = Mathf.MoveTowards(_currentOpenAngle, openAngleDeg, speed * Time.deltaTime);

            float t = Mathf.Clamp01(_currentOpenAngle / Mathf.Max(1f, openAngleDeg));
            // Smooth ease-out heavy iron door swing
            float easedAngle = openAngleDeg * (1f - Mathf.Pow(1f - t, 2.4f));

            transform.position = _closedWorldPos;
            transform.rotation = Quaternion.AngleAxis(_swingSign * easedAngle, Vector3.up) * _closedWorldRot;
            Physics.SyncTransforms();

            if (t >= 0.999f)
            {
                _state = DoorState.Open;
            }
        }

        private void RestorePlayerControl()
        {
            if (_fpCtrl != null) _fpCtrl.enabled = true;
            if (_axeCtrl != null) _axeCtrl.enabled = true;
        }

        private void CaptureClosedPose()
        {
            if (_capturedClosedPose) return;
            _closedWorldPos = transform.position;
            _closedWorldRot = transform.rotation;
            _capturedClosedPose = true;
        }

        private void ResolveLockVisualPoint()
        {
            if (lockVisualPoint != null) return;

            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "Prison_LockWaypoint" ||
                    children[i].name == "Cube.020" ||
                    children[i].name == "Cube.018")
                {
                    lockVisualPoint = children[i];
                    if (children[i].name == "Prison_LockWaypoint") break;
                }
            }
        }

        private void ComputeOutwardSwingDirection()
        {
            Transform prisonRoot = transform;
            while (prisonRoot.parent != null && prisonRoot.name != "Temple_PrisonCage")
            {
                prisonRoot = prisonRoot.parent;
            }

            Renderer[] cellRends = prisonRoot.GetComponentsInChildren<Renderer>(true);
            if (cellRends.Length == 0)
            {
                _swingSign = 1f;
                return;
            }

            Bounds cellBounds = cellRends[0].bounds;
            for (int i = 1; i < cellRends.Length; i++) cellBounds.Encapsulate(cellRends[i].bounds);

            Renderer doorRend = GetComponent<Renderer>();
            Vector3 doorCenter = doorRend != null ? doorRend.bounds.center : (transform.position + transform.right * 0.5f);
            Vector3 outward = Vector3.ProjectOnPlane(doorCenter - cellBounds.center, Vector3.up);
            if (outward.sqrMagnitude < 0.001f)
            {
                _swingSign = 1f;
                return;
            }
            outward.Normalize();

            Vector3 hingeToCenter = Vector3.ProjectOnPlane(doorCenter - _closedWorldPos, Vector3.up);
            Vector3 plusSwing = Quaternion.AngleAxis(90f, Vector3.up) * hingeToCenter;
            Vector3 minusSwing = Quaternion.AngleAxis(-90f, Vector3.up) * hingeToCenter;

            _swingSign = Vector3.Dot(plusSwing, outward) >= Vector3.Dot(minusSwing, outward) ? 1f : -1f;
        }

        private void OnGUI()
        {
            if (_state != DoorState.Lockpicking || _pixelTex == null) return;

            EnsureGuiStyles();

            float panelW = 460f;
            float panelH = 212f;
            float shakeX = _shakeTimer > 0f ? Mathf.Sin(Time.time * 68f) * 9f * (_shakeTimer / 0.28f) : 0f;
            float px = (Screen.width - panelW) * 0.5f + shakeX;
            float py = Screen.height * 0.62f - panelH * 0.5f;

            GUI.depth = -250;
            Color prev = GUI.color;

            // Dark translucent backing panel with warm brass border
            GUI.color = new Color(0.05f, 0.06f, 0.07f, 0.90f);
            GUI.DrawTexture(new Rect(px, py, panelW, panelH), _pixelTex);

            GUI.color = new Color(0.95f, 0.78f, 0.22f, 0.85f);
            GUI.DrawTexture(new Rect(px, py, panelW, 3f), _pixelTex);
            GUI.DrawTexture(new Rect(px, py + panelH - 2f, panelW, 2f), _pixelTex);

            // Header
            GUI.color = Color.white;
            GUI.Label(new Rect(px, py + 12f, panelW, 28f), "PICKING CELL DOOR LOCK", _titleStyle);

            // Pin status pips
            float pipW = 104f;
            float pipH = 26f;
            float pipGap = 14f;
            float totalPipW = totalPins * pipW + (totalPins - 1) * pipGap;
            float pipStartX = px + (panelW - totalPipW) * 0.5f;
            float pipY = py + 48f;

            for (int i = 0; i < totalPins; i++)
            {
                Rect r = new Rect(pipStartX + i * (pipW + pipGap), pipY, pipW, pipH);
                bool solved = i < _currentPin;
                bool active = i == _currentPin;

                GUI.color = solved
                    ? new Color(0.24f, 0.72f, 0.34f, 0.95f)
                    : (active ? new Color(0.92f, 0.72f, 0.16f, 0.92f) : new Color(0.22f, 0.24f, 0.28f, 0.85f));
                GUI.DrawTexture(r, _pixelTex);

                GUI.color = Color.white;
                string label = solved ? $"PIN {i + 1} OK" : $"PIN {i + 1}";
                GUI.Label(r, label, _pinLabelStyle);
            }

            // Lockpick tumbler track bar
            float barX = px + 34f;
            float barY = py + 96f;
            float barW = panelW - 68f;
            float barH = 28f;

            GUI.color = new Color(0.14f, 0.16f, 0.19f, 0.98f);
            GUI.DrawTexture(new Rect(barX, barY, barW, barH), _pixelTex);

            // Golden sweet-spot zone
            float sweetStart = Mathf.Clamp01(_sweetCenter - _sweetHalfWidth);
            float sweetEnd = Mathf.Clamp01(_sweetCenter + _sweetHalfWidth);
            float sx = barX + sweetStart * barW;
            float sw = (sweetEnd - sweetStart) * barW;

            GUI.color = new Color(0.98f, 0.78f, 0.16f, 0.86f);
            GUI.DrawTexture(new Rect(sx, barY + 2f, sw, barH - 4f), _pixelTex);

            // Bright sweet-spot center guide line
            float centerX = barX + _sweetCenter * barW;
            GUI.color = new Color(1f, 0.96f, 0.72f, 0.95f);
            GUI.DrawTexture(new Rect(centerX - 1f, barY, 2f, barH), _pixelTex);

            // Moving steel lockpick needle
            float needleX = barX + _needlePos * barW;
            bool insideSweet = Mathf.Abs(_needlePos - _sweetCenter) <= _sweetHalfWidth;
            GUI.color = insideSweet ? new Color(0.45f, 1.0f, 0.48f, 1f) : new Color(0.96f, 0.97f, 1.0f, 1f);
            GUI.DrawTexture(new Rect(needleX - 3.5f, barY - 6f, 7f, barH + 12f), _pixelTex);

            // Live feedback text
            if (_feedbackTimer > 0f && !string.IsNullOrEmpty(_feedbackText))
            {
                GUI.color = _feedbackColor;
                GUI.Label(new Rect(px, barY + 38f, panelW, 24f), _feedbackText, _feedbackStyle);
            }

            // Controls hint
            GUI.color = new Color(0.84f, 0.86f, 0.90f, 0.92f);
            GUI.Label(new Rect(px, py + panelH - 36f, panelW, 24f),
                "[SPACE] or [CLICK] Lock Pin   |   [ESC] Cancel", _hintStyle);

            GUI.color = prev;
        }

        private void EnsureGuiStyles()
        {
            if (_titleStyle != null) return;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.86f, 0.30f, 1f) }
            };
            _pinLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            _feedbackStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.86f, 0.88f, 0.92f, 1f) }
            };
        }

        private static AudioClip BuildPinClickClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.14f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float ping = Mathf.Sin(2f * Mathf.PI * 1680f * t) * Mathf.Exp(-t * 48f) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * 2840f * t) * Mathf.Exp(-t * 62f) * 0.35f;
                float snap = Mathf.Sin(2f * Mathf.PI * 420f * t) * Mathf.Exp(-t * 55f) * 0.35f;
                data[i] = Mathf.Clamp(ping + snap, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("LockpickPinClick", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPinFailClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.22f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float clink = (Mathf.Sin(2f * Mathf.PI * 310f * t) + Mathf.Sin(2f * Mathf.PI * 347f * t)) * 0.35f * Mathf.Exp(-t * 18f);
                float scrape = (Mathf.PerlinNoise(t * 480f, 3.1f) - 0.5f) * 0.45f * Mathf.Exp(-t * 24f);
                data[i] = Mathf.Clamp(clink + scrape, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("LockpickSlip", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildDoorCreakOpenClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.45f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Heavy iron bolt clunk in first 0.18s
                float bolt = (Mathf.Sin(2f * Mathf.PI * 190f * t) + Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.5f)
                             * Mathf.Exp(-t * 22f) * 0.60f;
                // Eerie rusty hinge creak from 0.18s to 1.35s
                float creakEnv = Mathf.Clamp01((t - 0.16f) * 6f) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) * 1.8f);
                float creakFreq = 340f + Mathf.Sin(t * 7.5f) * 55f + t * 90f;
                float creak = (Mathf.Sin(2f * Mathf.PI * creakFreq * t) * 0.26f
                             + Mathf.Sin(2f * Mathf.PI * (creakFreq * 2.02f) * t) * 0.14f) * creakEnv;
                data[i] = Mathf.Clamp(bolt + creak, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PrisonDoorCreakOpen", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

