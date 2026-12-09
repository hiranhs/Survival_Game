using LastSignal.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    public class FirstPersonDebugHUD : MonoBehaviour
    {
        public FirstPersonController controller;
        public FirstPersonBodyView bodyView;
        public FirstPersonLedgeClimb ledgeClimb;
        public PlayerInteractor interactor;
        public FirstPersonAxeController axeController;
        public FirstPersonTorchController torchController;
        public bool showHud = true;
        public bool showCrosshair = true;

        [Header("Optional Custom Hotbar Icons (Auto-Generated If Empty!)")]
        public Texture2D customHandIcon;
        public Texture2D customAxeIcon;

        private Texture2D _pixelTex;
        private Texture2D _generatedHandIcon;
        private Texture2D _generatedAxeIcon;
        private GUIStyle _labelStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _promptStyle;
        private GUIStyle _slotNumStyle;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<FirstPersonController>();
            if (bodyView == null) bodyView = GetComponent<FirstPersonBodyView>();
            if (ledgeClimb == null) ledgeClimb = GetComponent<FirstPersonLedgeClimb>();
            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (axeController == null) axeController = GetComponent<FirstPersonAxeController>();
            if (torchController == null) torchController = GetComponent<FirstPersonTorchController>();

            _pixelTex = new Texture2D(1, 1);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();

            _generatedHandIcon = BuildHandIconTexture(64);
            _generatedAxeIcon = BuildAxeIconTexture(64);
        }

        private void OnDestroy()
        {
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_generatedHandIcon != null) Destroy(_generatedHandIcon);
            if (_generatedAxeIcon != null) Destroy(_generatedAxeIcon);
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                showHud = !showHud;
            }
        }

        private void EnsureStyles()
        {
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    normal = { textColor = new Color(0.95f, 0.96f, 0.94f, 0.92f) }
                };
            }
            if (_badgeStyle == null)
            {
                _badgeStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }
            if (_promptStyle == null)
            {
                _promptStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f, 0.96f, 0.85f, 0.96f) }
                };
            }
            if (_slotNumStyle == null)
            {
                _slotNumStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperLeft,
                    normal = { textColor = Color.white }
                };
            }
        }

        private void OnGUI()
        {
            if (IntroWakeCutsceneController.IsPlayingIntroCutscene ||
                CabinPriestAmbushCutscene.IsPlayingCabinAmbush ||
                PrisonWakeSequenceController.IsPlayingPrisonWakeCutscene ||
                RadioRescueFinaleCutscene.IsPlayingRescueFinale ||
                CursedPriestAI.IsCaughtMenuActive ||
                LastSignal.UI.PauseMenuController.IsPaused) return;
            if (controller == null) return;
            EnsureStyles();

            if (showCrosshair && (bodyView == null || !bodyView.IsThirdPersonPreview))
            {
                GUI.color = new Color(1f, 1f, 1f, 0.72f);
                GUI.DrawTexture(new Rect(Screen.width * 0.5f - 2f, Screen.height * 0.5f - 2f, 4f, 4f), _pixelTex);
                GUI.color = Color.white;
            }

            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (axeController == null) axeController = GetComponent<FirstPersonAxeController>();
            if (torchController == null) torchController = GetComponent<FirstPersonTorchController>();

            if (interactor != null && interactor.HasTarget && !string.IsNullOrEmpty(interactor.CurrentPromptText))
            {
                string label = $"[E]  {interactor.CurrentPromptText}";
                float pw = Mathf.Max(188f, label.Length * 10.5f + 28f);
                float ph = 34f;
                Rect eRect = new Rect((Screen.width - pw) * 0.5f, Screen.height * 0.55f, pw, ph);
                DrawRect(eRect, new Color(0f, 0f, 0f, 0.64f));
                DrawRect(new Rect(eRect.x, eRect.y + eRect.height - 2f, eRect.width, 2f), new Color(0.95f, 0.72f, 0.28f, 0.90f));
                GUI.Label(eRect, label, _promptStyle);
            }
            else if (axeController != null && !string.IsNullOrEmpty(axeController.ChopPromptText))
            {
                string label = $"[LEFT CLICK]  {axeController.ChopPromptText}";
                float pw = Mathf.Max(230f, label.Length * 10.2f + 28f);
                float ph = 34f;
                Rect cRect = new Rect((Screen.width - pw) * 0.5f, Screen.height * 0.55f, pw, ph);
                DrawRect(cRect, new Color(0f, 0f, 0f, 0.64f));
                DrawRect(new Rect(cRect.x, cRect.y + cRect.height - 2f, cRect.width, 2f), new Color(0.92f, 0.36f, 0.18f, 0.95f));
                GUI.Label(cRect, label, _promptStyle);
            }

            // Sleek bottom-right icon hotbar & stacked inventory badges
            if (axeController != null)
            {
                bool inPrisonOrLater = PrisonWakeSequenceController.HasEnteredPrison;
                bool showAxeSlot = !inPrisonOrLater;

                float slotSize = 64f;
                float gap = 10f;
                float hotbarW = showAxeSlot ? (slotSize * 2f + gap) : slotSize;
                float hotbarStartX = Screen.width - hotbarW - 18f;
                float slotY = Screen.height - slotSize - 18f;

                float badgeW = 224f;
                float badgeStartX = Screen.width - badgeW - 18f;

                bool axeActive = showAxeSlot && axeController.hasAxe && axeController.axeEquipped;
                bool handsActive = !axeActive;

                // Show active inventory counters cleanly above the hotbar icons
                float nextBarY = slotY - 36f;
                if (!inPrisonOrLater && (axeController.hasAxe || axeController.firewoodCount > 0))
                {
                    Rect logRect = new Rect(badgeStartX, nextBarY, badgeW, 28f);
                    DrawRect(logRect, new Color(0f, 0f, 0f, 0.58f));
                    DrawRect(new Rect(logRect.x + logRect.width - 4f, logRect.y, 4f, logRect.height), new Color(1f, 0.84f, 0.16f, 0.92f));
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = new Color(1f, 0.88f, 0.25f, 1f);
                    GUI.Label(
                        new Rect(logRect.x + 12f, logRect.y + 4f, logRect.width - 24f, 22f),
                        $"LOGS:  {axeController.firewoodCount} / {axeController.maxFirewoodCarry}",
                        _badgeStyle
                    );
                    GUI.contentColor = prevCol;
                    nextBarY -= 32f;
                }

                if (!inPrisonOrLater && axeController.rabbitMeatCount > 0)
                {
                    Rect meatRect = new Rect(badgeStartX, nextBarY, badgeW, 28f);
                    DrawRect(meatRect, new Color(0f, 0f, 0f, 0.58f));
                    DrawRect(new Rect(meatRect.x + meatRect.width - 4f, meatRect.y, 4f, meatRect.height), new Color(0.95f, 0.45f, 0.24f, 0.94f));
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = new Color(1f, 0.78f, 0.56f, 1f);
                    GUI.Label(
                        new Rect(meatRect.x + 12f, meatRect.y + 4f, meatRect.width - 24f, 22f),
                        $"RABBIT MEAT:  {axeController.rabbitMeatCount}",
                        _badgeStyle
                    );
                    GUI.contentColor = prevCol;
                    nextBarY -= 32f;
                }

                if (torchController == null) torchController = GetComponent<FirstPersonTorchController>();
                if (torchController != null && torchController.hasTorch)
                {
                    bool on = torchController.IsTorchOn;
                    Rect torchRect = new Rect(badgeStartX, nextBarY, badgeW, 28f);
                    DrawRect(torchRect, on ? new Color(0.16f, 0.13f, 0.04f, 0.76f) : new Color(0f, 0f, 0f, 0.58f));
                    DrawRect(
                        new Rect(torchRect.x + torchRect.width - 4f, torchRect.y, 4f, torchRect.height),
                        on ? new Color(1f, 0.90f, 0.35f, 0.98f) : new Color(0.60f, 0.60f, 0.60f, 0.45f)
                    );
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = on ? new Color(1f, 0.94f, 0.52f, 1f) : new Color(0.78f, 0.78f, 0.78f, 0.82f);
                    GUI.Label(
                        new Rect(torchRect.x + 12f, torchRect.y + 4f, torchRect.width - 24f, 22f),
                        on ? "[T] TORCH:  ON" : "[T] TORCH:  OFF",
                        _badgeStyle
                    );
                    GUI.contentColor = prevCol;
                    nextBarY -= 32f;
                }

                if (!inPrisonOrLater && torchController != null && torchController.hasLighter)
                {
                    Rect lighterRect = new Rect(badgeStartX, nextBarY, badgeW, 28f);
                    DrawRect(lighterRect, new Color(0f, 0f, 0f, 0.58f));
                    DrawRect(new Rect(lighterRect.x + lighterRect.width - 4f, lighterRect.y, 4f, lighterRect.height), new Color(1f, 0.56f, 0.18f, 0.95f));
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = new Color(1f, 0.76f, 0.42f, 1f);
                    GUI.Label(
                        new Rect(lighterRect.x + 12f, lighterRect.y + 4f, lighterRect.width - 24f, 22f),
                        "LIGHTER:  READY",
                        _badgeStyle
                    );
                    GUI.contentColor = prevCol;
                    nextBarY -= 32f;
                }

                var villageItems = VillageItemRegistry.GetCollectedDisplayNames();
                for (int vi = 0; vi < villageItems.Count; vi++)
                {
                    Rect itemRect = new Rect(badgeStartX, nextBarY, badgeW, 28f);
                    DrawRect(itemRect, new Color(0.04f, 0.12f, 0.14f, 0.74f));
                    DrawRect(new Rect(itemRect.x + itemRect.width - 4f, itemRect.y, 4f, itemRect.height), new Color(0.28f, 0.88f, 0.96f, 0.96f));
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = new Color(0.68f, 0.95f, 1.0f, 1f);
                    GUI.Label(
                        new Rect(itemRect.x + 12f, itemRect.y + 4f, itemRect.width - 24f, 22f),
                        $"{villageItems[vi]}:  OK",
                        _badgeStyle
                    );
                    GUI.contentColor = prevCol;
                    nextBarY -= 32f;
                }

                // Slot 1: Hand Icon + "1"
                Texture2D handTex = customHandIcon != null ? customHandIcon : _generatedHandIcon;
                Rect s1 = new Rect(hotbarStartX, slotY, slotSize, slotSize);
                DrawHotbarIconSlot(s1, "1", handTex, isSelected: handsActive, isUnlocked: true);

                if (showAxeSlot)
                {
                    Texture2D axeTex = customAxeIcon != null ? customAxeIcon : _generatedAxeIcon;
                    Rect s2 = new Rect(hotbarStartX + slotSize + gap, slotY, slotSize, slotSize);
                    DrawHotbarIconSlot(s2, "2", axeTex, isSelected: axeActive, isUnlocked: axeController.hasAxe);
                }
            }

            if (axeController != null && !string.IsNullOrEmpty(axeController.LastLogToastMessage))
            {
                float alpha = axeController.LastLogToastAlpha;
                string msg = axeController.LastLogToastMessage;
                float tw = Mathf.Max(250f, msg.Length * 9.8f + 28f);
                float th = 32f;
                Rect tRect = new Rect((Screen.width - tw) * 0.5f, Screen.height * 0.68f, tw, th);
                DrawRect(tRect, new Color(0f, 0f, 0f, 0.62f * alpha));
                Color prevCol = GUI.contentColor;
                GUI.contentColor = new Color(1f, 0.86f, 0.18f, alpha);
                GUI.Label(tRect, msg, _promptStyle);
                GUI.contentColor = prevCol;
            }
        }

        private void DrawHotbarIconSlot(Rect rect, string slotNumber, Texture2D iconTex, bool isSelected, bool isUnlocked)
        {
            // Background fill
            Color bgCol = isSelected
                ? new Color(0.16f, 0.13f, 0.04f, 0.84f)
                : new Color(0.03f, 0.03f, 0.04f, 0.62f);
            DrawRect(rect, bgCol);

            Color borderCol = isSelected
                ? new Color(1f, 0.84f, 0.16f, 0.90f)
                : new Color(1f, 1f, 1f, isUnlocked ? 0.22f : 0.10f);
            DrawRect(new Rect(rect.x, rect.y, rect.width, 1.5f), borderCol);
            DrawRect(new Rect(rect.x, rect.y, 1.5f, rect.height), borderCol);
            DrawRect(new Rect(rect.x + rect.width - 1.5f, rect.y, 1.5f, rect.height), borderCol);
            DrawRect(
                new Rect(rect.x, rect.y + rect.height - (isSelected ? 3.5f : 1.5f), rect.width, isSelected ? 3.5f : 1.5f),
                isSelected ? new Color(1f, 0.84f, 0.16f, 1f) : borderCol
            );

            // Slot number in top-left corner
            Color prevContent = GUI.contentColor;
            GUI.contentColor = isSelected
                ? new Color(1f, 0.90f, 0.34f, 1f)
                : (isUnlocked ? new Color(0.86f, 0.86f, 0.86f, 0.85f) : new Color(0.55f, 0.55f, 0.55f, 0.42f));
            GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, 22f, 20f), slotNumber, _slotNumStyle);
            GUI.contentColor = prevContent;

            if (iconTex != null)
            {
                Color prevGui = GUI.color;
                GUI.color = isSelected
                    ? new Color(1f, 0.93f, 0.52f, 1f)
                    : (isUnlocked ? new Color(0.90f, 0.90f, 0.90f, 0.82f) : new Color(0.65f, 0.65f, 0.65f, 0.22f));
                float iconSize = rect.width * 0.66f;
                Rect iconRect = new Rect(
                    rect.x + (rect.width - iconSize) * 0.5f + 3f,
                    rect.y + (rect.height - iconSize) * 0.5f + 2f,
                    iconSize,
                    iconSize
                );
                GUI.DrawTexture(iconRect, iconTex, ScaleMode.ScaleToFit, alphaBlend: true);
                GUI.color = prevGui;
            }
        }

        private void DrawRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _pixelTex);
            GUI.color = prev;
        }

        private static Texture2D BuildHandIconTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            float aa = 1.6f / size;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size; // 0 = bottom, 1 = top
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    Vector2 p = new Vector2(u, v);

                    float d = 10f;
                    d = Mathf.Min(d, SdfRoundedBox(p - new Vector2(0.51f, 0.35f), new Vector2(0.19f, 0.145f), 0.085f));
                    // Subtle wrist base
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.50f, 0.14f), new Vector2(0.50f, 0.26f), 0.115f));
                    // Thumb angled cleanly left-up
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.35f, 0.29f), new Vector2(0.18f, 0.49f), 0.050f));
                    // Index finger
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.36f, 0.47f), new Vector2(0.33f, 0.80f), 0.041f));
                    // Middle finger
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.475f, 0.49f), new Vector2(0.475f, 0.87f), 0.043f));
                    // Ring finger
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.59f, 0.48f), new Vector2(0.605f, 0.82f), 0.041f));
                    // Little finger
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.69f, 0.43f), new Vector2(0.73f, 0.69f), 0.036f));

                    float alpha = Mathf.Clamp01(0.5f - d / aa);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildAxeIconTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            float aa = 1.6f / size;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size; // 0 = bottom, 1 = top
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    Vector2 p = new Vector2(u, v);

                    float d = 10f;
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.18f, 0.16f), new Vector2(0.74f, 0.77f), 0.042f));
                    // Ergonomic handle pommel grip at bottom
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.14f, 0.14f), new Vector2(0.21f, 0.19f), 0.048f));
                    // Steel axe head collar around upper shaft
                    d = Mathf.Min(d, SdfCapsule(p, new Vector2(0.57f, 0.64f), new Vector2(0.69f, 0.72f), 0.070f));
                    d = Mathf.Min(d, SdfTriangle(p, new Vector2(0.65f, 0.73f), new Vector2(0.35f, 0.87f), new Vector2(0.55f, 0.54f)) - 0.014f);
                    d = Mathf.Min(d, SdfTriangle(p, new Vector2(0.35f, 0.87f), new Vector2(0.31f, 0.67f), new Vector2(0.55f, 0.54f)) - 0.010f);
                    // Rear firefighter pick spike pointing down-right
                    d = Mathf.Min(d, SdfTriangle(p, new Vector2(0.66f, 0.69f), new Vector2(0.88f, 0.49f), new Vector2(0.62f, 0.58f)) - 0.008f);

                    float alpha = Mathf.Clamp01(0.5f - d / aa);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static float SdfCapsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - r;
        }

        private static float SdfRoundedBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - (b - new Vector2(r, r));
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }

        private static float SdfTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(1e-6f, Vector2.Dot(e0, e0)));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(1e-6f, Vector2.Dot(e1, e1)));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(1e-6f, Vector2.Dot(e2, e2)));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
            Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
            Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));
            float minD2 = Mathf.Min(d0.x, Mathf.Min(d1.x, d2.x));
            float minSign = Mathf.Min(d0.y, Mathf.Min(d1.y, d2.y));
            return -Mathf.Sqrt(minD2) * Mathf.Sign(minSign);
        }
    }
}

