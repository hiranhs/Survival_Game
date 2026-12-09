using LastSignal.Player;
using UnityEngine;

namespace LastSignal.Objectives
{
    public class FirewoodObjectiveTracker : MonoBehaviour
    {
        public string collectObjectiveId = "collect_firewood";
        public int requiredLogs = 10;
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

            StoryObjective obj = ObjectiveManager.Instance.GetObjectiveById(collectObjectiveId);
            if (obj == null) return;

            int count = axeController != null ? axeController.firewoodCount : 0;
            int clamped = Mathf.Min(count, requiredLogs);
            obj.subtitle = $"Chop trees in the marked area [Left Click] & collect logs [E]  ({clamped} / {requiredLogs})";

            if (count >= requiredLogs)
            {
                ObjectiveManager.Instance.CompleteObjectiveById(collectObjectiveId);
            }
        }
    }
}
