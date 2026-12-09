using System;
using System.Collections.Generic;
using LastSignal.Objectives;
using LastSignal.Player;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LastSignal.World
{
    public class InteractiveCampfire : MonoBehaviour, IInteractable
    {
        public enum CampfireStage
        {
            NeedsWood,
            ReadyToLight,
            ReadyForMeat,
            Cooking,
            MeatReadyToEat,
            Finished
        }

        [Header("Story Objectives")]
        public string addWoodObjectiveId = "add_wood_campfire";
        public string lightFireObjectiveId = "light_campfire";
        public string cookEatObjectiveId = "cook_rabbit_meat";
        public int requiredWoodLogs = 5;
        public float cookingDurationSeconds = 30f;
        public bool requireObjectiveActive = true;
        public float interactionRange = 3.4f;

        [Header("Materials & Meat Asset (Assigned Automatically by Setup Tool)")]
        public Material firewoodBarkMaterial;
        public Material fireParticleMaterial;
        public Material smokeParticleMaterial;
        public Material emberParticleMaterial;
        public GameObject meatModelPrefab;
        public Material meatMaterial;

        [Header("Bowl / Soup Fit & Visual Scaling")]
        public Transform woodStackOrigin;
        public Transform kettleSoupAnchor;
        public float kettleInnerRadius = 0.16f;
        public float logVisualScale = 1.0f;
        public float fireLightCandela = 3400f;
        public float fireLightRange = 15.5f;

        [Header("Story Events (Optional)")]
        public UnityEvent onWoodStackCompleted;
        public UnityEvent onFireLit;
        public UnityEvent onMealCompleted;

        public float InteractionRange => interactionRange;
        public CampfireStage CurrentStage => _stage;
        public int WoodAdded => _woodAdded;
        public int RequiredWood => requiredWoodLogs;
        public bool IsWoodReady => _woodAdded >= requiredWoodLogs;
        public bool IsLit => _stage >= CampfireStage.ReadyForMeat;
        public float CookingSecondsRemaining => Mathf.Max(0f, cookingDurationSeconds - _cookElapsed);

        private CampfireStage _stage = CampfireStage.NeedsWood;
        private int _woodAdded;
        private int _meatPlacedCount;
        private int _meatEatenCount;
        private float _cookElapsed;
        private int _lastDisplayedSecond = -1;

        // Firewood stack
        private Transform _stackParent;
        private readonly List<Transform> _placedLogs = new List<Transform>();
        private readonly List<Vector3> _logFinalLocalPos = new List<Vector3>();
        private readonly List<float> _logDropAnim = new List<float>();

        // Fire FX
        private GameObject _fireFxRoot;
        private ParticleSystem _flamesPs;
        private ParticleSystem _smokePs;
        private ParticleSystem _embersPs;
        private Light _fireLight;

        private Transform _meatParent;
        private readonly List<GameObject> _meatPieces = new List<GameObject>();
        private readonly List<Vector3> _meatBaseLocalPos = new List<Vector3>();
        private GameObject _soupSurfaceObj;
        private Material _meatCookMat;
        private Material _soupLiquidMat;
        private ParticleSystem _steamPs;
        private ParticleSystem _simmerBubblesPs;
        private float _soupFillBlend;
        private float _soupFillTarget;

        // Audio
        private AudioSource _sfxAudio;
        private AudioSource _loopAudio;
        private AudioClip _woodPlaceClip;
        private AudioClip _igniteClip;
        private AudioClip _crackleLoopClip;
        private AudioClip _sizzleClip;
        private AudioClip _eatClip;
        private AudioClip _cookedReadyClip;

        // Pit & kettle world centers
        private Vector3 _pitCenterWorld;
        private Vector3 _kettleCenterWorld;
        private float _kettleRadius = 0.16f;
        private bool _hasPitCenter;
        private Material _runtimeWoodFallbackMat;
        private Material _runtimeEmberBedMat;

        private static readonly Color RawMeatTint = Color.white;
        private static readonly Color CookedMeatTint = new Color(0.56f, 0.34f, 0.20f, 1f);
        private static readonly Color RawFallbackMeatColor = new Color(0.76f, 0.28f, 0.25f, 1f);
        private static readonly Color CookedFallbackMeatColor = new Color(0.40f, 0.19f, 0.08f, 1f);
        private static readonly Color SoupStartColor = new Color(0.54f, 0.36f, 0.06f, 1f);
        private static readonly Color SoupRichCookedColor = new Color(0.42f, 0.24f, 0.04f, 1f);

        private void Awake()
        {
            _sfxAudio = GetComponent<AudioSource>();
            if (_sfxAudio == null)
            {
                _sfxAudio = gameObject.AddComponent<AudioSource>();
                _sfxAudio.spatialBlend = 0.85f;
                _sfxAudio.minDistance = 1.5f;
                _sfxAudio.maxDistance = 16f;
                _sfxAudio.playOnAwake = false;
            }

            _loopAudio = gameObject.AddComponent<AudioSource>();
            _loopAudio.spatialBlend = 0.90f;
            _loopAudio.minDistance = 1.8f;
            _loopAudio.maxDistance = 18f;
            _loopAudio.loop = true;
            _loopAudio.playOnAwake = false;

            _woodPlaceClip = BuildWoodStackClip();
            _igniteClip = BuildIgniteClip();
            _crackleLoopClip = BuildCampfireCrackleLoopClip();
            _sizzleClip = BuildSizzleClip();
            _eatClip = BuildEatCrunchClip();
            _cookedReadyClip = BuildCookedReadyChimeClip();

            ResolveGeometryAndBuildProps();
        }

        private void OnDestroy()
        {
            if (_runtimeWoodFallbackMat != null) Destroy(_runtimeWoodFallbackMat);
            if (_runtimeEmberBedMat != null) Destroy(_runtimeEmberBedMat);
            if (_meatCookMat != null) Destroy(_meatCookMat);
            if (_soupLiquidMat != null) Destroy(_soupLiquidMat);
            if (_woodPlaceClip != null) Destroy(_woodPlaceClip);
            if (_igniteClip != null) Destroy(_igniteClip);
            if (_crackleLoopClip != null) Destroy(_crackleLoopClip);
            if (_sizzleClip != null) Destroy(_sizzleClip);
            if (_eatClip != null) Destroy(_eatClip);
            if (_cookedReadyClip != null) Destroy(_cookedReadyClip);
        }

        private void Update()
        {
            for (int i = 0; i < _logDropAnim.Count; i++)
            {
                if (_logDropAnim[i] >= 1f) continue;

                _logDropAnim[i] = Mathf.MoveTowards(_logDropAnim[i], 1f, Time.deltaTime / 0.18f);
                float u = _logDropAnim[i];
                float easeOut = 1f - (1f - u) * (1f - u);
                if (i < _placedLogs.Count && _placedLogs[i] != null)
                {
                    _placedLogs[i].localPosition = _logFinalLocalPos[i] + Vector3.up * Mathf.Lerp(0.15f, 0f, easeOut);
                }
            }

            if (_soupSurfaceObj != null && _soupSurfaceObj.activeSelf)
            {
                _soupFillBlend = Mathf.MoveTowards(_soupFillBlend, _soupFillTarget, Time.deltaTime * 1.8f);
                float simmerWave = (_stage == CampfireStage.Cooking || _stage == CampfireStage.MeatReadyToEat)
                    ? Mathf.Sin(Time.time * 4.5f) * 0.002f
                    : 0f;
                float soupY = Mathf.Lerp(-0.06f, 0.0f, _soupFillBlend) + simmerWave;
                _soupSurfaceObj.transform.localPosition = new Vector3(0f, soupY, 0f);

                if (_stage == CampfireStage.Cooking || _stage == CampfireStage.MeatReadyToEat)
                {
                    for (int i = 0; i < _meatPieces.Count && i < _meatBaseLocalPos.Count; i++)
                    {
                        if (_meatPieces[i] != null && _meatPieces[i].activeSelf)
                        {
                            float bob = Mathf.Sin(Time.time * 3.2f + i * 2.1f) * 0.0022f;
                            Vector3 baseP = _meatBaseLocalPos[i];
                            _meatPieces[i].transform.localPosition = new Vector3(baseP.x, soupY + baseP.y + bob, baseP.z);
                        }
                    }
                }
            }

            if (_stage == CampfireStage.Cooking)
            {
                _cookElapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(_cookElapsed / Mathf.Max(1f, cookingDurationSeconds));

                ApplyMeatCookProgress(progress);

                if (_soupLiquidMat != null && _soupLiquidMat.HasProperty("_BaseColor"))
                {
                    _soupLiquidMat.SetColor("_BaseColor", Color.Lerp(SoupStartColor, SoupRichCookedColor, progress));
                }

                int secsLeft = Mathf.CeilToInt(Mathf.Max(0f, cookingDurationSeconds - _cookElapsed));
                if (secsLeft != _lastDisplayedSecond)
                {
                    _lastDisplayedSecond = secsLeft;
                    UpdateObjectiveSubtitle(
                        cookEatObjectiveId,
                        $"Cooking rabbit meat soup in the bowl...  {secsLeft}s remaining"
                    );
                }

                if (_cookElapsed >= cookingDurationSeconds)
                {
                    FinishCookingMeat();
                }
            }
        }

        public bool CanInteract()
        {
            if (!enabled || !gameObject.activeInHierarchy) return false;
            if (_stage == CampfireStage.Finished) return false;

            if (_stage == CampfireStage.NeedsWood && requireObjectiveActive)
            {
                bool unlocked = false;

                if (ObjectiveManager.Instance != null)
                {
                    StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                    if (cur != null && string.Equals(cur.id, addWoodObjectiveId, StringComparison.OrdinalIgnoreCase))
                    {
                        unlocked = true;
                    }
                }

                if (!unlocked)
                {
                    FirstPersonTorchController torchCtrl = FindFirstObjectByType<FirstPersonTorchController>();
                    if (torchCtrl != null && torchCtrl.hasTorch && torchCtrl.hasLighter)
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
            FirstPersonAxeController axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();
            FirstPersonTorchController torchCtrl = FindFirstObjectByType<FirstPersonTorchController>();

            switch (_stage)
            {
                case CampfireStage.NeedsWood:
                    if (axeCtrl != null && axeCtrl.firewoodCount <= 0)
                    {
                        return $"NEED FIREWOOD LOGS  ({_woodAdded} / {requiredWoodLogs})";
                    }
                    return $"PUT WOOD IN CAMPFIRE  ({_woodAdded} / {requiredWoodLogs})";

                case CampfireStage.ReadyToLight:
                    if (torchCtrl != null && !torchCtrl.hasLighter)
                    {
                        return "NEED LIGHTER (NEAR PLANE)";
                    }
                    return "MAKE A FIRE";

                case CampfireStage.ReadyForMeat:
                    if (axeCtrl != null && axeCtrl.rabbitMeatCount <= 0)
                    {
                        return "NEED RABBIT MEAT";
                    }
                    return "ADD MEAT TO BOWL";

                case CampfireStage.Cooking:
                    int secs = Mathf.CeilToInt(CookingSecondsRemaining);
                    return $"COOKING MEAT...  {secs}s";

                case CampfireStage.MeatReadyToEat:
                    return $"EAT COOKED MEAT  ({_meatEatenCount} / {_meatPlacedCount})";

                default:
                    return string.Empty;
            }
        }

        public Vector3 GetInteractionCenter()
        {
            if (_stage == CampfireStage.ReadyForMeat || _stage == CampfireStage.Cooking || _stage == CampfireStage.MeatReadyToEat)
            {
                return _kettleCenterWorld;
            }
            if (woodStackOrigin != null) return woodStackOrigin.position + Vector3.up * 0.28f;
            if (_hasPitCenter) return _pitCenterWorld + Vector3.up * 0.28f;
            return transform.position + Vector3.up * 0.35f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            FirstPersonAxeController axeCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonAxeController>()
                : null;
            if (axeCtrl == null) axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            FirstPersonTorchController torchCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonTorchController>()
                : null;
            if (torchCtrl == null) torchCtrl = FindFirstObjectByType<FirstPersonTorchController>();

            FirstPersonController fpCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonController>()
                : null;
            if (fpCtrl == null) fpCtrl = FindFirstObjectByType<FirstPersonController>();

            switch (_stage)
            {
                case CampfireStage.NeedsWood:
                    HandleAddWood(axeCtrl);
                    break;

                case CampfireStage.ReadyToLight:
                    HandleLightFire(axeCtrl, torchCtrl);
                    break;

                case CampfireStage.ReadyForMeat:
                    HandleAddMeatToBowl(axeCtrl);
                    break;

                case CampfireStage.Cooking:
                    if (axeCtrl != null)
                    {
                        int secs = Mathf.CeilToInt(CookingSecondsRemaining);
                        axeCtrl.ShowLogToast($"MEAT IS STILL COOKING - {secs}s REMAINING", 1.8f);
                    }
                    break;

                case CampfireStage.MeatReadyToEat:
                    HandleEatCookedMeat(axeCtrl, fpCtrl);
                    break;
            }
        }

        private void HandleAddWood(FirstPersonAxeController axeCtrl)
        {
            if (axeCtrl != null && !axeCtrl.TryConsumeFirewood(1))
            {
                axeCtrl.ShowLogToast("NEED FIREWOOD LOGS - CHOP TREES WITH AXE", 2.4f);
                return;
            }

            int logIdx = _woodAdded;
            _woodAdded++;

            if (logIdx >= 0 && logIdx < _placedLogs.Count && _placedLogs[logIdx] != null)
            {
                _placedLogs[logIdx].gameObject.SetActive(true);
                _logDropAnim[logIdx] = 0f;
                _placedLogs[logIdx].localPosition = _logFinalLocalPos[logIdx] + Vector3.up * 0.15f;
            }

            PlayOneShot(_woodPlaceClip, 0.85f, UnityEngine.Random.Range(0.92f, 1.08f));

            int clamped = Mathf.Min(_woodAdded, requiredWoodLogs);
            UpdateObjectiveSubtitle(
                addWoodObjectiveId,
                $"Put firewood into the campfire outside the cabin [E]  ({clamped} / {requiredWoodLogs})"
            );

            if (_woodAdded >= requiredWoodLogs)
            {
                _stage = CampfireStage.ReadyToLight;

                if (axeCtrl != null)
                {
                    axeCtrl.ShowLogToast("WOOD ADDED - PRESS [E] TO MAKE A FIRE", 2.6f);
                }

                onWoodStackCompleted?.Invoke();
                CompleteObjective(addWoodObjectiveId);
            }
            else if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast($"ADDED WOOD TO CAMPFIRE  ({_woodAdded} / {requiredWoodLogs})", 1.5f);
            }
        }

        private void HandleLightFire(FirstPersonAxeController axeCtrl, FirstPersonTorchController torchCtrl)
        {
            if (torchCtrl != null && !torchCtrl.hasLighter)
            {
                if (axeCtrl != null) axeCtrl.ShowLogToast("YOU NEED THE LIGHTER NEAR THE PLANE!", 2.4f);
                return;
            }

            IgniteFireFX();
            PlayOneShot(_igniteClip, 0.90f, 1.0f);

            if (_loopAudio != null && _crackleLoopClip != null)
            {
                _loopAudio.clip = _crackleLoopClip;
                _loopAudio.volume = 0.42f;
                _loopAudio.Play();
            }

            _stage = CampfireStage.ReadyForMeat;

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast("CAMPFIRE LIT! PRESS [E] TO ADD RABBIT MEAT TO THE BOWL", 2.8f);
            }

            onFireLit?.Invoke();
            CompleteObjective(lightFireObjectiveId);
        }

        private void HandleAddMeatToBowl(FirstPersonAxeController axeCtrl)
        {
            int available = axeCtrl != null ? axeCtrl.rabbitMeatCount : 3;
            if (available <= 0)
            {
                if (axeCtrl != null) axeCtrl.ShowLogToast("YOU NEED RABBIT MEAT - HUNT RABBITS NEAR THE PLANE", 2.5f);
                return;
            }

            int toCook = Mathf.Min(3, available);
            if (axeCtrl != null)
            {
                axeCtrl.TryConsumeRabbitMeat(toCook);
            }

            _meatPlacedCount = toCook;
            _meatEatenCount = 0;
            _cookElapsed = 0f;
            _lastDisplayedSecond = -1;

            ApplyMeatCookProgress(0f);

            if (_soupSurfaceObj != null)
            {
                _soupSurfaceObj.SetActive(true);
                _soupFillBlend = 0.05f;
                _soupFillTarget = 1.0f;
                if (_soupLiquidMat != null && _soupLiquidMat.HasProperty("_BaseColor"))
                {
                    _soupLiquidMat.SetColor("_BaseColor", SoupStartColor);
                }
            }

            for (int i = 0; i < _meatPieces.Count; i++)
            {
                if (_meatPieces[i] != null)
                {
                    _meatPieces[i].SetActive(i < _meatPlacedCount);
                }
            }

            if (_steamPs != null) _steamPs.Play();
            if (_simmerBubblesPs != null) _simmerBubblesPs.Play();

            PlayOneShot(_sizzleClip, 0.78f, 1.0f);

            _stage = CampfireStage.Cooking;

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast($"COOKING {_meatPlacedCount} RABBIT MEAT IN SOUP - READY IN {Mathf.RoundToInt(cookingDurationSeconds)}s", 2.8f);
            }
        }

        private void FinishCookingMeat()
        {
            _stage = CampfireStage.MeatReadyToEat;

            ApplyMeatCookProgress(1f);
            if (_soupLiquidMat != null && _soupLiquidMat.HasProperty("_BaseColor"))
            {
                _soupLiquidMat.SetColor("_BaseColor", SoupRichCookedColor);
            }

            PlayOneShot(_cookedReadyClip, 0.75f, 1.0f);

            UpdateObjectiveSubtitle(
                cookEatObjectiveId,
                $"Meat soup is ready! Press [E] at the campfire bowl to eat  (0 / {_meatPlacedCount})"
            );

            FirstPersonAxeController axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();
            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast("MEAT SOUP IS COOKED! PRESS [E] AT THE CAMPFIRE BOWL TO EAT", 3.4f);
            }
        }

        private void HandleEatCookedMeat(FirstPersonAxeController axeCtrl, FirstPersonController fpCtrl)
        {
            int pieceIdx = _meatEatenCount;
            _meatEatenCount++;

            if (pieceIdx >= 0 && pieceIdx < _meatPieces.Count && _meatPieces[pieceIdx] != null)
            {
                _meatPieces[pieceIdx].SetActive(false);
            }

            // Lower the golden soup level gently with each portion eaten
            float remainingRatio = Mathf.Clamp01(1f - (_meatEatenCount / (float)Mathf.Max(1, _meatPlacedCount)));
            _soupFillTarget = remainingRatio * 0.92f;

            PlayOneShot(_eatClip, 0.85f, UnityEngine.Random.Range(0.94f, 1.06f));

            if (fpCtrl != null)
            {
                fpCtrl.RestoreFullStamina();
            }

            UpdateObjectiveSubtitle(
                cookEatObjectiveId,
                $"Press [E] at the campfire bowl to eat cooked meat  ({_meatEatenCount} / {_meatPlacedCount})"
            );

            if (_meatEatenCount >= _meatPlacedCount)
            {
                _stage = CampfireStage.Finished;

                if (_soupSurfaceObj != null) _soupSurfaceObj.SetActive(false);
                if (_steamPs != null) _steamPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (_simmerBubblesPs != null) _simmerBubblesPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);

                if (axeCtrl != null)
                {
                    axeCtrl.ShowLogToast("WELL FED! COOKED RABBIT SOUP EATEN", 3.2f);
                }

                onMealCompleted?.Invoke();
                CompleteObjective(cookEatObjectiveId);

                if (IslandTimeOfDayController.Instance != null)
                {
                    IslandTimeOfDayController.Instance.TransitionToNight(
                        IslandTimeOfDayController.Instance.nightTransitionDuration
                    );
                }
            }
            else if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast($"ATE COOKED MEAT  ({_meatEatenCount} / {_meatPlacedCount})", 1.8f);
            }
        }

        private void ApplyMeatCookProgress(float progress)
        {
            if (_meatCookMat == null) return;
            bool hasTex = _meatCookMat.HasProperty("_BaseColorMap") && _meatCookMat.GetTexture("_BaseColorMap") != null;
            Color curCol = hasTex
                ? Color.Lerp(RawMeatTint, CookedMeatTint, progress)
                : Color.Lerp(RawFallbackMeatColor, CookedFallbackMeatColor, progress);

            if (_meatCookMat.HasProperty("_BaseColor")) _meatCookMat.SetColor("_BaseColor", curCol);
            if (_meatCookMat.HasProperty("_Smoothness")) _meatCookMat.SetFloat("_Smoothness", Mathf.Lerp(0.45f, 0.34f, progress));
        }

        private void ResolveGeometryAndBuildProps()
        {
            Vector3 pitCenter = transform.position;
            float pitGroundY = transform.position.y;
            float detectedPitDiameter = 0.78f;

            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            bool foundBurnt = false;
            bool foundRock = false;
            bool foundKettle = false;
            Bounds burntBounds = default;
            Bounds rockBounds = default;
            Bounds kettleBounds = default;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                string low = r.gameObject.name.ToLowerInvariant();

                if (low.Contains("burnt"))
                {
                    if (!foundBurnt) { burntBounds = r.bounds; foundBurnt = true; }
                    else burntBounds.Encapsulate(r.bounds);
                }
                else if (low.Contains("rock"))
                {
                    if (!foundRock) { rockBounds = r.bounds; foundRock = true; }
                    else rockBounds.Encapsulate(r.bounds);
                }
                else if (low.Contains("kettle") || low.Contains("pot") || low.Contains("bowl"))
                {
                    if (!foundKettle) { kettleBounds = r.bounds; foundKettle = true; }
                    else kettleBounds.Encapsulate(r.bounds);
                }
            }

            if (foundBurnt)
            {
                pitCenter = new Vector3(burntBounds.center.x, burntBounds.min.y + 0.05f, burntBounds.center.z);
                pitGroundY = burntBounds.min.y + 0.05f;
                detectedPitDiameter = Mathf.Clamp(Mathf.Max(burntBounds.size.x, burntBounds.size.z), 0.45f, 1.15f);
            }
            else if (foundRock)
            {
                pitCenter = new Vector3(rockBounds.center.x, rockBounds.min.y + 0.07f, rockBounds.center.z);
                pitGroundY = rockBounds.min.y + 0.07f;
                detectedPitDiameter = Mathf.Clamp(Mathf.Max(rockBounds.size.x, rockBounds.size.z) * 0.62f, 0.45f, 1.15f);
            }

            if (woodStackOrigin != null)
            {
                pitCenter = woodStackOrigin.position;
            }
            else
            {
                pitCenter.y = pitGroundY;
            }

            _pitCenterWorld = pitCenter;
            _hasPitCenter = true;

            if (foundKettle)
            {
                // Exact inside-the-bowl cauldron belly geometry:
                _kettleCenterWorld = new Vector3(
                    kettleBounds.center.x,
                    kettleBounds.min.y + kettleBounds.size.y * 0.36f,
                    kettleBounds.center.z
                );
                _kettleRadius = Mathf.Clamp(Mathf.Min(kettleBounds.size.x, kettleBounds.size.z) * 0.39f, 0.10f, 0.32f);
            }
            else if (kettleSoupAnchor != null)
            {
                _kettleCenterWorld = kettleSoupAnchor.position;
                _kettleRadius = Mathf.Clamp(kettleInnerRadius, 0.10f, 0.32f);
            }
            else
            {
                _kettleCenterWorld = _pitCenterWorld + Vector3.up * 0.52f;
                _kettleRadius = 0.16f;
            }

            BuildFirewoodStack(detectedPitDiameter);
            BuildCampfireFX(detectedPitDiameter);
            BuildKettleMeatAndSteam();
        }

        private void BuildFirewoodStack(float detectedPitDiameter)
        {
            GameObject stackGo = new GameObject("PlacedWoodStack");
            stackGo.transform.position = _pitCenterWorld;
            stackGo.transform.rotation = transform.rotation;
            stackGo.transform.localScale = Vector3.one;
            stackGo.transform.SetParent(transform, true);
            _stackParent = stackGo.transform;

            Material mat = firewoodBarkMaterial;
            if (mat == null)
            {
                Shader hdrpLit = Shader.Find("HDRP/Lit");
                _runtimeWoodFallbackMat = new Material(hdrpLit != null ? hdrpLit : Shader.Find("Standard"));
                if (_runtimeWoodFallbackMat.HasProperty("_BaseColor")) _runtimeWoodFallbackMat.SetColor("_BaseColor", new Color(0.27f, 0.16f, 0.09f, 1f));
                if (_runtimeWoodFallbackMat.HasProperty("_Smoothness")) _runtimeWoodFallbackMat.SetFloat("_Smoothness", 0.18f);
                mat = _runtimeWoodFallbackMat;
            }

            int count = Mathf.Max(1, requiredWoodLogs);
            float scaleFit = Mathf.Clamp(detectedPitDiameter / 0.78f, 0.72f, 1.35f) * Mathf.Max(0.4f, logVisualScale);
            float logRadius = 0.048f * scaleFit;
            float logHalfLen = 0.24f * scaleFit;

            for (int i = 0; i < count; i++)
            {
                GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                log.name = $"CampfireWoodLog_{i + 1}";
                Destroy(log.GetComponent<Collider>());

                log.transform.SetParent(_stackParent, false);
                log.transform.localScale = new Vector3(logRadius * 2f, logHalfLen, logRadius * 2f);

                Vector3 lpos;
                Quaternion lrot;

                if (i < 2)
                {
                    float yaw = (i == 0) ? 24f : -62f;
                    float yOff = 0.045f * scaleFit + i * 0.04f * scaleFit;
                    lpos = new Vector3((i == 0 ? -0.03f : 0.03f) * scaleFit, yOff, (i == 0 ? 0.02f : -0.02f) * scaleFit);
                    lrot = Quaternion.Euler(86f, yaw, 0f);
                }
                else
                {
                    int upperIdx = i - 2;
                    int upperTotal = Mathf.Max(1, count - 2);
                    float angleDeg = upperIdx * (360f / upperTotal) + 18f;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    float ringR = 0.11f * scaleFit;
                    lpos = new Vector3(Mathf.Cos(rad) * ringR, 0.135f * scaleFit, Mathf.Sin(rad) * ringR);
                    Vector3 toCenter = new Vector3(-Mathf.Cos(rad), 0.72f, -Mathf.Sin(rad)).normalized;
                    lrot = Quaternion.FromToRotation(Vector3.up, toCenter);
                }

                log.transform.localPosition = lpos;
                log.transform.localRotation = lrot;

                MeshRenderer mr = log.GetComponent<MeshRenderer>();
                if (mr != null && mat != null) mr.sharedMaterial = mat;

                log.SetActive(false);
                _placedLogs.Add(log.transform);
                _logFinalLocalPos.Add(lpos);
                _logDropAnim.Add(1f);
            }
        }

        private void BuildCampfireFX(float pitDiameter)
        {
            _fireFxRoot = new GameObject("Campfire_ActiveFireFX");
            _fireFxRoot.transform.position = _pitCenterWorld + Vector3.up * 0.06f;
            _fireFxRoot.transform.rotation = Quaternion.identity;
            _fireFxRoot.transform.localScale = Vector3.one;
            _fireFxRoot.transform.SetParent(transform, true);

            float fScale = Mathf.Clamp(pitDiameter / 0.75f, 0.65f, 1.25f);

            GameObject emberBed = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            emberBed.name = "GlowingEmberBed";
            Destroy(emberBed.GetComponent<Collider>());
            emberBed.transform.SetParent(_fireFxRoot.transform, false);
            emberBed.transform.localPosition = new Vector3(0f, -0.01f, 0f);
            emberBed.transform.localScale = new Vector3(0.42f * fScale, 0.025f, 0.42f * fScale);

            Shader hdrpLit = Shader.Find("HDRP/Lit");
            _runtimeEmberBedMat = new Material(hdrpLit != null ? hdrpLit : Shader.Find("Standard"));
            if (_runtimeEmberBedMat.HasProperty("_BaseColor")) _runtimeEmberBedMat.SetColor("_BaseColor", new Color(0.14f, 0.04f, 0.01f, 1f));
            if (_runtimeEmberBedMat.HasProperty("_EmissiveColor"))
            {
                _runtimeEmberBedMat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                _runtimeEmberBedMat.SetColor("_EmissiveColor", new Color(1.0f, 0.28f, 0.03f) * 14f);
            }
            if (_runtimeEmberBedMat.HasProperty("_Smoothness")) _runtimeEmberBedMat.SetFloat("_Smoothness", 0.12f);
            emberBed.GetComponent<MeshRenderer>().sharedMaterial = _runtimeEmberBedMat;

            GameObject flameObj = new GameObject("Campfire_Flames");
            flameObj.transform.SetParent(_fireFxRoot.transform, false);
            flameObj.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            flameObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _flamesPs = flameObj.AddComponent<ParticleSystem>();
            _flamesPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var fMain = _flamesPs.main;
            fMain.playOnAwake = false;
            fMain.duration = 4f;
            fMain.loop = true;
            fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.78f);
            fMain.startSpeed = new ParticleSystem.MinMaxCurve(0.32f * fScale, 0.65f * fScale);
            fMain.startSize3D = true;
            fMain.startSizeX = new ParticleSystem.MinMaxCurve(0.30f * fScale, 0.50f * fScale);
            fMain.startSizeY = new ParticleSystem.MinMaxCurve(0.50f * fScale, 0.85f * fScale);
            fMain.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
            fMain.startRotation = new ParticleSystem.MinMaxCurve(-0.22f, 0.22f);
            fMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fMain.maxParticles = 45;

            var fEm = _flamesPs.emission;
            fEm.rateOverTime = 16f;

            var fShape = _flamesPs.shape;
            fShape.shapeType = ParticleSystemShapeType.Circle;
            fShape.radius = 0.16f * fScale;

            var fSize = _flamesPs.sizeOverLifetime;
            fSize.enabled = true;
            fSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.60f),
                new Keyframe(0.30f, 1.10f),
                new Keyframe(1f, 0.22f)
            ));

            var fCol = _flamesPs.colorOverLifetime;
            fCol.enabled = true;
            Gradient fg = new Gradient();
            fg.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.90f, 0.45f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.08f), 0.55f), new GradientColorKey(new Color(0.55f, 0.08f, 0.01f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.15f), new GradientAlphaKey(0.68f, 0.65f), new GradientAlphaKey(0f, 1f) }
            );
            fCol.color = new ParticleSystem.MinMaxGradient(fg);

            var fSheet = _flamesPs.textureSheetAnimation;
            fSheet.enabled = true;
            fSheet.numTilesX = 7;
            fSheet.numTilesY = 7;
            fSheet.cycleCount = 1;

            var fRend = flameObj.GetComponent<ParticleSystemRenderer>();
            if (fireParticleMaterial != null) fRend.sharedMaterial = fireParticleMaterial;
            fRend.shadowCastingMode = ShadowCastingMode.Off;
            fRend.receiveShadows = false;

            GameObject emberObj = new GameObject("Campfire_Embers");
            emberObj.transform.SetParent(_fireFxRoot.transform, false);
            emberObj.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            emberObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _embersPs = emberObj.AddComponent<ParticleSystem>();
            _embersPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var eMain = _embersPs.main;
            eMain.playOnAwake = false;
            eMain.duration = 4f;
            eMain.loop = true;
            eMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            eMain.startSpeed = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
            eMain.startSize = new ParticleSystem.MinMaxCurve(0.024f, 0.055f);
            eMain.simulationSpace = ParticleSystemSimulationSpace.World;
            eMain.maxParticles = 40;

            var eEm = _embersPs.emission;
            eEm.rateOverTime = 8f;

            var eShape = _embersPs.shape;
            eShape.shapeType = ParticleSystemShapeType.Cone;
            eShape.angle = 22f;
            eShape.radius = 0.18f * fScale;

            var eNoise = _embersPs.noise;
            eNoise.enabled = true;
            eNoise.strength = 0.65f;
            eNoise.frequency = 0.75f;

            var eCol = _embersPs.colorOverLifetime;
            eCol.enabled = true;
            Gradient eg = new Gradient();
            eg.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.88f, 0.36f), 0f), new GradientColorKey(new Color(1f, 0.36f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) }
            );
            eCol.color = new ParticleSystem.MinMaxGradient(eg);

            var eRend = emberObj.GetComponent<ParticleSystemRenderer>();
            if (emberParticleMaterial != null) eRend.sharedMaterial = emberParticleMaterial;
            eRend.shadowCastingMode = ShadowCastingMode.Off;
            eRend.receiveShadows = false;

            GameObject smokeObj = new GameObject("Campfire_Smoke");
            smokeObj.transform.SetParent(_fireFxRoot.transform, false);
            smokeObj.transform.localPosition = new Vector3(0f, 0.32f * fScale, 0f);
            smokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _smokePs = smokeObj.AddComponent<ParticleSystem>();
            _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sMain = _smokePs.main;
            sMain.playOnAwake = false;
            sMain.duration = 6f;
            sMain.loop = true;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.4f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.32f * fScale, 0.62f * fScale);
            sMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sMain.startColor = new ParticleSystem.MinMaxGradient(new Color(0.38f, 0.36f, 0.35f, 0.22f), new Color(0.28f, 0.28f, 0.30f, 0.30f));
            sMain.simulationSpace = ParticleSystemSimulationSpace.World;
            sMain.maxParticles = 35;

            var sEm = _smokePs.emission;
            sEm.rateOverTime = 4.2f;

            var sShape = _smokePs.shape;
            sShape.shapeType = ParticleSystemShapeType.Cone;
            sShape.angle = 12f;
            sShape.radius = 0.14f * fScale;

            var sSize = _smokePs.sizeOverLifetime;
            sSize.enabled = true;
            sSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.2f)));

            var sCol = _smokePs.colorOverLifetime;
            sCol.enabled = true;
            Gradient sg = new Gradient();
            sg.SetKeys(
                new[] { new GradientColorKey(new Color(0.42f, 0.36f, 0.32f), 0f), new GradientColorKey(new Color(0.48f, 0.48f, 0.50f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.30f, 0.18f), new GradientAlphaKey(0.14f, 0.65f), new GradientAlphaKey(0f, 1f) }
            );
            sCol.color = new ParticleSystem.MinMaxGradient(sg);

            var sRend = smokeObj.GetComponent<ParticleSystemRenderer>();
            if (smokeParticleMaterial != null) sRend.sharedMaterial = smokeParticleMaterial;
            sRend.shadowCastingMode = ShadowCastingMode.Off;
            sRend.receiveShadows = false;

            GameObject lightObj = new GameObject("Campfire_FireLight");
            lightObj.transform.SetParent(_fireFxRoot.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.45f * fScale, 0f);

            _fireLight = lightObj.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.color = new Color(1f, 0.48f, 0.14f);
            _fireLight.range = fireLightRange;
            _fireLight.shadows = LightShadows.Soft;
            _fireLight.shadowNearPlane = 0.18f;
            lightObj.AddComponent<HDAdditionalLightData>();
            _fireLight.lightUnit = LightUnit.Candela;
            _fireLight.intensity = fireLightCandela;

            CrashFireFlicker flicker = lightObj.AddComponent<CrashFireFlicker>();
            flicker.baseIntensity = fireLightCandela;
            flicker.flickerAmplitude = fireLightCandela * 0.24f;
            flicker.flickerSpeed = 6.5f;
            flicker.positionJitter = 0.03f;

            _fireFxRoot.SetActive(false);
        }

        private void BuildKettleMeatAndSteam()
        {
            GameObject meatRoot = new GameObject("Campfire_KettleMeat");
            meatRoot.transform.position = _kettleCenterWorld;
            meatRoot.transform.rotation = Quaternion.identity;
            meatRoot.transform.localScale = Vector3.one;
            meatRoot.transform.SetParent(transform, true);
            _meatParent = meatRoot.transform;

            Shader hdrpLit = Shader.Find("HDRP/Lit");

            _soupSurfaceObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _soupSurfaceObj.name = "Kettle_YellowSoup";
            Destroy(_soupSurfaceObj.GetComponent<Collider>());
            _soupSurfaceObj.transform.SetParent(_meatParent, false);
            _soupSurfaceObj.transform.localPosition = Vector3.zero;
            float soupDiameter = _kettleRadius * 1.90f;
            _soupSurfaceObj.transform.localScale = new Vector3(soupDiameter, 0.002f, soupDiameter);

            _soupLiquidMat = new Material(hdrpLit != null ? hdrpLit : Shader.Find("Standard"));
            if (_soupLiquidMat.HasProperty("_BaseColor")) _soupLiquidMat.SetColor("_BaseColor", SoupStartColor);
            if (_soupLiquidMat.HasProperty("_Smoothness")) _soupLiquidMat.SetFloat("_Smoothness", 0.65f);
            if (_soupLiquidMat.HasProperty("_Metallic")) _soupLiquidMat.SetFloat("_Metallic", 0.0f);
            MeshRenderer soupMr = _soupSurfaceObj.GetComponent<MeshRenderer>();
            soupMr.sharedMaterial = _soupLiquidMat;
            soupMr.shadowCastingMode = ShadowCastingMode.Off;
            soupMr.receiveShadows = true;
            _soupSurfaceObj.SetActive(false);

#if UNITY_EDITOR
            if (meatModelPrefab == null)
            {
                meatModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/meat/source/EXPORT/EXPORT/MEAT.FBX");
            }
            if (meatMaterial == null)
            {
                meatMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/meat/Meat_HDRP.mat");
            }
#endif

            if (meatMaterial != null)
            {
                _meatCookMat = new Material(meatMaterial);
            }
            else
            {
                _meatCookMat = new Material(hdrpLit != null ? hdrpLit : Shader.Find("Standard"));
#if UNITY_EDITOR
                Texture2D meatTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/meat/textures/c2d3177ceec16d2265035577774fc452.jpeg");
                if (meatTex != null && _meatCookMat.HasProperty("_BaseColorMap"))
                {
                    _meatCookMat.SetTexture("_BaseColorMap", meatTex);
                    if (_meatCookMat.HasProperty("_BaseColor")) _meatCookMat.SetColor("_BaseColor", RawMeatTint);
                }
                else
#endif
                if (_meatCookMat.HasProperty("_BaseColor"))
                {
                    _meatCookMat.SetColor("_BaseColor", RawFallbackMeatColor);
                }
                if (_meatCookMat.HasProperty("_Smoothness")) _meatCookMat.SetFloat("_Smoothness", 0.42f);
                if (_meatCookMat.HasProperty("_Metallic")) _meatCookMat.SetFloat("_Metallic", 0f);
            }

            float ringR = _kettleRadius * 0.37f;
            Vector3[] offsets =
            {
                new Vector3(-ringR * 0.90f, 0f, -ringR * 0.48f),
                new Vector3( ringR * 0.90f, 0f, -ringR * 0.36f),
                new Vector3( 0f,            0f,  ringR * 0.88f)
            };
            float[] yaws = { 22f, -110f, 142f };

            float targetMeatMaxDim = Mathf.Clamp(_kettleRadius * 0.78f, 0.08f, 0.22f);

            for (int i = 0; i < 3; i++)
            {
                GameObject holder = new GameObject($"CookingRabbitMeat_{i + 1}");
                holder.transform.SetParent(_meatParent, false);
                holder.transform.localPosition = offsets[i];
                holder.transform.localRotation = Quaternion.identity;
                holder.transform.localScale = Vector3.one;

                if (meatModelPrefab != null)
                {
                    GameObject meshInst = Instantiate(meatModelPrefab, holder.transform);
                    meshInst.name = "MeatMesh";
                    meshInst.transform.localPosition = Vector3.zero;
                    meshInst.transform.localRotation = Quaternion.identity;
                    meshInst.transform.localScale = Vector3.one;

                    foreach (Collider c in meshInst.GetComponentsInChildren<Collider>(true))
                    {
                        Destroy(c);
                    }

                    Renderer[] mRends = meshInst.GetComponentsInChildren<Renderer>(true);
                    for (int rIdx = 0; rIdx < mRends.Length; rIdx++)
                    {
                        mRends[rIdx].sharedMaterial = _meatCookMat;
                        mRends[rIdx].shadowCastingMode = ShadowCastingMode.On;
                        mRends[rIdx].receiveShadows = true;
                    }

                    if (TryComputeExactWorldBounds(meshInst, out Bounds worldB))
                    {
                        Vector3 sz = worldB.size;

                        if (sz.z < sz.y && sz.z <= sz.x)
                        {
                            meshInst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                        }
                        else if (sz.x < sz.y && sz.x < sz.z)
                        {
                            meshInst.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        }

                        if (TryComputeExactWorldBounds(meshInst, out Bounds flatB))
                        {
                            float maxHoriz = Mathf.Max(flatB.size.x, flatB.size.z);
                            float maxAll = Mathf.Max(maxHoriz, flatB.size.y);
                            if (maxAll > 0.0001f)
                            {
                                float normScale = targetMeatMaxDim / maxAll;
                                meshInst.transform.localScale = Vector3.one * normScale;
                            }
                        }

                        if (TryComputeExactWorldBounds(meshInst, out Bounds finalB))
                        {
                            Vector3 delta = new Vector3(
                                holder.transform.position.x - finalB.center.x,
                                (holder.transform.position.y - 0.002f) - finalB.min.y,
                                holder.transform.position.z - finalB.center.z
                            );
                            meshInst.transform.position += delta;
                        }
                    }
                }
                else
                {
                    GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    fallback.name = "MeatMesh";
                    Destroy(fallback.GetComponent<Collider>());
                    fallback.transform.SetParent(holder.transform, false);
                    fallback.transform.localScale = new Vector3(targetMeatMaxDim, targetMeatMaxDim * 0.42f, targetMeatMaxDim * 0.74f);
                    fallback.GetComponent<MeshRenderer>().sharedMaterial = _meatCookMat;
                }

                holder.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
                holder.transform.localScale = new Vector3(1f, 1.65f, 1f);
                holder.SetActive(false);
                _meatPieces.Add(holder);
                _meatBaseLocalPos.Add(offsets[i]);
            }

            GameObject bubbleObj = new GameObject("Soup_SimmerBubbles");
            bubbleObj.transform.SetParent(_meatParent, false);
            bubbleObj.transform.localPosition = new Vector3(0f, 0.015f, 0f);
            bubbleObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _simmerBubblesPs = bubbleObj.AddComponent<ParticleSystem>();
            _simmerBubblesPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var bMain = _simmerBubblesPs.main;
            bMain.playOnAwake = false;
            bMain.duration = 3f;
            bMain.loop = true;
            bMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            bMain.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            bMain.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.030f);
            bMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.86f, 0.35f, 0.72f), new Color(1.0f, 0.94f, 0.60f, 0.82f));
            bMain.simulationSpace = ParticleSystemSimulationSpace.World;
            bMain.maxParticles = 24;

            var bEm = _simmerBubblesPs.emission;
            bEm.rateOverTime = 11f;

            var bShape = _simmerBubblesPs.shape;
            bShape.shapeType = ParticleSystemShapeType.Circle;
            bShape.radius = _kettleRadius * 0.72f;

            var bSize = _simmerBubblesPs.sizeOverLifetime;
            bSize.enabled = true;
            bSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.7f, 1.0f), new Keyframe(1f, 0.0f)));

            var bRend = bubbleObj.GetComponent<ParticleSystemRenderer>();
            if (smokeParticleMaterial != null) bRend.sharedMaterial = smokeParticleMaterial;
            bRend.shadowCastingMode = ShadowCastingMode.Off;
            bRend.receiveShadows = false;

            GameObject steamObj = new GameObject("Cooking_Steam");
            steamObj.transform.SetParent(_meatParent, false);
            steamObj.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            steamObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            _steamPs = steamObj.AddComponent<ParticleSystem>();
            _steamPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var stMain = _steamPs.main;
            stMain.playOnAwake = false;
            stMain.duration = 4f;
            stMain.loop = true;
            stMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            stMain.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            stMain.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
            stMain.startColor = new ParticleSystem.MinMaxGradient(new Color(0.95f, 0.93f, 0.86f, 0.26f));
            stMain.simulationSpace = ParticleSystemSimulationSpace.World;
            stMain.maxParticles = 24;

            var stEm = _steamPs.emission;
            stEm.rateOverTime = 5.5f;

            var stShape = _steamPs.shape;
            stShape.shapeType = ParticleSystemShapeType.Circle;
            stShape.radius = _kettleRadius * 0.65f;

            var stSize = _steamPs.sizeOverLifetime;
            stSize.enabled = true;
            stSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 2.0f)));

            var stCol = _steamPs.colorOverLifetime;
            stCol.enabled = true;
            Gradient stg = new Gradient();
            stg.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.92f, 0.92f, 0.95f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.28f, 0.2f), new GradientAlphaKey(0f, 1f) }
            );
            stCol.color = new ParticleSystem.MinMaxGradient(stg);

            var stRend = steamObj.GetComponent<ParticleSystemRenderer>();
            if (smokeParticleMaterial != null) stRend.sharedMaterial = smokeParticleMaterial;
            stRend.shadowCastingMode = ShadowCastingMode.Off;
            stRend.receiveShadows = false;
        }

        private static bool TryComputeExactWorldBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            bool hasAny = false;

            MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                MeshFilter mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;

                Bounds lb = mf.sharedMesh.bounds;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 wp = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            if (!hasAny) { bounds = new Bounds(wp, Vector3.zero); hasAny = true; }
                            else bounds.Encapsulate(wp);
                        }
                    }
                }
            }

            return hasAny;
        }

        private void IgniteFireFX()
        {
            if (_fireFxRoot == null) return;
            _fireFxRoot.SetActive(true);
            if (_flamesPs != null) _flamesPs.Play();
            if (_embersPs != null) _embersPs.Play();
            if (_smokePs != null) _smokePs.Play();
        }

        private void UpdateObjectiveSubtitle(string objectiveId, string subtitle)
        {
            if (ObjectiveManager.Instance == null || string.IsNullOrEmpty(objectiveId)) return;
            StoryObjective obj = ObjectiveManager.Instance.GetObjectiveById(objectiveId);
            if (obj != null) obj.subtitle = subtitle;
        }

        private void CompleteObjective(string objectiveId)
        {
            if (ObjectiveManager.Instance == null || string.IsNullOrEmpty(objectiveId)) return;
            ObjectiveManager.Instance.CompleteObjectiveById(objectiveId);
        }

        private void PlayOneShot(AudioClip clip, float volume, float pitch)
        {
            if (_sfxAudio == null || clip == null) return;
            _sfxAudio.pitch = pitch;
            _sfxAudio.PlayOneShot(clip, volume);
        }

        private static AudioClip BuildWoodStackClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.22f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 22f);
                float clack = Mathf.Sin(2f * Mathf.PI * 195f * t) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * 340f * t) * 0.30f
                            + Mathf.Sin(2f * Mathf.PI * 105f * t) * 0.40f;
                float crisp = (Mathf.PerlinNoise(t * 240f, 1.7f) - 0.5f) * 0.45f * Mathf.Exp(-t * 48f);
                data[i] = Mathf.Clamp((clack * env + crisp) * 0.65f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("CampfireWoodStackThud", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildIgniteClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.65f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float flick = (t < 0.06f) ? Mathf.Sin(2f * Mathf.PI * 2600f * t) * Mathf.Exp(-t * 85f) * 0.55f : 0f;
                float whooshEnv = Mathf.Clamp01((t - 0.04f) * 14f) * Mathf.Exp(-Mathf.Max(0f, t - 0.08f) * 5.2f);
                float noise = (Mathf.PerlinNoise(t * 160f, 4.3f) - 0.5f) * 1.4f + Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.35f;
                data[i] = Mathf.Clamp((flick + noise * whooshEnv) * 0.72f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("CampfireIgniteWhoosh", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildCampfireCrackleLoopClip()
        {
            const int sr = 22050;
            int n = sr * 2;
            float[] data = new float[n];
            var rng = new System.Random(42);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float rumble = (Mathf.PerlinNoise(t * 28f, 2.5f) - 0.5f) * 0.25f
                             + Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.08f;
                float pop = (rng.NextDouble() < 0.0022) ? ((float)rng.NextDouble() * 2f - 1f) * 0.65f : 0f;
                data[i] = Mathf.Clamp(rumble + pop, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("CampfireCrackleLoop", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildSizzleClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.75f);
            float[] data = new float[n];
            var rng = new System.Random(101);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t * 12f) * Mathf.Exp(-t * 3.2f);
                float hiss = ((float)rng.NextDouble() * 2f - 1f) * 0.35f;
                data[i] = Mathf.Clamp(hiss * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("MeatSizzleStart", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildCookedReadyChimeClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.50f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 6.5f);
                float tone = Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.35f
                           + Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.30f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("MeatCookedReady", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildEatCrunchClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.32f);
            float[] data = new float[n];
            var rng = new System.Random(77);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float burst1 = Mathf.Exp(-Mathf.Pow((t - 0.06f) * 28f, 2f));
                float burst2 = Mathf.Exp(-Mathf.Pow((t - 0.19f) * 26f, 2f));
                float crunch = ((float)rng.NextDouble() * 2f - 1f) * 0.45f * (burst1 + burst2 * 0.85f);
                data[i] = Mathf.Clamp(crunch, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("EatMeatCrunch", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
