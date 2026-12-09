using LastSignal.Player;
using UnityEngine;

namespace LastSignal.Objectives
{
    public class RabbitHuntObjectiveTracker : MonoBehaviour
    {
        public string huntObjectiveId = "hunt_rabbits_food";
        public int requiredMeat = 3;
        public FirstPersonAxeController axeController;

        private float _refreshTimer;

        private void Awake()
        {
            if (axeController == null) axeController = FindFirstObjectByType<FirstPersonAxeController>();
        }

        private void Update()
        {
            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer > 0f) return;
            _refreshTimer = 0.15f;

            if (ObjectiveManager.Instance == null) return;
            if (axeController == null) axeController = FindFirstObjectByType<FirstPersonAxeController>();

            StoryObjective obj = ObjectiveManager.Instance.GetObjectiveById(huntObjectiveId);
            if (obj == null) return;

            int count = axeController != null ? axeController.rabbitMeatCount : 0;
            int clamped = Mathf.Min(count, requiredMeat);
            obj.subtitle = $"Hunt rabbits near the plane with Fire Axe [Left Click] & collect meat [E]  ({clamped} / {requiredMeat})";

            if (count >= requiredMeat)
            {
                ObjectiveManager.Instance.CompleteObjectiveById(huntObjectiveId);
            }
        }
    }
}

