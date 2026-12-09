using System;
using System.Collections.Generic;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.Objectives
{
    [Serializable]
    public class StoryObjective
    {
        public string id = "objective_1";

        public string title = "FIND THE SHELTER CABIN";

        public string subtitle = "Follow the jungle path up the canyon";

        [Header("3D Waypoint Marker")]
        public Transform waypointTarget;
        public string waypointLabel = "SHELTER CABIN";
        public float waypointHeightOffset = 1.6f;

        [Header("Completion")]
        public bool autoCompleteOnReach = true;
        public float arrivalRadius = 4.2f;

        [Header("Story Events (Optional)")]
        public UnityEvent onStarted;
        public UnityEvent onCompleted;
    }

    public class ObjectiveManager : MonoBehaviour
    {
        public static ObjectiveManager Instance { get; private set; }

        public enum DisplayPhase
        {
            Hidden,
            FadingIn,
            Active,
            CompletedHold,
            FadingOut,
            GapPause
        }

        [Header("Player Reference (Auto-Detected if Empty)")]
        public Transform playerTransform;

        [Header("Ordered Story Objectives")]
        public List<StoryObjective> objectives = new List<StoryObjective>();

        [Header("Transition Timing (Seconds)")]
        public float fadeInDuration = 0.75f;
        public float completedHoldDuration = 1.55f;
        public float fadeOutDuration = 1.20f;
        public float betweenObjectivesPause = 0.45f;

        [Header("Optional Audio")]
        public AudioClip objectiveCompleteSound;
        public AudioClip newObjectiveSound;

        public StoryObjective CurrentObjective =>
            (_currentIndex >= 0 && _currentIndex < objectives.Count) ? objectives[_currentIndex] : null;
        public int CurrentIndex => _currentIndex;
        public DisplayPhase CurrentPhase => _phase;
        public float BannerAlpha => _bannerAlpha;
        public float BannerSlideOffsetY => _bannerSlideY;
        public float WaypointAlpha => _waypointAlpha;
        public bool IsShowingCompletion => _phase == DisplayPhase.CompletedHold || _phase == DisplayPhase.FadingOut;
        public bool AllObjectivesComplete => _allComplete;

        public event Action<StoryObjective> OnObjectiveStarted;
        public event Action<StoryObjective> OnObjectiveCompleted;

        private int _currentIndex = -1;
        private DisplayPhase _phase = DisplayPhase.Hidden;
        private float _phaseTimer;
        private float _bannerAlpha;
        private float _bannerSlideY;
        private float _waypointAlpha;
        private bool _allComplete;
        private AudioSource _audio;
        private readonly HashSet<string> _preCompletedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _audio = GetComponent<AudioSource>();
        }

        private void Start()
        {
            if (playerTransform == null)
            {
                FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
                if (fp != null) playerTransform = fp.transform;
            }

            if (objectives.Count > 0)
            {
                StartObjectiveAt(0);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
                if (fp != null) playerTransform = fp.transform;
            }

            UpdatePhaseTransition(Time.deltaTime);

            if ((_phase == DisplayPhase.Active || _phase == DisplayPhase.FadingIn) &&
                CurrentObjective != null &&
                CurrentObjective.autoCompleteOnReach &&
                CurrentObjective.waypointTarget != null &&
                playerTransform != null)
            {
                Vector3 p = playerTransform.position;
                Vector3 t = CurrentObjective.waypointTarget.position;
                float distXZ = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(t.x, t.z));
                float distY = Mathf.Abs(p.y - t.y);
                if (distXZ <= CurrentObjective.arrivalRadius && distY <= 4.5f)
                {
                    CompleteCurrentObjective();
                }
            }
        }

        private void UpdatePhaseTransition(float dt)
        {
            switch (_phase)
            {
                case DisplayPhase.Hidden:
                    _bannerAlpha = 0f;
                    _waypointAlpha = 0f;
                    _bannerSlideY = 0f;
                    break;

                case DisplayPhase.FadingIn:
                {
                    _phaseTimer += dt;
                    float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.05f, fadeInDuration));
                    float eased = SmoothOutCubic(u);
                    _bannerAlpha = eased;
                    _waypointAlpha = eased;
                    _bannerSlideY = Mathf.Lerp(12f, 0f, eased);

                    if (u >= 1f)
                    {
                        _phase = DisplayPhase.Active;
                        _phaseTimer = 0f;
                        _bannerAlpha = 1f;
                        _waypointAlpha = 1f;
                        _bannerSlideY = 0f;
                    }
                    break;
                }

                case DisplayPhase.Active:
                    _bannerAlpha = 1f;
                    _waypointAlpha = 1f;
                    _bannerSlideY = 0f;
                    break;

                case DisplayPhase.CompletedHold:
                {
                    _phaseTimer += dt;
                    _bannerAlpha = 1f;
                    _bannerSlideY = 0f;
                    // Smoothly hide the reached 3D waypoint right away
                    _waypointAlpha = Mathf.MoveTowards(_waypointAlpha, 0f, dt * 3.5f);

                    if (_phaseTimer >= completedHoldDuration)
                    {
                        _phase = DisplayPhase.FadingOut;
                        _phaseTimer = 0f;
                    }
                    break;
                }

                case DisplayPhase.FadingOut:
                {
                    _phaseTimer += dt;
                    float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.05f, fadeOutDuration));
                    float eased = SmoothStep(u);
                    _bannerAlpha = 1f - eased;
                    _waypointAlpha = 0f;
                    _bannerSlideY = Mathf.Lerp(0f, -14f, eased);

                    if (u >= 1f)
                    {
                        _bannerAlpha = 0f;
                        _phase = DisplayPhase.GapPause;
                        _phaseTimer = 0f;
                    }
                    break;
                }

                case DisplayPhase.GapPause:
                {
                    _phaseTimer += dt;
                    _bannerAlpha = 0f;
                    _waypointAlpha = 0f;

                    if (_phaseTimer >= betweenObjectivesPause)
                    {
                        AdvanceToNextUncompletedObjective(_currentIndex + 1);
                    }
                    break;
                }
            }
        }

        private void AdvanceToNextUncompletedObjective(int startIndex)
        {
            int idx = startIndex;
            while (idx < objectives.Count)
            {
                StoryObjective candidate = objectives[idx];
                if (candidate != null && !string.IsNullOrEmpty(candidate.id) && _preCompletedIds.Contains(candidate.id))
                {
                    candidate.onCompleted?.Invoke();
                    OnObjectiveCompleted?.Invoke(candidate);
                    idx++;
                    continue;
                }

                StartObjectiveAt(idx);
                return;
            }

            _currentIndex = objectives.Count;
            _allComplete = true;
            _phase = DisplayPhase.Hidden;
        }

        public void StartObjectiveAt(int index)
        {
            if (index < 0 || index >= objectives.Count)
            {
                _phase = DisplayPhase.Hidden;
                return;
            }

            _currentIndex = index;
            _allComplete = false;
            _phase = DisplayPhase.FadingIn;
            _phaseTimer = 0f;
            _bannerAlpha = 0f;
            _waypointAlpha = 0f;
            _bannerSlideY = 12f;

            StoryObjective obj = objectives[_currentIndex];
            obj.onStarted?.Invoke();
            OnObjectiveStarted?.Invoke(obj);
            PlayClip(newObjectiveSound);
        }

        public void CompleteCurrentObjective()
        {
            if (CurrentObjective == null) return;
            if (_phase != DisplayPhase.Active && _phase != DisplayPhase.FadingIn) return;

            StoryObjective finished = CurrentObjective;
            _phase = DisplayPhase.CompletedHold;
            _phaseTimer = 0f;

            finished.onCompleted?.Invoke();
            OnObjectiveCompleted?.Invoke(finished);
            PlayClip(objectiveCompleteSound);
        }

        public StoryObjective GetObjectiveById(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId)) return null;
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i] != null && string.Equals(objectives[i].id, objectiveId, StringComparison.OrdinalIgnoreCase))
                {
                    return objectives[i];
                }
            }
            return null;
        }

        public bool ResetFromObjectiveId(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId) || objectives == null) return false;

            int targetIdx = -1;
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i] != null &&
                    string.Equals(objectives[i].id, objectiveId, StringComparison.OrdinalIgnoreCase))
                {
                    targetIdx = i;
                    break;
                }
            }

            if (targetIdx < 0) return false;

            for (int i = targetIdx; i < objectives.Count; i++)
            {
                if (objectives[i] != null && !string.IsNullOrEmpty(objectives[i].id))
                {
                    _preCompletedIds.Remove(objectives[i].id);
                }
            }

            StartObjectiveAt(targetIdx);
            return true;
        }

        public bool CompleteObjectiveById(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId)) return false;

            if (CurrentObjective != null &&
                string.Equals(CurrentObjective.id, objectiveId, StringComparison.OrdinalIgnoreCase))
            {
                CompleteCurrentObjective();
                return true;
            }

            for (int i = Mathf.Max(0, _currentIndex + 1); i < objectives.Count; i++)
            {
                if (objectives[i] != null && string.Equals(objectives[i].id, objectiveId, StringComparison.OrdinalIgnoreCase))
                {
                    _preCompletedIds.Add(objectiveId);
                    return true;
                }
            }

            return false;
        }

        private void PlayClip(AudioClip clip)
        {
            if (clip == null) return;
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }
            _audio.PlayOneShot(clip, 0.8f);
        }

        private static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float SmoothOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }
    }
}

