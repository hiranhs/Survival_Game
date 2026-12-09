using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;

namespace LastSignal.World
{
    public class FirewoodPickup : MonoBehaviour, IInteractable
    {
        public string promptText = "COLLECT FIREWOOD";
        public float interactionRange = 2.8f;
        public string objectiveIdToComplete = "collect_firewood";
        public int totalRequiredLogs = 10;

        public float InteractionRange => interactionRange;

        private bool _collected;
        private Collider _col;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
        }

        public string GetPromptText()
        {
            FirstPersonAxeController axeCtrl = FindFirstObjectByType<FirstPersonAxeController>();
            if (axeCtrl != null && !axeCtrl.CanCarryMoreFirewood)
            {
                return $"LOGS FULL ({axeCtrl.firewoodCount}/{axeCtrl.maxFirewoodCarry})";
            }
            return promptText;
        }

        public bool CanInteract()
        {
            return !_collected && enabled && gameObject.activeInHierarchy;
        }

        public Vector3 GetInteractionCenter()
        {
            return _col != null ? _col.bounds.center : transform.position;
        }

        public void Interact(GameObject interactor)
        {
            if (_collected) return;

            int newCount = 1;
            if (interactor != null)
            {
                FirstPersonAxeController axeCtrl = interactor.GetComponent<FirstPersonAxeController>();
                if (axeCtrl != null)
                {
                    if (!axeCtrl.TryAddFirewood(1))
                    {
                        return;
                    }
                    newCount = axeCtrl.firewoodCount;
                }
            }

            _collected = true;

            if (ObjectiveManager.Instance != null)
            {
                StoryObjective targetObj = ObjectiveManager.Instance.GetObjectiveById(objectiveIdToComplete);
                if (targetObj != null)
                {
                    int clamped = Mathf.Min(newCount, totalRequiredLogs);
                    targetObj.subtitle = $"Chop trees in the marked area [Left Click] & collect logs [E]  ({clamped} / {totalRequiredLogs})";
                }

                if (newCount >= totalRequiredLogs && !string.IsNullOrEmpty(objectiveIdToComplete))
                {
                    ObjectiveManager.Instance.CompleteObjectiveById(objectiveIdToComplete);
                }
            }

            gameObject.SetActive(false);
        }
    }
}
