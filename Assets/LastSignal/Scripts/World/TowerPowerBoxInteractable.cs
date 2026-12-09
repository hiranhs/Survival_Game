using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public class TowerPowerBoxInteractable : MonoBehaviour, IInteractable
    {
        public enum PowerBoxStage
        {
            WaitingForCable,
            CableConnected,
            PowerRestored
        }

        [Header("Interaction Prompts")]
        public string connectCablePrompt = "CONNECT POWER CABLE TO POWER BOX";
        public string installFusePrompt = "INSTALL ELECTRONIC FUSE IN POWER BOX";
        public float interactionRange = 3.2f;

        [Header("Scene Links")]
        public TowerGeneratorInteractable generator;
        public Transform cableInputSocket;
        public GameObject pluggedGlandConnectorVisual;
        public GameObject installedFuseVisual;
        public Light panelStatusLight;
        public Renderer fuseLedRenderer;
        public Material powerCableMaterial;

        [Header("Story Objectives")]
        public string connectCableObjectiveId = "connect_cable_powerbox";
        public string installFuseObjectiveId = "connect_fuse_powerbox";

        [Header("Story Events (Optional)")]
        public UnityEvent onCableConnectedToPowerBox;
        public UnityEvent onPowerRestored;

        public PowerBoxStage CurrentStage => _stage;
        public bool IsCableConnected => _stage >= PowerBoxStage.CableConnected;
        public bool IsPowerRestored => _stage == PowerBoxStage.PowerRestored;
        public float InteractionRange => interactionRange;

        private PowerBoxStage _stage = PowerBoxStage.WaitingForCable;
        private Collider _col;
        private LineRenderer _cableLine;
        private AudioSource _audio;
        private AudioClip _plugClip;
        private AudioClip _powerSurgeClip;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
            if (installedFuseVisual != null) installedFuseVisual.SetActive(false);
            if (pluggedGlandConnectorVisual != null) pluggedGlandConnectorVisual.SetActive(false);
            SetFuseLedColor(new Color(0.95f, 0.16f, 0.12f));

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0.65f;
                _audio.minDistance = 1.8f;
                _audio.maxDistance = 28f;
                _audio.playOnAwake = false;
            }

            _plugClip = BuildConnectorSnapClip();
            _powerSurgeClip = BuildPowerOnlineSurgeClip();
        }

        private void Start()
        {
            if (generator == null) generator = FindFirstObjectByType<TowerGeneratorInteractable>();
        }

        private void OnDestroy()
        {
            if (_plugClip != null) Destroy(_plugClip);
            if (_powerSurgeClip != null) Destroy(_powerSurgeClip);
        }

        public bool CanInteract()
        {
            if (!enabled || !gameObject.activeInHierarchy) return false;
            if (generator == null) generator = FindFirstObjectByType<TowerGeneratorInteractable>();

            if (_stage == PowerBoxStage.WaitingForCable)
            {
                return generator != null && generator.IsCablePlugged;
            }

            if (_stage == PowerBoxStage.CableConnected)
            {
                bool objActive = IsObjectiveCurrently(installFuseObjectiveId);
                bool hasFuse = VillageItemRegistry.HasItem("electronic_fuse");
                return objActive || hasFuse;
            }

            return false;
        }

        public string GetPromptText()
        {
            if (_stage == PowerBoxStage.WaitingForCable) return connectCablePrompt;
            if (_stage == PowerBoxStage.CableConnected) return installFusePrompt;
            return string.Empty;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 1.02f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            FirstPersonAxeController axeCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonAxeController>()
                : null;
            if (axeCtrl == null) axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            if (_stage == PowerBoxStage.WaitingForCable)
            {
                ConnectPowerCableToPowerBox(axeCtrl);
            }
            else if (_stage == PowerBoxStage.CableConnected)
            {
                InstallFuseAndRestorePower(axeCtrl);
            }
        }

        private void ConnectPowerCableToPowerBox(FirstPersonAxeController axeCtrl)
        {
            _stage = PowerBoxStage.CableConnected;

            if (pluggedGlandConnectorVisual != null) pluggedGlandConnectorVisual.SetActive(true);

            if (generator != null)
            {
                generator.HideLooseCableStub();
                BuildConnected3DCable(
                    generator.GetCableSocketWorldPosition(),
                    generator.GetCableOutwardDirection(),
                    GetInputSocketWorldPosition(),
                    GetInputSocketOutwardDirection()
                );
            }

            if (_audio != null && _plugClip != null)
            {
                _audio.PlayOneShot(_plugClip, 0.92f);
            }

            if (panelStatusLight != null)
            {
                panelStatusLight.color = new Color(0.55f, 0.88f, 1.0f); // Cable connected cyan tint
            }

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast("POWER CABLE CONNECTED TO POWER BOX - NOW INSTALL THE ELECTRONIC FUSE [E]!", 3.4f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(connectCableObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(connectCableObjectiveId);
            }

            onCableConnectedToPowerBox?.Invoke();
        }

        private void InstallFuseAndRestorePower(FirstPersonAxeController axeCtrl)
        {
            _stage = PowerBoxStage.PowerRestored;

            if (installedFuseVisual != null) installedFuseVisual.SetActive(true);
            SetFuseLedColor(new Color(0.20f, 1.0f, 0.42f));

            if (_audio != null && _powerSurgeClip != null)
            {
                _audio.PlayOneShot(_powerSurgeClip, 0.95f);
            }

            if (panelStatusLight != null)
            {
                panelStatusLight.color = new Color(0.32f, 1.0f, 0.48f);
                panelStatusLight.intensity = Mathf.Max(panelStatusLight.intensity, 180f);
            }

            if (generator != null)
            {
                generator.StartGeneratorPowerOnline();
            }

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast("ELECTRONIC FUSE INSTALLED - TOWER POWER RESTORED! CLIMB UP & REPAIR THE RADIO!", 4.2f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(installFuseObjectiveId))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(installFuseObjectiveId);
            }

            onPowerRestored?.Invoke();
        }

        private Vector3 GetInputSocketWorldPosition()
        {
            return cableInputSocket != null
                ? cableInputSocket.position
                : transform.position + Vector3.up * 0.96f + transform.right * 0.22f;
        }

        private Vector3 GetInputSocketOutwardDirection()
        {
            return cableInputSocket != null
                ? cableInputSocket.forward
                : transform.right;
        }

        private void SetFuseLedColor(Color c)
        {
            if (fuseLedRenderer == null) return;
            Material mat = fuseLedRenderer.material;
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", c * 6f);
            mat.color = c;
        }

        private void BuildConnected3DCable(Vector3 startWorld, Vector3 startOutDir, Vector3 endWorld, Vector3 endOutDir)
        {
            if (_cableLine == null)
            {
                GameObject cableGo = new GameObject("Connected_PowerCable_Line");
                cableGo.transform.SetParent(transform, true);
                _cableLine = cableGo.AddComponent<LineRenderer>();
                _cableLine.useWorldSpace = true;
                _cableLine.startWidth = 0.036f;
                _cableLine.endWidth = 0.036f;
                _cableLine.numCapVertices = 8;
                _cableLine.numCornerVertices = 6;
                _cableLine.textureMode = LineTextureMode.Tile;
                _cableLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                _cableLine.receiveShadows = true;

                if (powerCableMaterial != null)
                {
                    _cableLine.sharedMaterial = powerCableMaterial;
                }
                else
                {
                    Shader lit = Shader.Find("HDRP/Lit") ?? Shader.Find("Sprites/Default");
                    Material mat = new Material(lit);
                    Color blackRubber = new Color(0.055f, 0.058f, 0.065f, 1f);
                    mat.color = blackRubber;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", blackRubber);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.42f);
                    _cableLine.material = mat;
                }
            }

            const int segments = 28;
            _cableLine.positionCount = segments;

            float dist = Vector3.Distance(startWorld, endWorld);
            float tangentLen = Mathf.Clamp(dist * 0.42f, 0.14f, 0.36f);
            float sagDrop = Mathf.Clamp(dist * 0.28f, 0.14f, 0.36f);
            float floorY = Mathf.Min(transform.position.y, generator != null ? generator.transform.position.y : transform.position.y) + 0.045f;

            Vector3 dir0 = startOutDir.sqrMagnitude > 0.001f ? startOutDir.normalized : (endWorld - startWorld).normalized;
            Vector3 dir1 = endOutDir.sqrMagnitude > 0.001f ? endOutDir.normalized : (startWorld - endWorld).normalized;

            Vector3 p0 = startWorld;
            Vector3 p3 = endWorld;
            Vector3 p1 = p0 + dir0 * tangentLen + Vector3.down * sagDrop;
            Vector3 p2 = p3 + dir1 * tangentLen + Vector3.down * sagDrop;

            for (int i = 0; i < segments; i++)
            {
                float t = i / (float)(segments - 1);
                float u = 1f - t;
                Vector3 pt = (u * u * u) * p0
                           + (3f * u * u * t) * p1
                           + (3f * u * t * t) * p2
                           + (t * t * t) * p3;
                pt.y = Mathf.Max(floorY, pt.y);
                _cableLine.SetPosition(i, pt);
            }
        }

        private static bool IsObjectiveCurrently(string id)
        {
            if (ObjectiveManager.Instance == null || string.IsNullOrEmpty(id)) return false;
            StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
            return cur != null && string.Equals(cur.id, id, System.StringComparison.OrdinalIgnoreCase);
        }

        private static AudioClip BuildConnectorSnapClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.28f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float snap = Mathf.Sin(2f * Mathf.PI * 160f * t) * Mathf.Exp(-t * 24f) * 0.50f
                           + Mathf.Sin(2f * Mathf.PI * 1120f * t) * Mathf.Exp(-t * 48f) * 0.42f;
                data[i] = Mathf.Clamp(snap, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PowerBoxCableSnap", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPowerOnlineSurgeClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.45f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float snap = Mathf.Sin(2f * Mathf.PI * 1450f * t) * Mathf.Exp(-t * 50f) * 0.45f;
                float spinFreq = 55f + Mathf.Clamp01(t / 1.1f) * 165f;
                float hum = (Mathf.Sin(2f * Mathf.PI * spinFreq * t) * 0.42f
                           + Mathf.Sin(2f * Mathf.PI * (spinFreq * 2f) * t) * 0.22f)
                           * Mathf.Clamp01(t * 5f) * Mathf.Exp(-Mathf.Max(0f, t - 0.9f) * 3.5f);
                float spark = (Mathf.PerlinNoise(t * 850f, 4.2f) - 0.5f) * 0.35f * Mathf.Exp(-t * 16f);
                data[i] = Mathf.Clamp(snap + hum + spark, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("TowerPowerOnlineSurge", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

