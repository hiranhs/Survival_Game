using UnityEngine;

namespace LastSignal.Objectives
{
    public class ObjectiveWaypointHUD : MonoBehaviour
    {
        [Header("References")]
        public ObjectiveManager objectiveManager;
        public Camera playerCamera;

        [Header("Yellow Objective Styling")]
        public Color objectiveYellow = new Color(1f, 0.84f, 0.16f, 1f);
        public Color subtitleYellow = new Color(1f, 0.93f, 0.64f, 0.92f);
        public Color completedGold = new Color(0.76f, 1f, 0.42f, 1f);
        public Color panelBackground = new Color(0.04f, 0.04f, 0.05f, 0.64f);

        [Header("3D Waypoint Marker")]
        public bool showWaypointMarker = true;
        public bool clampOffscreenToEdges = true;
        public float edgePadding = 54f;
        public float nearFadeDistance = 2.8f;

        private Texture2D _pixelTex;
        private GUIStyle _headerStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _wpLabelStyle;
        private GUIStyle _wpDistStyle;

        private void Awake()
        {
            if (objectiveManager == null) objectiveManager = GetComponent<ObjectiveManager>();
            if (objectiveManager == null) objectiveManager = FindFirstObjectByType<ObjectiveManager>();

            _pixelTex = new Texture2D(1, 1);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();
        }

        private void OnDestroy()
        {
            if (_pixelTex != null) Destroy(_pixelTex);
        }

        private void EnsureStyles()
        {
            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperLeft
                };
            }
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 18,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft
                };
            }
            if (_subtitleStyle == null)
            {
                _subtitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft
                };
            }
            if (_wpLabelStyle == null)
            {
                _wpLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }
            if (_wpDistStyle == null)
            {
                _wpDistStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }
        }

        private void OnGUI()
        {
            if (LastSignal.Player.IntroWakeCutsceneController.IsPlayingIntroCutscene ||
                LastSignal.World.CabinPriestAmbushCutscene.IsPlayingCabinAmbush ||
                LastSignal.World.PrisonWakeSequenceController.IsPlayingPrisonWakeCutscene ||
                LastSignal.World.RadioRescueFinaleCutscene.IsPlayingRescueFinale ||
                LastSignal.World.CursedPriestAI.IsCaughtMenuActive ||
                LastSignal.UI.PauseMenuController.IsPaused) return;
            if (objectiveManager == null) objectiveManager = ObjectiveManager.Instance;
            if (objectiveManager == null) return;

            StoryObjective obj = objectiveManager.CurrentObjective;
            if (obj == null) return;

            EnsureStyles();

            float bannerAlpha = objectiveManager.BannerAlpha;
            if (bannerAlpha > 0.005f)
            {
                DrawObjectiveBanner(obj, bannerAlpha, objectiveManager.BannerSlideOffsetY, objectiveManager.IsShowingCompletion);
            }

            float wpAlpha = objectiveManager.WaypointAlpha;
            if (showWaypointMarker && wpAlpha > 0.005f && obj.waypointTarget != null)
            {
                DrawWaypointMarker(obj, wpAlpha);
            }
        }

        private void DrawObjectiveBanner(StoryObjective obj, float alpha, float slideY, bool isCompleted)
        {
            bool hasSubtitle = !string.IsNullOrEmpty(obj.subtitle);
            float x = 16f;
            float y = 16f + slideY;
            float w = Mathf.Min(460f, Mathf.Max(300f, Screen.width - 32f));
            float textW = w - 28f;

            string titleText = obj.title ?? string.Empty;
            float titleH = Mathf.Max(24f, _titleStyle.CalcHeight(new GUIContent(titleText), textW));
            float subH = hasSubtitle
                ? Mathf.Max(20f, _subtitleStyle.CalcHeight(new GUIContent(obj.subtitle), textW))
                : 0f;

            float headerY = y + 8f;
            float titleY = y + 25f;
            float subY = titleY + titleH + 3f;
            float h = hasSubtitle
                ? (subY - y) + subH + 12f
                : (titleY - y) + titleH + 12f;

            // Dark translucent card
            Color bg = panelBackground;
            bg.a *= alpha;
            DrawRect(new Rect(x, y, w, h), bg);

            Color accent = isCompleted ? completedGold : objectiveYellow;
            accent.a = alpha;
            DrawRect(new Rect(x, y, 5f, h), accent);

            // Subtle top highlight edge
            Color topEdge = accent;
            topEdge.a = alpha * 0.35f;
            DrawRect(new Rect(x + 5f, y, w - 5f, 1.5f), topEdge);

            string headerText = isCompleted ? "✓  OBJECTIVE COMPLETED" : "CURRENT OBJECTIVE";
            _headerStyle.normal.textColor = isCompleted
                ? new Color(completedGold.r, completedGold.g, completedGold.b, alpha)
                : new Color(objectiveYellow.r, objectiveYellow.g, objectiveYellow.b, alpha * 0.85f);
            GUI.Label(new Rect(x + 16f, headerY, textW, 18f), headerText, _headerStyle);

            Color titleCol = isCompleted
                ? new Color(completedGold.r, completedGold.g, completedGold.b, alpha)
                : new Color(objectiveYellow.r, objectiveYellow.g, objectiveYellow.b, alpha);
            DrawShadowedLabel(new Rect(x + 16f, titleY, textW, titleH + 4f), titleText, _titleStyle, titleCol, alpha);

            if (hasSubtitle)
            {
                Color subCol = isCompleted
                    ? new Color(0.85f, 0.96f, 0.78f, alpha * 0.85f)
                    : new Color(subtitleYellow.r, subtitleYellow.g, subtitleYellow.b, alpha * 0.90f);
                _subtitleStyle.normal.textColor = subCol;
                GUI.Label(new Rect(x + 16f, subY, textW, subH + 4f), obj.subtitle, _subtitleStyle);
            }
        }

        private void DrawWaypointMarker(StoryObjective obj, float baseAlpha)
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (playerCamera == null) return;

            Vector3 worldTarget = obj.waypointTarget.position + Vector3.up * obj.waypointHeightOffset;
            Vector3 camPos = playerCamera.transform.position;
            float distMeters = Vector3.Distance(camPos, obj.waypointTarget.position);

            // Smoothly fade diamond when standing right on top of the marker
            float nearFade = Mathf.Clamp01(Mathf.InverseLerp(nearFadeDistance * 0.45f, nearFadeDistance, distMeters));
            float alpha = baseAlpha * Mathf.Lerp(0.35f, 1f, nearFade);
            if (alpha <= 0.01f) return;

            Vector3 sp = playerCamera.WorldToScreenPoint(worldTarget);
            bool isBehind = sp.z < 0f;

            float guiX = sp.x;
            float guiY = Screen.height - sp.y;

            if (isBehind)
            {
                guiX = Screen.width - guiX;
                guiY = Screen.height - guiY;
            }

            bool isOffscreen = isBehind ||
                               guiX < edgePadding || guiX > Screen.width - edgePadding ||
                               guiY < edgePadding || guiY > Screen.height - edgePadding;

            if (isOffscreen)
            {
                if (!clampOffscreenToEdges) return;

                Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                Vector2 dir = new Vector2(guiX, guiY) - screenCenter;
                if (dir.sqrMagnitude < 0.001f) dir = Vector2.right;
                dir.Normalize();

                float halfW = Screen.width * 0.5f - edgePadding;
                float halfH = Screen.height * 0.5f - edgePadding;
                float scaleX = Mathf.Abs(dir.x) > 0.0001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
                float scaleY = Mathf.Abs(dir.y) > 0.0001f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
                float t = Mathf.Min(scaleX, scaleY);

                guiX = screenCenter.x + dir.x * t;
                guiY = screenCenter.y + dir.y * t;
            }

            Vector2 center = new Vector2(guiX, guiY);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.4f);
            float outerSize = Mathf.Lerp(18f, 24f, pulse);
            float innerSize = 11f;

            // Draw rotated 45-degree yellow survival waypoint diamond
            Matrix4x4 prevMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);

            // Outer pulsing halo
            DrawRect(
                new Rect(center.x - outerSize * 0.5f, center.y - outerSize * 0.5f, outerSize, outerSize),
                new Color(objectiveYellow.r, objectiveYellow.g, objectiveYellow.b, alpha * (0.20f + 0.16f * (1f - pulse)))
            );

            DrawRect(
                new Rect(center.x - (innerSize + 4f) * 0.5f, center.y - (innerSize + 4f) * 0.5f, innerSize + 4f, innerSize + 4f),
                new Color(0f, 0f, 0f, alpha * 0.72f)
            );

            // Bright golden-yellow core diamond
            DrawRect(
                new Rect(center.x - innerSize * 0.5f, center.y - innerSize * 0.5f, innerSize, innerSize),
                new Color(objectiveYellow.r, objectiveYellow.g, objectiveYellow.b, alpha * 0.96f)
            );

            // Inner white pinpoint
            DrawRect(
                new Rect(center.x - 2f, center.y - 2f, 4f, 4f),
                new Color(1f, 1f, 0.92f, alpha * 0.95f)
            );

            GUI.matrix = prevMatrix;

            // Label & live distance text cleanly underneath diamond
            string label = !string.IsNullOrEmpty(obj.waypointLabel) ? obj.waypointLabel.ToUpperInvariant() : "OBJECTIVE";
            if (isOffscreen)
            {
                if (guiX <= edgePadding + 4f) label = "◄ " + label;
                else if (guiX >= Screen.width - edgePadding - 4f) label = label + " ►";
            }

            string distText = $"{Mathf.RoundToInt(distMeters)}m";
            Color yellowCol = new Color(objectiveYellow.r, objectiveYellow.g, objectiveYellow.b, alpha);
            Color distCol = new Color(1f, 0.97f, 0.82f, alpha * 0.95f);

            DrawShadowedLabel(new Rect(center.x - 95f, center.y + 13f, 190f, 18f), label, _wpLabelStyle, yellowCol, alpha);
            DrawShadowedLabel(new Rect(center.x - 50f, center.y + 28f, 100f, 16f), distText, _wpDistStyle, distCol, alpha);
        }

        private void DrawShadowedLabel(Rect rect, string text, GUIStyle style, Color color, float alpha)
        {
            style.normal.textColor = new Color(0f, 0f, 0f, alpha * 0.78f);
            GUI.Label(new Rect(rect.x + 1.2f, rect.y + 1.2f, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        private void DrawRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _pixelTex);
            GUI.color = prev;
        }
    }
}

