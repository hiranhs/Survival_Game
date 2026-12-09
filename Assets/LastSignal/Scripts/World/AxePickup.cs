using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;

namespace LastSignal.World
{
    public class AxePickup : MonoBehaviour, IInteractable
    {
        [Header("Interaction")]
        public string promptText = "PICK UP FIRE AXE";
        public float interactionRange = 3.0f;

        [Header("Objective Link")]
        public string objectiveIdToComplete = "find_axe_near_plane";

        public float InteractionRange => interactionRange;

        private bool _pickedUp;
        private Collider _col;
        private Renderer _rend;

        private void Awake()
        {
            _col = GetComponentInChildren<Collider>();
            _rend = GetComponentInChildren<Renderer>();
        }

        public string GetPromptText()
        {
            return promptText;
        }

        public bool CanInteract()
        {
            return !_pickedUp && enabled && gameObject.activeInHierarchy;
        }

        public Vector3 GetInteractionCenter()
        {
            if (_col != null) return _col.bounds.center;
            if (_rend != null) return _rend.bounds.center;
            return transform.position;
        }

        public void Interact(GameObject interactor)
        {
            if (_pickedUp) return;
            _pickedUp = true;

            if (interactor != null)
            {
                FirstPersonAxeController axeCtrl = interactor.GetComponent<FirstPersonAxeController>();
                if (axeCtrl != null)
                {
                    axeCtrl.PickupAndEquipAxe();
                }
            }

            if (ObjectiveManager.Instance != null && !string.IsNullOrEmpty(objectiveIdToComplete))
            {
                ObjectiveManager.Instance.CompleteObjectiveById(objectiveIdToComplete);
            }

            gameObject.SetActive(false);
        }
    }
}

