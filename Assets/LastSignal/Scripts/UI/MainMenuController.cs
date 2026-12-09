using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastSignal.UI
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Scene Navigation")]
        public string gameplaySceneName = "Game";
        public float sceneFadeDuration = 0.85f;

        [Header("Background Looping Video (Drag Your Video Clip Here!)")]
        public VideoClip backgroundVideoClip;
        public VideoPlayer videoPlayer;
        public RawImage videoRawImage;

        [Header("16:9 Game Logo (Drag Your 16:9 Logo Texture Here!)")]
        public Texture2D logoTexture;
        public RawImage logoRawImage;
        public GameObject logoPlaceholderLabel;

        [Header("UI Panels & Overlay")]
        public GameObject mainButtonsContainer;
        public GameObject creditsPanel;
        public CanvasGroup fadeOverlay;

        [Header("UI Sound Effects (Auto-Generated If Empty!)")]
        public AudioClip customHoverSfx;
        public AudioClip customClickSfx;
        [Range(0f, 1f)] public float hoverSfxVolume = 0.72f;
        [Range(0f, 1f)] public float clickSfxVolume = 0.85f;

        [Header("Optional Ambient Menu Music")]
        public AudioClip menuMusicClip;
        [Range(0f, 1f)] public float menuMusicVolume = 0.45f;

        private AudioSource _sfxSource;
        private AudioSource _musicSource;
        private AudioClip _generatedHoverClip;
        private AudioClip _generatedClickClip;
        private RenderTexture _runtimeVideoRT;
        private bool _subscribedCanvasRender;
        private bool _isTransitioning;

        private void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _sfxSource = GetComponent<AudioSource>();
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
            }
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;

            _generatedHoverClip = BuildMenuHoverClip();
            _generatedClickClip = BuildMenuClickClip();

            if (menuMusicClip != null)
            {
                _musicSource = gameObject.AddComponent<AudioSource>();
                _musicSource.clip = menuMusicClip;
                _musicSource.loop = true;
                _musicSource.spatialBlend = 0f;
                _musicSource.volume = menuMusicVolume;
                _musicSource.Play();
            }

            SetupLogo();
            SetupBackgroundVideo();
            ApplyFinalCreditsLayout();

            if (creditsPanel != null) creditsPanel.SetActive(false);
            if (mainButtonsContainer != null) mainButtonsContainer.SetActive(true);
        }

        private void Start()
        {
            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                fadeOverlay.alpha = 1f;
                fadeOverlay.blocksRaycasts = true;
                StartCoroutine(FadeOverlayRoutine(1f, 0f, 0.65f, disableRaycastsAtEnd: true));
            }
        }

        private void Update()
        {
            if (creditsPanel != null && creditsPanel.activeSelf && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                PlayClickSound();
                CloseCredits();
            }
        }

        private void OnValidate()
        {
            if (logoRawImage != null && logoTexture != null)
            {
                logoRawImage.texture = logoTexture;
                logoRawImage.color = Color.white;
                if (logoPlaceholderLabel != null) logoPlaceholderLabel.SetActive(false);
            }

            if (videoPlayer != null && backgroundVideoClip != null)
            {
                videoPlayer.clip = backgroundVideoClip;
                videoPlayer.isLooping = true;
                if (videoRawImage != null) videoRawImage.color = Color.white;
            }

            ApplyFinalCreditsLayout();
        }

        private void OnDestroy()
        {
            if (_subscribedCanvasRender)
            {
                Canvas.willRenderCanvases -= OnWillRenderCanvases;
                _subscribedCanvasRender = false;
            }
            if (videoPlayer != null)
            {
                videoPlayer.prepareCompleted -= OnVideoPrepared;
                if (_runtimeVideoRT != null && videoPlayer.targetTexture == _runtimeVideoRT)
                {
                    videoPlayer.targetTexture = null;
                }
            }
            if (_runtimeVideoRT != null)
            {
                _runtimeVideoRT.Release();
                Destroy(_runtimeVideoRT);
                _runtimeVideoRT = null;
            }
            if (_generatedHoverClip != null) Destroy(_generatedHoverClip);
            if (_generatedClickClip != null) Destroy(_generatedClickClip);
        }

        private void SetupLogo()
        {
            if (logoRawImage == null) return;

            if (logoTexture != null)
            {
                logoRawImage.texture = logoTexture;
            }

            bool hasLogo = logoRawImage.texture != null;
            logoRawImage.color = hasLogo ? Color.white : new Color(1f, 1f, 1f, 0.08f);
            if (logoPlaceholderLabel != null)
            {
                logoPlaceholderLabel.SetActive(!hasLogo);
            }
        }

        private void SetupBackgroundVideo()
        {
            if (videoPlayer == null) return;

            if (backgroundVideoClip != null)
            {
                videoPlayer.clip = backgroundVideoClip;
            }

            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = true;

            if (videoPlayer.clip != null || !string.IsNullOrEmpty(videoPlayer.url))
            {
                if (videoPlayer.isPlaying) videoPlayer.Stop();

                int nativeW = (videoPlayer.clip != null && videoPlayer.clip.width > 0) ? (int)videoPlayer.clip.width : 1920;
                int nativeH = (videoPlayer.clip != null && videoPlayer.clip.height > 0) ? (int)videoPlayer.clip.height : 1080;
                ConfigureCrispVideoTarget(nativeW, nativeH);

                if (!_subscribedCanvasRender)
                {
                    Canvas.willRenderCanvases += OnWillRenderCanvases;
                    _subscribedCanvasRender = true;
                }

                if (videoRawImage != null) videoRawImage.color = Color.white;
                videoPlayer.prepareCompleted -= OnVideoPrepared;
                videoPlayer.prepareCompleted += OnVideoPrepared;
                videoPlayer.Prepare();
            }
            else if (videoRawImage != null)
            {
                videoRawImage.color = new Color(0.04f, 0.045f, 0.055f, 1f);
            }
        }

        private void ConfigureCrispVideoTarget(int width, int height)
        {
            int w = Mathf.Clamp(width, 64, 7680);
            int h = Mathf.Clamp(height, 64, 4320);

            if (_runtimeVideoRT == null || _runtimeVideoRT.width != w || _runtimeVideoRT.height != h)
            {
                if (_runtimeVideoRT != null)
                {
                    if (videoPlayer != null && videoPlayer.targetTexture == _runtimeVideoRT)
                    {
                        videoPlayer.targetTexture = null;
                    }
                    _runtimeVideoRT.Release();
                    Destroy(_runtimeVideoRT);
                }

                var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 0)
                {
                    sRGB = true,
                    useMipMap = true,
                    autoGenerateMips = false,
                    msaaSamples = 1
                };

                _runtimeVideoRT = new RenderTexture(desc)
                {
                    name = "MainMenu_VideoRT_HD",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 8,
                    mipMapBias = -0.35f
                };
                _runtimeVideoRT.Create();

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = _runtimeVideoRT;
                GL.Clear(false, true, Color.black);
                RenderTexture.active = prev;
                _runtimeVideoRT.GenerateMips();
            }

            if (videoPlayer != null)
            {
                videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                videoPlayer.aspectRatio = VideoAspectRatio.Stretch;
                videoPlayer.targetTexture = _runtimeVideoRT;
            }

            if (videoRawImage != null)
            {
                videoRawImage.texture = _runtimeVideoRT;
                videoRawImage.color = Color.white;

                AspectRatioFitter fitter = videoRawImage.GetComponent<AspectRatioFitter>();
                if (fitter == null)
                {
                    fitter = videoRawImage.gameObject.AddComponent<AspectRatioFitter>();
                }
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = w / (float)h;
            }
        }

        private void OnVideoPrepared(VideoPlayer vp)
        {
            if (vp == null) return;

            if (vp.width > 0 && vp.height > 0 &&
                (_runtimeVideoRT == null || _runtimeVideoRT.width != (int)vp.width || _runtimeVideoRT.height != (int)vp.height))
            {
                ConfigureCrispVideoTarget((int)vp.width, (int)vp.height);
            }
            else if (videoRawImage != null && vp.width > 0 && vp.height > 0)
            {
                AspectRatioFitter fitter = videoRawImage.GetComponent<AspectRatioFitter>();
                if (fitter != null)
                {
                    fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                    fitter.aspectRatio = vp.width / (float)vp.height;
                }
            }

            vp.Play();
        }

        private void OnWillRenderCanvases()
        {
            if (_runtimeVideoRT != null && _runtimeVideoRT.IsCreated() &&
                videoPlayer != null && videoPlayer.isPlaying && videoPlayer.frame >= 0)
            {
                _runtimeVideoRT.GenerateMips();
            }
        }

        public const string FinalCreditsRichText =
            "<size=28><b>Cursed Island</b></size>\n" +
            "<color=#E8C86E>Developed in Unity Engine by Team ORZIO</color>\n\n" +
            "<color=#E63935><b>Team Members</b></color>\n" +
            "1. Tharindu Hiran Samaranayake (Team Leader)\n" +
            "2. G G Mahima Paseda Kusumsiri\n" +
            "3. M Sanchana Dimalsha Perera\n" +
            "4. K G Abhilash Thilakshana\n\n" +
            "<color=#E63935><b>AI & Development Tools</b></color>\n" +
            "• Coding Assistance: Gemini AI\n" +
            "• Video Generation: Google Flow AI\n" +
            "• Voice Generation: ElevenLabs\n\n" +
            "<color=#E63935><b>Asset Sources & Media</b></color>\n" +
            "• 3D Models & Assets: Sketchfab, Unity Asset Store\n" +
            "• Sound Effects: YouTube and Pixabay\n" +
            "• Image Generation: Gemini and ChatGPT";

        private void ApplyFinalCreditsLayout()
        {
            if (creditsPanel == null) return;

            Transform card = creditsPanel.transform.Find("Credits_Card");
            if (card != null)
            {
                RectTransform cardRect = card.GetComponent<RectTransform>();
                if (cardRect != null)
                {
                    cardRect.sizeDelta = new Vector2(900f, 820f);
                }

                Transform titleT = card.Find("Credits_Title");
                if (titleT != null)
                {
                    RectTransform titleRect = titleT.GetComponent<RectTransform>();
                    if (titleRect != null)
                    {
                        titleRect.anchoredPosition = new Vector2(0f, -26f);
                        titleRect.sizeDelta = new Vector2(-80f, 54f);
                    }
                    Text titleTxt = titleT.GetComponent<Text>();
                    if (titleTxt != null)
                    {
                        titleTxt.fontSize = 44;
                    }
                }

                Transform bodyT = card.Find("Credits_Body");
                if (bodyT != null)
                {
                    RectTransform bodyRect = bodyT.GetComponent<RectTransform>();
                    if (bodyRect != null)
                    {
                        bodyRect.offsetMin = new Vector2(56f, 96f);
                        bodyRect.offsetMax = new Vector2(-56f, -92f);
                    }
                    Text bodyTxt = bodyT.GetComponent<Text>();
                    if (bodyTxt != null)
                    {
                        bodyTxt.supportRichText = true;
                        bodyTxt.fontSize = 22;
                        bodyTxt.lineSpacing = 1.24f;
                        bodyTxt.alignment = TextAnchor.UpperCenter;
                        bodyTxt.verticalOverflow = VerticalWrapMode.Overflow;
                        bodyTxt.color = new Color(0.94f, 0.94f, 0.94f, 1f);
                        bodyTxt.text = FinalCreditsRichText;
                    }
                }

                Transform backT = card.Find("Credits_Back_Button");
                if (backT != null)
                {
                    RectTransform backRect = backT.GetComponent<RectTransform>();
                    if (backRect != null)
                    {
                        backRect.anchoredPosition = new Vector2(0f, -764f);
                    }
                }
            }
        }

        public void OnStartGameClicked()
        {
            if (_isTransitioning) return;
            StartCoroutine(StartGameRoutine());
        }

        public void OnCreditsClicked()
        {
            if (_isTransitioning) return;
            if (creditsPanel != null) creditsPanel.SetActive(true);
            if (mainButtonsContainer != null) mainButtonsContainer.SetActive(false);
        }

        public void CloseCredits()
        {
            if (_isTransitioning) return;
            if (creditsPanel != null) creditsPanel.SetActive(false);
            if (mainButtonsContainer != null) mainButtonsContainer.SetActive(true);
        }

        public void OnExitGameClicked()
        {
            if (_isTransitioning) return;
            StartCoroutine(ExitGameRoutine());
        }

        public void PlayHoverSound()
        {
            AudioClip clip = customHoverSfx != null ? customHoverSfx : _generatedHoverClip;
            if (_sfxSource != null && clip != null)
            {
                _sfxSource.pitch = Random.Range(0.97f, 1.03f);
                _sfxSource.PlayOneShot(clip, hoverSfxVolume);
            }
        }

        public void PlayClickSound()
        {
            AudioClip clip = customClickSfx != null ? customClickSfx : _generatedClickClip;
            if (_sfxSource != null && clip != null)
            {
                _sfxSource.pitch = 1f;
                _sfxSource.PlayOneShot(clip, clickSfxVolume);
            }
        }

        private IEnumerator StartGameRoutine()
        {
            _isTransitioning = true;

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                fadeOverlay.blocksRaycasts = true;
                yield return FadeOverlayRoutine(fadeOverlay.alpha, 1f, sceneFadeDuration, disableRaycastsAtEnd: false);
            }
            else
            {
                yield return new WaitForSecondsRealtime(0.25f);
            }

            if (videoPlayer != null && videoPlayer.isPlaying) videoPlayer.Stop();

            if (!string.IsNullOrEmpty(gameplaySceneName) && Application.CanStreamedLevelBeLoaded(gameplaySceneName))
            {
                AsyncOperation op = SceneManager.LoadSceneAsync(gameplaySceneName);
                while (op != null && !op.isDone) yield return null;
            }
            else
            {
                Debug.LogError($"Could not load scene '{gameplaySceneName}'. Check Build Settings.");
                _isTransitioning = false;
                if (fadeOverlay != null)
                {
                    yield return FadeOverlayRoutine(1f, 0f, 0.4f, disableRaycastsAtEnd: true);
                }
            }
        }

        private IEnumerator ExitGameRoutine()
        {
            _isTransitioning = true;
            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                fadeOverlay.blocksRaycasts = true;
                yield return FadeOverlayRoutine(fadeOverlay.alpha, 1f, 0.45f, disableRaycastsAtEnd: false);
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator FadeOverlayRoutine(float fromAlpha, float toAlpha, float duration, bool disableRaycastsAtEnd)
        {
            if (fadeOverlay == null) yield break;
            float dur = Mathf.Max(0.05f, duration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                fadeOverlay.alpha = Mathf.Lerp(fromAlpha, toAlpha, u * u * (3f - 2f * u));
                yield return null;
            }
            fadeOverlay.alpha = toAlpha;
            if (disableRaycastsAtEnd)
            {
                fadeOverlay.blocksRaycasts = false;
            }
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
            AudioClip clip = AudioClip.Create("MainMenu_HoverSFX", n, 1, sr, false);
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
            AudioClip clip = AudioClip.Create("MainMenu_ClickSFX", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
