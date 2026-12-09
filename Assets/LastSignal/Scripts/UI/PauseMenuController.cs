using System.Collections;
using System.Collections.Generic;
using LastSignal.Player;
using LastSignal.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastSignal.UI
{
    public class PauseMenuController : MonoBehaviour
    {
        public static PauseMenuController Instance { get; private set; }
        public static bool IsPaused { get; private set; }

        [Header("Scene Navigation")]
        public string mainMenuSceneName = "MainMenu";
        public float transitionFadeDuration = 0.50f;

        [Header("Text")]
        public string pauseTitleText = "PAUSED";

        private sealed class PauseButtonEntry
        {
            public RectTransform HitRect;
            public RectTransform VisualRect;
            public Text Label;
            public Image AccentBar;
            public float HoverBlend;
        }

        private GameObject _canvasRoot;
        private CanvasGroup _menuGroup;
        private CanvasGroup _blackFadeGroup;
        private readonly List<PauseButtonEntry> _buttons = new List<PauseButtonEntry>();

        private AudioSource _uiSfxAudio;
        private AudioClip _hoverClip;
        private AudioClip _clickClip;

        private bool _isTransitioning;
        private bool _usingKeyboardNav;
        private int _hoveredIndex = -1;
        private int _selectedIndex;

        private FirstPersonController _fpCtrl;
        private FirstPersonAxeController _fpAxe;
        private FirstPersonTorchController _fpTorch;
        private PlayerInteractor _fpInteractor;
        private FirstPersonLedgeClimb _fpLedge;
        private bool _wasFpCtrlEnabled;
        private bool _wasFpAxeEnabled;
        private bool _wasFpTorchEnabled;
        private bool _wasFpInteractorEnabled;
        private bool _wasFpLedgeEnabled;
        private CursorLockMode _savedCursorLock = CursorLockMode.Locked;
        private bool _savedCursorVisible;
        private readonly List<VideoPlayer> _pausedVideos = new List<VideoPlayer>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            IsPaused = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("LastSignal_PauseMenu");
            DontDestroyOnLoad(go);
            go.AddComponent<PauseMenuController>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            _uiSfxAudio = gameObject.AddComponent<AudioSource>();
            _uiSfxAudio.spatialBlend = 0f;
            _uiSfxAudio.playOnAwake = false;
            _uiSfxAudio.loop = false;
            _uiSfxAudio.ignoreListenerPause = true;

            _hoverClip = BuildMenuHoverClip();
            _clickClip = BuildMenuClickClip();

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this)
            {
                Instance = null;
                if (IsPaused)
                {
                    Time.timeScale = 1f;
                    AudioListener.pause = false;
                    IsPaused = false;
                }
            }
            CleanupMenuUI();
            if (_hoverClip != null) Destroy(_hoverClip);
            if (_clickClip != null) Destroy(_clickClip);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            IsPaused = false;
            _isTransitioning = false;
            _pausedVideos.Clear();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            CleanupMenuUI();
        }

        private void Update()
        {
            if (_isTransitioning) return;
            if (!IsGameplaySceneActive()) return;

            var kb = Keyboard.current;

            if (!IsPaused)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame && CanOpenPauseMenuNow())
                {
                    PauseGame();
                }
                return;
            }

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                PlayClickSfx();
                ResumeGame();
                return;
            }

            UpdatePauseMenuInteraction();
        }

        private bool IsGameplaySceneActive()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid()) return false;
            if (!string.IsNullOrEmpty(mainMenuSceneName) &&
                string.Equals(active.name, mainMenuSceneName, System.StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (FindFirstObjectByType<MainMenuController>() != null)
            {
                return false;
            }
            return true;
        }

        private static bool CanOpenPauseMenuNow()
        {
            if (CursedPriestAI.IsCaughtMenuActive) return false;
            if (RadioRescueFinaleCutscene.IsEndingScreenActive) return false;

            if (PrisonCellDoorLockpick.LastEscapeConsumedFrame == Time.frameCount) return false;
            PrisonCellDoorLockpick lockpick = FindFirstObjectByType<PrisonCellDoorLockpick>();
            if (lockpick != null && lockpick.IsLockpicking) return false;

            return true;
        }

        public void PauseGame()
        {
            if (IsPaused || _isTransitioning) return;

            IsPaused = true;
            _hoveredIndex = -1;
            _selectedIndex = 0;
            _usingKeyboardNav = false;

            _savedCursorLock = Cursor.lockState;
            _savedCursorVisible = Cursor.visible;

            _fpCtrl = FindFirstObjectByType<FirstPersonController>();
            if (_fpCtrl != null)
            {
                _fpAxe = _fpCtrl.GetComponent<FirstPersonAxeController>();
                _fpTorch = _fpCtrl.GetComponent<FirstPersonTorchController>();
                _fpInteractor = _fpCtrl.GetComponent<PlayerInteractor>();
                _fpLedge = _fpCtrl.GetComponent<FirstPersonLedgeClimb>();

                _wasFpCtrlEnabled = _fpCtrl.enabled;
                _wasFpAxeEnabled = _fpAxe != null && _fpAxe.enabled;
                _wasFpTorchEnabled = _fpTorch != null && _fpTorch.enabled;
                _wasFpInteractorEnabled = _fpInteractor != null && _fpInteractor.enabled;
                _wasFpLedgeEnabled = _fpLedge != null && _fpLedge.enabled;

                _fpCtrl.enabled = false;
                if (_fpAxe != null) _fpAxe.enabled = false;
                if (_fpTorch != null) _fpTorch.enabled = false;
                if (_fpInteractor != null) _fpInteractor.enabled = false;
                if (_fpLedge != null) _fpLedge.enabled = false;
            }

            _pausedVideos.Clear();
            VideoPlayer[] activeVps = FindObjectsByType<VideoPlayer>(FindObjectsSortMode.None);
            for (int i = 0; i < activeVps.Length; i++)
            {
                if (activeVps[i] != null && activeVps[i].isPlaying)
                {
                    activeVps[i].Pause();
                    _pausedVideos.Add(activeVps[i]);
                }
            }

            Time.timeScale = 0f;
            AudioListener.pause = true;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildPauseMenuUI();
            PlayHoverSfx();
        }

        public void ResumeGame()
        {
            if (!IsPaused || _isTransitioning) return;

            IsPaused = false;
            CleanupMenuUI();

            Time.timeScale = 1f;
            AudioListener.pause = false;

            for (int i = 0; i < _pausedVideos.Count; i++)
            {
                if (_pausedVideos[i] != null)
                {
                    _pausedVideos[i].Play();
                }
            }
            _pausedVideos.Clear();

            if (_fpCtrl != null)
            {
                _fpCtrl.enabled = _wasFpCtrlEnabled;
                if (_wasFpCtrlEnabled)
                {
                    _fpCtrl.SetCursorLock(true);
                }
                else
                {
                    Cursor.lockState = _savedCursorLock;
                    Cursor.visible = _savedCursorVisible;
                }
            }
            else
            {
                Cursor.lockState = _savedCursorLock;
                Cursor.visible = _savedCursorVisible;
            }

            if (_fpAxe != null) _fpAxe.enabled = _wasFpAxeEnabled;
            if (_fpTorch != null) _fpTorch.enabled = _wasFpTorchEnabled;
            if (_fpInteractor != null) _fpInteractor.enabled = _wasFpInteractorEnabled;
            if (_fpLedge != null) _fpLedge.enabled = _wasFpLedgeEnabled;
        }

        private void BuildPauseMenuUI()
        {
            CleanupMenuUI();

            _canvasRoot = new GameObject("LastSignal_PauseMenuCanvas");
            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 240;

            CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Font timesBold = ResolveTimesNewRomanFont(bold: true);
            Font timesRegular = ResolveTimesNewRomanFont(bold: false);

            GameObject backdropGo = new GameObject("Pause_Backdrop");
            backdropGo.transform.SetParent(_canvasRoot.transform, false);
            RectTransform bgRect = backdropGo.AddComponent<RectTransform>();
            StretchFull(bgRect);
            Image bgImg = backdropGo.AddComponent<Image>();
            bgImg.color = new Color(0.02f, 0.02f, 0.03f, 0.80f);
            bgImg.raycastTarget = false;

            _menuGroup = backdropGo.AddComponent<CanvasGroup>();
            _menuGroup.alpha = 0f;
            _menuGroup.blocksRaycasts = false;

            GameObject titleGo = new GameObject("Pause_Title");
            titleGo.transform.SetParent(backdropGo.transform, false);
            RectTransform titleRect = titleGo.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0.5f, 0.5f);
            titleRect.anchorMax = new Vector2(0.5f, 0.5f);
            titleRect.pivot = new Vector2(0.5f, 0.5f);
            titleRect.anchoredPosition = new Vector2(0f, 178f);
            titleRect.sizeDelta = new Vector2(900f, 92f);

            Text titleTxt = titleGo.AddComponent<Text>();
            titleTxt.font = timesBold;
            titleTxt.fontSize = 64;
            titleTxt.fontStyle = FontStyle.Bold;
            titleTxt.alignment = TextAnchor.MiddleCenter;
            titleTxt.color = Color.white;
            titleTxt.text = string.IsNullOrWhiteSpace(pauseTitleText) ? "PAUSED" : pauseTitleText;
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            titleTxt.verticalOverflow = VerticalWrapMode.Overflow;
            titleTxt.raycastTarget = false;

            Shadow titleShadow = titleGo.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.90f);
            titleShadow.effectDistance = new Vector2(3f, -3f);

            // Sleek crimson divider rule matching Main Menu & Credits
            GameObject divGo = new GameObject("Pause_Divider");
            divGo.transform.SetParent(backdropGo.transform, false);
            RectTransform divRect = divGo.AddComponent<RectTransform>();
            divRect.anchorMin = new Vector2(0.5f, 0.5f);
            divRect.anchorMax = new Vector2(0.5f, 0.5f);
            divRect.pivot = new Vector2(0.5f, 0.5f);
            divRect.anchoredPosition = new Vector2(0f, 108f);
            divRect.sizeDelta = new Vector2(360f, 2.5f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.color = new Color(0.88f, 0.14f, 0.14f, 0.85f);
            divImg.raycastTarget = false;

            _buttons.Clear();
            _buttons.Add(CreatePauseButton(backdropGo.transform, "Resume_Button", "Resume", new Vector2(0f, 14f), timesRegular, 48));
            _buttons.Add(CreatePauseButton(backdropGo.transform, "MainMenu_Button", "Main Menu", new Vector2(0f, -74f), timesRegular, 48));
            _buttons.Add(CreatePauseButton(backdropGo.transform, "ExitGame_Button", "Exit Game", new Vector2(0f, -162f), timesRegular, 48));

            GameObject hintGo = new GameObject("Pause_Hint");
            hintGo.transform.SetParent(backdropGo.transform, false);
            RectTransform hintRect = hintGo.AddComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0.5f, 0f);
            hintRect.anchorMax = new Vector2(0.5f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 46f);
            hintRect.sizeDelta = new Vector2(600f, 34f);

            Text hintTxt = hintGo.AddComponent<Text>();
            hintTxt.font = timesRegular;
            hintTxt.fontSize = 20;
            hintTxt.alignment = TextAnchor.MiddleCenter;
            hintTxt.color = new Color(0.85f, 0.85f, 0.88f, 0.62f);
            hintTxt.text = "Press [ESC] to Resume";
            hintTxt.raycastTarget = false;

            GameObject fadeGo = new GameObject("Pause_BlackTransition");
            fadeGo.transform.SetParent(_canvasRoot.transform, false);
            RectTransform fadeRect = fadeGo.AddComponent<RectTransform>();
            StretchFull(fadeRect);
            Image fadeImg = fadeGo.AddComponent<Image>();
            fadeImg.color = Color.black;
            fadeImg.raycastTarget = false;
            _blackFadeGroup = fadeGo.AddComponent<CanvasGroup>();
            _blackFadeGroup.alpha = 0f;
            _blackFadeGroup.blocksRaycasts = false;
        }

        private PauseButtonEntry CreatePauseButton(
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
            hitRect.sizeDelta = new Vector2(420f, 68f);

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
            shadow.effectColor = new Color(0f, 0f, 0f, 0.88f);
            shadow.effectDistance = new Vector2(2.2f, -2.2f);

            GameObject barGo = new GameObject("HoverAccentBar");
            barGo.transform.SetParent(visualGo.transform, false);
            RectTransform barRect = barGo.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0.5f, 0f);
            barRect.anchorMax = new Vector2(0.5f, 0f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.anchoredPosition = new Vector2(0f, 4f);
            barRect.sizeDelta = new Vector2(230f, 2.5f);

            Image barImg = barGo.AddComponent<Image>();
            barImg.color = new Color(0.88f, 0.14f, 0.14f, 0f);
            barImg.raycastTarget = false;

            return new PauseButtonEntry
            {
                HitRect = hitRect,
                VisualRect = visualRect,
                Label = txt,
                AccentBar = barImg,
                HoverBlend = 0f
            };
        }

        private void UpdatePauseMenuInteraction()
        {
            if (_canvasRoot == null) BuildPauseMenuUI();

            // Keep cursor cleanly unlocked while paused
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            if (_menuGroup != null && _menuGroup.alpha < 1f)
            {
                _menuGroup.alpha = Mathf.MoveTowards(_menuGroup.alpha, 1f, dt * 6.5f);
            }

            int activeHover = -1;
            bool clickedMouse = false;

            if (Mouse.current != null)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                for (int i = 0; i < _buttons.Count; i++)
                {
                    if (_buttons[i].HitRect != null &&
                        RectTransformUtility.RectangleContainsScreenPoint(_buttons[i].HitRect, mousePos, null))
                    {
                        activeHover = i;
                        break;
                    }
                }
                clickedMouse = Mouse.current.leftButton.wasPressedThisFrame;
            }

            bool keyboardConfirm = false;
            var kb = Keyboard.current;
            if (kb != null && _buttons.Count > 0)
            {
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
                {
                    _usingKeyboardNav = true;
                    _selectedIndex = (_selectedIndex + 1) % _buttons.Count;
                    PlayHoverSfx();
                }
                else if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
                {
                    _usingKeyboardNav = true;
                    _selectedIndex = (_selectedIndex - 1 + _buttons.Count) % _buttons.Count;
                    PlayHoverSfx();
                }

                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    keyboardConfirm = true;
                }
            }

            if (activeHover >= 0)
            {
                _usingKeyboardNav = false;
                if (activeHover != _hoveredIndex)
                {
                    _selectedIndex = activeHover;
                    PlayHoverSfx();
                }
            }
            _hoveredIndex = activeHover;

            int highlighted = activeHover >= 0 ? activeHover : (_usingKeyboardNav ? _selectedIndex : -1);
            Color normalCol = Color.white;
            Color hoverCol = new Color(0.88f, 0.14f, 0.14f, 1f);

            for (int i = 0; i < _buttons.Count; i++)
            {
                PauseButtonEntry entry = _buttons[i];
                bool isLit = (highlighted == i);
                entry.HoverBlend = Mathf.MoveTowards(entry.HoverBlend, isLit ? 1f : 0f, dt * 11f);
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
                TriggerAction(activeHover);
            }
            else if (keyboardConfirm && _selectedIndex >= 0 && _selectedIndex < _buttons.Count)
            {
                TriggerAction(_selectedIndex);
            }
        }

        private void TriggerAction(int index)
        {
            if (_isTransitioning) return;
            PlayClickSfx();

            switch (index)
            {
                case 0: // Resume
                    ResumeGame();
                    break;
                case 1: // Main Menu
                    StartCoroutine(ReturnToMainMenuRoutine());
                    break;
                case 2: // Exit Game
                    StartCoroutine(ExitGameRoutine());
                    break;
            }
        }

        private IEnumerator ReturnToMainMenuRoutine()
        {
            _isTransitioning = true;
            yield return FadeBlackRoutine(0f, 1f, transitionFadeDuration);

            Time.timeScale = 1f;
            AudioListener.pause = false;
            IsPaused = false;
            _pausedVideos.Clear();
            VillageItemRegistry.Clear();
            PrisonWakeSequenceController.ResetStaticPrisonPhase();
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
                Time.timeScale = 0f;
                AudioListener.pause = true;
                IsPaused = true;
                yield return FadeBlackRoutine(1f, 0f, 0.35f);
                _isTransitioning = false;
            }
        }

        private IEnumerator ExitGameRoutine()
        {
            _isTransitioning = true;
            yield return FadeBlackRoutine(0f, 1f, 0.42f);

            Time.timeScale = 1f;
            AudioListener.pause = false;
            IsPaused = false;

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator FadeBlackRoutine(float fromAlpha, float toAlpha, float duration)
        {
            if (_blackFadeGroup == null) yield break;
            float dur = Mathf.Max(0.05f, duration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                _blackFadeGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, u * u * (3f - 2f * u));
                yield return null;
            }
            _blackFadeGroup.alpha = toAlpha;
        }

        private void CleanupMenuUI()
        {
            _buttons.Clear();
            _menuGroup = null;
            _blackFadeGroup = null;
            if (_canvasRoot != null)
            {
                Destroy(_canvasRoot);
                _canvasRoot = null;
            }
        }

        private void PlayHoverSfx()
        {
            if (_uiSfxAudio != null && _hoverClip != null)
            {
                _uiSfxAudio.pitch = Random.Range(0.97f, 1.03f);
                _uiSfxAudio.PlayOneShot(_hoverClip, 0.72f);
            }
        }

        private void PlayClickSfx()
        {
            if (_uiSfxAudio != null && _clickClip != null)
            {
                _uiSfxAudio.pitch = 1f;
                _uiSfxAudio.PlayOneShot(_clickClip, 0.85f);
            }
        }

        private static void StretchFull(RectTransform rect)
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
            string path = bold
                ? "Assets/LastSignal/MainMenu/Fonts/TimesNewRomanBold.ttf"
                : "Assets/LastSignal/MainMenu/Fonts/TimesNewRoman.ttf";
            Font bundled = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(path);
            if (bundled != null) return bundled;
#endif
            Font osFont = Font.CreateDynamicFontFromOSFont(bold ? "Times New Roman Bold" : "Times New Roman", bold ? 64 : 48);
            if (osFont != null) return osFont;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            AudioClip clip = AudioClip.Create("PauseMenu_HoverSFX", n, 1, sr, false);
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
            AudioClip clip = AudioClip.Create("PauseMenu_ClickSFX", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
