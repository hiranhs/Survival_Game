using UnityEngine;

namespace LastSignal.Player
{
    [DefaultExecutionOrder(25)]
    public class FirstPersonAxeSocket : MonoBehaviour
    {
        public FirstPersonAxeController axeController;
        public FirstPersonHandsView handsView;
        public Transform axeVisualPivot;
        public Transform axeVisualChild;

        public float handleGripHeight = 0.25f;

        public float handlePitchInFistDeg = 8f;

        public Vector3 fineTuneOffset = new Vector3(-0.006f, 0f, -0.020f);

        [Header("Saved Scene-View Custom Fit (Auto-Filled By Save Tool)")]
        public bool hasSavedCustomFit = false;
        public Vector3 savedLocalPos = Vector3.zero;
        public Quaternion savedLocalRot = Quaternion.identity;
        public Vector3 savedLocalScale = new Vector3(1.18f, 1.0f, 1.12f);

        private void Awake()
        {
            if (axeController == null) axeController = GetComponent<FirstPersonAxeController>();
            if (handsView == null) handsView = GetComponent<FirstPersonHandsView>();
            if (axeVisualChild == null && axeVisualPivot != null && axeVisualPivot.childCount > 0)
            {
                axeVisualChild = axeVisualPivot.GetChild(0);
            }

            if (hasSavedCustomFit && axeVisualChild != null)
            {
                axeVisualChild.localPosition = savedLocalPos;
                axeVisualChild.localRotation = savedLocalRot;
                axeVisualChild.localScale = savedLocalScale;
            }
        }

        private void LateUpdate()
        {
            if (axeController == null || handsView == null || axeVisualPivot == null) return;
            if (!axeController.IsAxeHeldInFirstPerson) return;

            if (handsView.TryGetRightFistSocket(out Vector3 fistCenter, out Vector3 shaftUp, out Vector3 bladeForward))
            {
                Quaternion fistRot = Quaternion.LookRotation(bladeForward, shaftUp) * Quaternion.Euler(handlePitchInFistDeg, 0f, 0f);
                axeVisualPivot.rotation = fistRot;
                Vector3 adjustedCenter = fistCenter + fistRot * fineTuneOffset;
                axeVisualPivot.position = adjustedCenter - (fistRot * Vector3.up) * handleGripHeight;
            }
        }
    }
}
