using LastSignal.Player;
using UnityEngine;

namespace LastSignal.Objectives
{
    [RequireComponent(typeof(Collider))]
    public class ObjectiveTriggerZone : MonoBehaviour
    {
        public string objectiveId = "reach_shelter_cabin";

        public bool oneShot = true;

        private bool _triggered;

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_triggered && oneShot) return;
            if (other == null) return;

            bool isPlayer = other.GetComponentInParent<FirstPersonController>() != null || other.CompareTag("Player");
            if (!isPlayer) return;

            if (ObjectiveManager.Instance != null && ObjectiveManager.Instance.CompleteObjectiveById(objectiveId))
            {
                _triggered = true;
                if (oneShot)
                {
                    gameObject.SetActive(false);
                }
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            BoxCollider bc = GetComponent<BoxCollider>();
            if (bc == null) return;

            Matrix4x4 prev = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.84f, 0.18f, 0.22f);
            Gizmos.DrawCube(bc.center, bc.size);
            Gizmos.color = new Color(1f, 0.88f, 0.22f, 0.95f);
            Gizmos.DrawWireCube(bc.center, bc.size);
            Gizmos.matrix = prev;
        }
#endif
    }
}

