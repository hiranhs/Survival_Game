using LastSignal.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    public class PlayerInteractor : MonoBehaviour
    {
        [Header("References")]
        public Camera playerCamera;

        [Header("Detection")]
        public float maxInteractDistance = 3.1f;
        public float castRadius = 0.20f;
        public LayerMask interactMask = ~0;

        public bool HasTarget => _currentTarget != null;
        public string CurrentPromptText => _currentTarget != null ? _currentTarget.GetPromptText() : string.Empty;
        public IInteractable CurrentTarget => _currentTarget;

        private IInteractable _currentTarget;
        private readonly Collider[] _nearbyBuf = new Collider[24];

        private void Awake()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
                if (playerCamera == null) playerCamera = Camera.main;
            }
        }

        private void Update()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>() ?? Camera.main;
                if (playerCamera == null) return;
            }

            _currentTarget = FindBestInteractable();

            if (_currentTarget != null && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                _currentTarget.Interact(gameObject);
            }
        }

        private IInteractable FindBestInteractable()
        {
            Vector3 origin = playerCamera.transform.position;
            Vector3 fwd = playerCamera.transform.forward;

            RaycastHit[] hits = Physics.SphereCastAll(origin, castRadius, fwd, maxInteractDistance, interactMask, QueryTriggerInteraction.Collide);
            IInteractable bestCast = null;
            float bestCastDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.IsChildOf(transform)) continue;

                IInteractable interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null || !interactable.CanInteract()) continue;

                float distToCenter = Vector3.Distance(origin, interactable.GetInteractionCenter());
                if (distToCenter <= interactable.InteractionRange && hits[i].distance < bestCastDist)
                {
                    Vector3 hitPos = hits[i].distance > 0.01f ? hits[i].point : interactable.GetInteractionCenter();
                    Vector3 toHit = hitPos - origin;
                    float toHitDist = toHit.magnitude;
                    if (toHitDist > 0.08f && Physics.Raycast(origin, toHit / toHitDist, out RaycastHit wallHit, toHitDist - 0.03f, interactMask, QueryTriggerInteraction.Ignore))
                    {
                        if (wallHit.collider != null &&
                            !wallHit.collider.transform.IsChildOf(transform) &&
                            wallHit.collider.GetComponentInParent<IInteractable>() != interactable)
                        {
                            continue;
                        }
                    }

                    bestCastDist = hits[i].distance;
                    bestCast = interactable;
                }
            }

            if (bestCast != null) return bestCast;

            int count = Physics.OverlapSphereNonAlloc(origin, maxInteractDistance, _nearbyBuf, interactMask, QueryTriggerInteraction.Collide);
            IInteractable bestNear = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < count; i++)
            {
                Collider col = _nearbyBuf[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;

                IInteractable interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null || !interactable.CanInteract()) continue;

                Vector3 center = interactable.GetInteractionCenter();
                Vector3 toTarget = center - origin;
                float dist = toTarget.magnitude;
                if (dist > interactable.InteractionRange || dist < 0.05f) continue;

                float dot = Vector3.Dot(fwd, toTarget / dist);
                if (dot < 0.32f) continue;

                if (Physics.Raycast(origin, toTarget / dist, out RaycastHit losHit, dist, interactMask, QueryTriggerInteraction.Ignore))
                {
                    if (losHit.collider != null &&
                        !losHit.collider.transform.IsChildOf(transform) &&
                        losHit.collider.GetComponentInParent<IInteractable>() != interactable)
                    {
                        continue;
                    }
                }

                float score = dot * 2.0f - (dist / Mathf.Max(0.5f, interactable.InteractionRange));
                if (score > bestScore)
                {
                    bestScore = score;
                    bestNear = interactable;
                }
            }

            return bestNear;
        }
    }
}
