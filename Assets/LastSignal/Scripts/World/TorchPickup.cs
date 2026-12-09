using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;

namespace LastSignal.World
{
    public class TorchPickup : MonoBehaviour, IInteractable
    {
        [Header("Interaction")]
        public string promptText = "PICK UP TORCH";
        public float interactionRange = 3.0f;

        [Header("Story Objective")]
        public string objectiveIdToComplete = "collect_torch_plane";
        public bool requireObjectiveUnlocked = true;

        public float InteractionRange => interactionRange;

        private bool _collected;
        private Collider _col;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
        }

        public bool CanInteract()
        {
            if (_collected || !enabled || !gameObject.activeInHierarchy) return false;

            if (requireObjectiveUnlocked)
            {
                bool unlocked = false;

                if (ObjectiveManager.Instance != null)
                {
                    StoryObjective cur = ObjectiveManager.Instance.CurrentObjective;
                    if (cur != null && string.Equals(cur.id, objectiveIdToComplete, System.StringComparison.OrdinalIgnoreCase))
                    {
                        unlocked = true;
                    }
                }

                if (!unlocked && IslandTimeOfDayController.Instance != null && IslandTimeOfDayController.Instance.IsEveningOrLater)
                {
                    unlocked = true;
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
            return _col != null ? _col.bounds.center : transform.position + Vector3.up * 0.15f;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract()) return;

            _collected = true;

            FirstPersonTorchController torchCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonTorchController>()
                : null;
            if (torchCtrl == null) torchCtrl = FindFirstObjectByType<FirstPersonTorchController>();

            if (torchCtrl != null)
            {
                torchCtrl.CollectTorch();
            }

            FirstPersonAxeController axeCtrl = interactor != null
                ? interactor.GetComponent<FirstPersonAxeController>()
                : null;
            if (axeCtrl == null) axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();

            bool hasBoth = torchCtrl == null || (torchCtrl.hasTorch && torchCtrl.hasLighter);
            if (!hasBoth && FindFirstObjectByType<LighterPickup>() == null)
            {
                hasBoth = true;
            }

            if (ObjectiveManager.Instance != null)
            {
                StoryObjective obj = ObjectiveManager.Instance.GetObjectiveById(objectiveIdToComplete);
                if (obj != null)
                {
                    int got = (torchCtrl != null && torchCtrl.hasLighter) ? 2 : 1;
                    obj.subtitle = hasBoth
                        ? "Torch & Lighter collected! Press [T] anytime for torch light  (2 / 2)"
                        : $"Pick up the Torch & Lighter near the crashed plane [E]  ({got} / 2)";
                }

                if (hasBoth && !string.IsNullOrEmpty(objectiveIdToComplete))
                {
                    ObjectiveManager.Instance.CompleteObjectiveById(objectiveIdToComplete);
                }
            }

            if (axeCtrl != null)
            {
                axeCtrl.ShowLogToast(
                    hasBoth
                        ? "TORCH COLLECTED - PRESS [T] TO TURN ON / OFF"
                        : "TORCH COLLECTED (1 / 2) - ALSO GRAB THE LIGHTER BESIDE IT! [T] FOR LIGHT",
                    3.2f
                );
            }

            gameObject.SetActive(false);
        }
    }
}
