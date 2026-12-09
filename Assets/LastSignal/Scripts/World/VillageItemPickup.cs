using System;
using System.Collections.Generic;
using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public static class VillageItemRegistry
    {
        private static readonly HashSet<string> CollectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> CollectedDisplayNames = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            Clear();
        }

        public static void Clear()
        {
            CollectedIds.Clear();
            CollectedDisplayNames.Clear();
        }

        public static void MarkCollected(string itemId, string displayName)
        {
            if (string.IsNullOrWhiteSpace(itemId)) return;
            if (CollectedIds.Add(itemId))
            {
                if (!string.IsNullOrWhiteSpace(displayName))
                {
                    CollectedDisplayNames.Add(displayName.Trim().ToUpperInvariant());
                }
            }
        }

        public static bool HasItem(string itemId)
        {
            return !string.IsNullOrWhiteSpace(itemId) && CollectedIds.Contains(itemId);
        }

        public static IReadOnlyList<string> GetCollectedDisplayNames() => CollectedDisplayNames;
        public static int Count => CollectedIds.Count;
    }

    public class VillageItemPickup : MonoBehaviour, IInteractable
    {
        [Header("Item Identity")]
        public string itemId = "power_cable";
        public string itemDisplayName = "POWER CABLE";
        public string promptText = "PICK UP POWER CABLE";
        public float interactionRange = 3.0f;

        [Header("Story Objective")]
        public string objectiveIdToComplete = "find_power_cable_village";
        public bool requireCellUnlockedOrObjectiveActive = true;

        [Header("Optional Events")]
        public UnityEvent onCollected;

        public float InteractionRange => interactionRange;
        public bool IsCollected => _collected;

        private bool _collected;
        private Collider _col;
        private AudioClip _pickupClip;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
            _pickupClip = BuildItemPickupClip();
        }

        private void OnDestroy()
        {
            if (_pickupClip != null) Destroy(_pickupClip);
        }

        public bool CanInteract()
        {
            if (_collected || !enabled || !gameObject.activeInHierarchy) return false;

            if (requireCellUnlockedOrObjectiveActive)
            {
                bool unlocked = false;

                if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(objectiveIdToComplete))
                {
                    StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                    if (cur != null && string.Equals(cur.id, objectiveIdToComplete, StringComparison.OrdinalIgnoreCase))
                    {
                        unlocked = true;
                    }
                }

                if (!unlocked)
                {
                    PrisonCellDoorLockpick door = FindFirstObjectByType<PrisonCellDoorLockpick>();
                    if (door == null || door.IsOpen)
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
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 0.12f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            _collected = true;
            VillageItemRegistry.MarkCollected(itemId, itemDisplayName);

            if (_pickupClip != null)
            {
                AudioSource.PlayClipAtPoint(_pickupClip, transform.position, 0.85f);
            }

            FirstPersonAxeController axeCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonAxeController>()
                : null;
            if (axeCtrl == null) axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast($"{itemDisplayName.ToUpperInvariant()} COLLECTED!", 3.2f);
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(objectiveIdToComplete))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(objectiveIdToComplete);
            }

            onCollected?.Invoke();
            gameObject.SetActive(false);
        }

        public void ResetItemForCheckpoint()
        {
            _collected = false;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        public static void ResetAllTempleItems()
        {
            VillageItemRegistry.Clear();
            VillageItemPickup[] allPickups = FindObjectsByType<VillageItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );
            for (int i = 0; i < allPickups.Length; i++)
            {
                if (allPickups[i] != null)
                {
                    allPickups[i].ResetItemForCheckpoint();
                }
            }
        }

        private static AudioClip BuildItemPickupClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.24f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float thump = Mathf.Sin(2f * Mathf.PI * 165f * t) * Mathf.Exp(-t * 24f) * 0.45f;
                float chime = Mathf.Sin(2f * Mathf.PI * (640f + t * 520f) * t) * Mathf.Exp(-t * 16f) * 0.35f;
                float rustle = (Mathf.PerlinNoise(t * 320f, 2.3f) - 0.5f) * 0.30f * Mathf.Exp(-t * 22f);
                data[i] = Mathf.Clamp(thump + chime + rustle, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VillageItemPickup", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

