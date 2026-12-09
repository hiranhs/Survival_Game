using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace LastSignal.Player
{
    public class FirstPersonBodyView : MonoBehaviour
    {
        [Header("References")]
        public FirstPersonController controller;
        public Transform characterModelRoot;
        public Transform cameraPivot;
        public Transform cameraTransform;
        public Animator characterAnimator;

        [Header("First-Person Body Positioning")]
        public Vector3 firstPersonModelOffset = new Vector3(0f, 0f, -0.10f);

        public float lookDownExtraModelBack = 0.17f;

        public Vector3 firstPersonCameraLocalOffset = Vector3.zero;

        [Header("Preview Toggle (Disabled During Gameplay - Cutscenes Only)")]
        [HideInInspector] public bool allowThirdPersonPreviewToggle = false;
        [HideInInspector] public bool startInThirdPerson = false;
        [HideInInspector] public bool suppressBodyOffsetUpdates = false;
        public Vector3 thirdPersonCameraOffset = new Vector3(0.45f, 0.25f, -2.75f);
        public LayerMask thirdPersonCollisionMask = ~0;
        public float cameraTransitionSpeed = 12f;

        public bool IsThirdPersonPreview => _isThirdPerson;

        private readonly List<Renderer> _headRenderers = new List<Renderer>();
        private Transform _headBone;
        private bool _useHeadBoneScaleFallback;
        private bool _isThirdPerson;
        private Vector3 _originalHeadBoneScale = Vector3.one;

        private static readonly string[] HeadRendererKeywords =
        {
            "head", "eyes", "eye", "jaw", "balaclava", "cloth_face", "face", "hair", "teeth", "mask"
        };

        private static readonly string[] MergedHeadBodyKeywords =
        {
            "man_body_mesh", "man_half_"
        };

        private void Awake()
        {
            if (controller == null)
            {
                controller = GetComponent<FirstPersonController>();
            }
            if (characterAnimator == null)
            {
                characterAnimator = GetComponentInChildren<Animator>();
            }
            if (characterModelRoot == null && characterAnimator != null)
            {
                characterModelRoot = characterAnimator.transform;
            }
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
            if (cameraPivot == null && cameraTransform != null)
            {
                cameraPivot = cameraTransform.parent;
            }

            DiscoverHeadRenderersAndBone();
            _isThirdPerson = false;
            ApplyVisibilityMode();
        }

        private void Update()
        {
            if (suppressBodyOffsetUpdates) return;

            UpdateModelAndCameraOffsets();
        }

        private void LateUpdate()
        {
            if (!_isThirdPerson && _useHeadBoneScaleFallback && _headBone != null)
            {
                _headBone.localScale = new Vector3(0.0001f, 0.0001f, 0.0001f);
            }
        }

        public void SetThirdPersonPreview(bool enabled)
        {
            _isThirdPerson = enabled;
            ApplyVisibilityMode();

            if (_isThirdPerson && _headBone != null)
            {
                _headBone.localScale = _originalHeadBoneScale;
            }
        }

        public void DiscoverHeadRenderersAndBone()
        {
            _headRenderers.Clear();
            _useHeadBoneScaleFallback = false;

            if (characterModelRoot == null) return;

            var renderers = characterModelRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            bool hasActiveMergedBody = false;
            bool hasSeparateHeadMesh = false;

            foreach (var rend in renderers)
            {
                if (rend is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                }

                string lowerName = rend.gameObject.name.ToLowerInvariant();

                for (int i = 0; i < HeadRendererKeywords.Length; i++)
                {
                    if (lowerName.Contains(HeadRendererKeywords[i]))
                    {
                        _headRenderers.Add(rend);
                        if (lowerName.Contains("head") && rend.gameObject.activeInHierarchy)
                        {
                            hasSeparateHeadMesh = true;
                        }
                        break;
                    }
                }

                if (rend.gameObject.activeInHierarchy)
                {
                    for (int i = 0; i < MergedHeadBodyKeywords.Length; i++)
                    {
                        if (lowerName.Contains(MergedHeadBodyKeywords[i]))
                        {
                            hasActiveMergedBody = true;
                            break;
                        }
                    }
                }
            }

            if (characterAnimator != null && characterAnimator.isHuman)
            {
                _headBone = characterAnimator.GetBoneTransform(HumanBodyBones.Head);
            }
            if (_headBone == null)
            {
                _headBone = FindDeepChildByName(characterModelRoot, "head");
            }
            if (_headBone != null)
            {
                _originalHeadBoneScale = _headBone.localScale;
            }

            _useHeadBoneScaleFallback = hasActiveMergedBody && !hasSeparateHeadMesh;
        }

        private void ApplyVisibilityMode()
        {
            var mode = _isThirdPerson ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            for (int i = 0; i < _headRenderers.Count; i++)
            {
                Renderer r = _headRenderers[i];
                if (r == null) continue;

                string lowerName = r.gameObject.name.ToLowerInvariant();
                if (lowerName.Contains("eye") || lowerName.Contains("jaw") || lowerName.Contains("teeth"))
                {
                    r.enabled = _isThirdPerson;
                }
                else
                {
                    r.enabled = true;
                    r.shadowCastingMode = mode;
                }
            }
        }

        private void UpdateModelAndCameraOffsets()
        {
            float dt = Time.deltaTime;
            float pitch = controller != null ? controller.Pitch : 0f;
            float lookDownT = Mathf.Clamp01(Mathf.InverseLerp(12f, 75f, pitch));

            if (characterModelRoot != null)
            {
                Vector3 fpModelPos = firstPersonModelOffset + new Vector3(0f, 0f, -lookDownExtraModelBack * lookDownT);
                Vector3 targetModelPos = _isThirdPerson ? Vector3.zero : fpModelPos;
                characterModelRoot.localPosition = Vector3.Lerp(characterModelRoot.localPosition, targetModelPos, dt * cameraTransitionSpeed);
            }

            if (cameraTransform != null && cameraPivot != null)
            {
                Vector3 targetCamLocal;

                if (_isThirdPerson)
                {
                    targetCamLocal = thirdPersonCameraOffset;
                    Vector3 desiredWorld = cameraPivot.TransformPoint(targetCamLocal);
                    Vector3 pivotWorld = cameraPivot.position;
                    Vector3 dir = desiredWorld - pivotWorld;
                    float dist = dir.magnitude;

                    if (dist > 0.05f && Physics.SphereCast(pivotWorld, 0.18f, dir.normalized, out RaycastHit hit, dist, thirdPersonCollisionMask, QueryTriggerInteraction.Ignore))
                    {
                        if (!hit.transform.IsChildOf(transform) && hit.transform != transform)
                        {
                            float safeDist = Mathf.Max(0.45f, hit.distance - 0.12f);
                            targetCamLocal = cameraPivot.InverseTransformPoint(pivotWorld + dir.normalized * safeDist);
                        }
                    }
                }
                else
                {
                    targetCamLocal = firstPersonCameraLocalOffset;
                }

                cameraTransform.localPosition = Vector3.Lerp(cameraTransform.localPosition, targetCamLocal, dt * cameraTransitionSpeed);
                cameraTransform.localRotation = Quaternion.identity;
            }
        }

        private static Transform FindDeepChildByName(Transform parent, string lowerTarget)
        {
            foreach (Transform child in parent)
            {
                if (child.name.ToLowerInvariant() == lowerTarget) return child;
                Transform found = FindDeepChildByName(child, lowerTarget);
                if (found != null) return found;
            }
            return null;
        }
    }
}

