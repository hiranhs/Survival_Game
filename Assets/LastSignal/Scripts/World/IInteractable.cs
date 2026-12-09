using UnityEngine;

namespace LastSignal.World
{
    public interface IInteractable
    {
        string GetPromptText();

        bool CanInteract();

        float InteractionRange { get; }

        Vector3 GetInteractionCenter();

        void Interact(GameObject interactor);
    }
}

