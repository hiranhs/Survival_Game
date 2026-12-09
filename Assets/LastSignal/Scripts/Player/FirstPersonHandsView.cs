using System.Collections.Generic;
using UnityEngine;

namespace LastSignal.Player
{
    [DefaultExecutionOrder(20)]
    public class FirstPersonHandsView : MonoBehaviour
    {
        [Header("References")]
        public FirstPersonController controller;
        public FirstPersonBodyView bodyView;
        public Animator characterAnimator;
        public Transform cameraTransform;

        [Header("Master Toggle & State Visibility")]
        public bool enableFirstPersonHands = true;
        public bool raiseHandsWhileRunning = false;
        [Range(0f, 1f)] public float idleWalkHandsWeight = 0f;
        [Range(0f, 1f)] public float crouchHandsWeight = 1f;
        [Range(0f, 1f)] public float sprintHandsWeight = 0f;
        [Range(0f, 1f)] public float airborneHandsWeight = 0f;
        public bool disableAirborneHands = true;
        public float stateBlendSpeed = 6.5f;

        [Header("Crouch Foreground Framing (Camera Local Space, meters)")]
        public Vector3 crouchLeftHandOffset = new Vector3(-0.175f, -0.215f, 0.285f);
        public Vector3 crouchRightHandOffset = new Vector3(0.175f, -0.206f, 0.295f);

        [Header("Running / Sprint Swinging Arm Arc (Camera Local Space, meters)")]
        public Vector3 sprintSwingPeakOffset = new Vector3(0.145f, -0.135f, 0.235f);
        public Vector3 sprintSwingBottomOffset = new Vector3(0.255f, -0.455f, 0.035f);
        public Vector2 sprintPendulumArc = new Vector2(-0.045f, 0.035f);
        public Vector3 sprintElbowPeakHint = new Vector3(0.30f, -0.44f, 0.02f);
        public Vector3 sprintElbowBottomHint = new Vector3(0.32f, -0.40f, -0.32f);
        public Vector3 airborneHandDelta = new Vector3(0.03f, 0.045f, -0.02f);

        public Vector3 elbowHintLocalOffset = new Vector3(0.42f, -0.38f, -0.06f);

        [Header("Natural Wrist Alignment")]
        [Range(0f, 1f)] public float wristForearmAlignment = 0.72f;
        [Range(-15f, 20f)] public float wristNaturalPitchDeg = 4f;
        [Range(0f, 25f)] public float wristInwardYawDeg = 8f;
        [Range(0f, 65f)] public float crouchPalmRollDeg = 28f;
        [Range(0f, 85f)] public float sprintPalmRollDeg = 64f;
        [Range(0f, 0.45f)] public float lookUpSpineFollow = 0.28f;

        [Header("Motion - Sprint Pump, Crouch Stealth & Sway")]
        public float idleBreathSpeed = 1.5f;
        public float idleBreathAmount = 0.0045f;

        public float lookSwayPosition = 0.0024f;
        public float lookSwayRollDeg = 1.1f;
        public float lookSwaySmooth = 10f;
        public float maxLookSwayOffset = 0.026f;

        public float runPumpFreq = 7.7f;
        public float sprintSwingScale = 1.0f;

        public float crouchStrideFreq = 5.6f;
        public Vector3 crouchStrideAmp = new Vector3(0.004f, 0.008f, 0.015f);

        public float landingDipAmount = 0.05f;
        public float jumpLiftAmount = 0.035f;
        public float springRecoverySpeed = 11f;

        [Header("Living Finger Animation")]
        public bool enableFingerMovement = true;
        [Range(-20f, 15f)] public float crouchRelaxOpenDeg = -7f;
        [Range(0f, 14f)] public float fingerWaveDeg = 5.5f;
        public float fingerWaveSpeed = 1.85f;
        [Range(0f, 40f)] public float sprintFingerCurlDeg = 26f;

        [Header("Forearm Twist Anti-Pinch")]
        [Range(0f, 1f)] public float forearmTwistShare = 0.65f;

        private struct FingerJoint
        {
            public Transform bone;
            public Vector3 localCurlAxis;
            public float phaseOffset;
            public float freqMultiplier;
            public float weight;
            public bool isThumb;
        }

        private struct ArmRig
        {
            public Transform shoulder;
            public Transform upperArm;
            public Transform lowerArm;
            public Transform lowerArmTwist;
            public Transform hand;
            public Transform indexProx;
            public Transform middleProx;
            public Transform middleInter;
            public Transform ringProx;
            public Transform littleProx;

            public Quaternion bindHandLocalRot;
            public Quaternion bindTwistLocalRot;
            public Vector3 localForearmAxis;
            public Vector3 localHandForward;
            public Vector3 localBackOfHand;

            public float upperLen;
            public float lowerLen;
            public float palmForwardLen;
            public Quaternion localHandBasis;
            public Vector3 localForearmBackAxis;
            public FingerJoint[] fingers;
            public bool valid;
        }

        private ArmRig _leftArm;
        private ArmRig _rightArm;
        private Transform _spine;
        private Transform _chest;
        private Transform _upperChest;

        private float _activeIkWeight;
        private float _activeIkWeightVel;
        private float _crouchPoseBlend;
        private float _sprintPoseBlend;
        private float _airPoseBlend;
        private float _sprintMotionWeight;
        private float _stridePhase;
        private float _breathPhase;
        private float _fingerTimer;
        private Vector2 _smoothedLookSway;
        private float _verticalImpulse;
        private float _verticalImpulseVel;
        private bool _initialized;

        private bool _hasWorldOverride;
        private float _worldLeftWeight;
        private float _worldRightWeight;
        private Vector3 _worldLeftPos;
        private Vector3 _worldLeftForward;
        private Vector3 _worldLeftUp;
        private Vector3 _worldLeftElbowHint;
        private Vector3 _worldRightPos;
        private Vector3 _worldRightForward;
        private Vector3 _worldRightUp;
        private Vector3 _worldRightElbowHint;
        private float _worldOverrideFingerCurlDeg;
        private float _worldOverrideThumbCurlDeg;
        private bool _worldRightIsPalmTarget;

        public void SetWorldHandTargets(
            float weight,
            Vector3 leftWristPos, Vector3 leftHandForward, Vector3 leftHandUp, Vector3 leftElbowHint,
            Vector3 rightWristPos, Vector3 rightHandForward, Vector3 rightHandUp, Vector3 rightElbowHint,
            float fingerGripCurlDeg = 20f)
        {
            SetWorldHandTargets(
                weight, weight,
                leftWristPos, leftHandForward, leftHandUp, leftElbowHint,
                rightWristPos, rightHandForward, rightHandUp, rightElbowHint,
                fingerGripCurlDeg
            );
        }

        public void SetWorldHandTargets(
            float leftWeight, float rightWeight,
            Vector3 leftWristPos, Vector3 leftHandForward, Vector3 leftHandUp, Vector3 leftElbowHint,
            Vector3 rightWristPos, Vector3 rightHandForward, Vector3 rightHandUp, Vector3 rightElbowHint,
            float fingerGripCurlDeg = 20f)
        {
            float lw = Mathf.Clamp01(leftWeight);
            float rw = Mathf.Clamp01(rightWeight);
            _hasWorldOverride = (lw > 0.001f || rw > 0.001f);
            _worldLeftWeight = lw;
            _worldRightWeight = rw;
            _worldLeftPos = leftWristPos;
            _worldLeftForward = leftHandForward;
            _worldLeftUp = leftHandUp;
            _worldLeftElbowHint = leftElbowHint;
            _worldRightPos = rightWristPos;
            _worldRightForward = rightHandForward;
            _worldRightUp = rightHandUp;
            _worldRightElbowHint = rightElbowHint;
            _worldOverrideFingerCurlDeg = fingerGripCurlDeg;
            _worldOverrideThumbCurlDeg = fingerGripCurlDeg * 0.55f;
            _worldRightIsPalmTarget = false;
        }

        public void SetRightHandGripTarget(
            float weight,
            Vector3 palmGripWorldPos,
            Vector3 handForward,
            Vector3 handBack,
            Vector3 elbowHint,
            float fingerGripCurlDeg = 74f,
            float thumbCurlDeg = 52f)
        {
            float w = Mathf.Clamp01(weight);
            _hasWorldOverride = w > 0.001f;
            _worldLeftWeight = 0f;
            _worldRightWeight = w;
            _worldRightPos = palmGripWorldPos;
            _worldRightForward = handForward;
            _worldRightUp = handBack;
            _worldRightElbowHint = elbowHint;
            _worldOverrideFingerCurlDeg = fingerGripCurlDeg;
            _worldOverrideThumbCurlDeg = thumbCurlDeg;
            _worldRightIsPalmTarget = true;
        }

        public void SetRightHandFistTarget(
            float weight,
            Vector3 wristWorldPos,
            Vector3 handForward,
            Vector3 handBack,
            Vector3 elbowHint,
            float fingerGripCurlDeg = 82f,
            float thumbCurlDeg = 68f)
        {
            float w = Mathf.Clamp01(weight);
            _hasWorldOverride = w > 0.001f;
            _worldLeftWeight = 0f;
            _worldRightWeight = w;
            _worldRightPos = wristWorldPos;
            _worldRightForward = handForward;
            _worldRightUp = handBack;
            _worldRightElbowHint = elbowHint;
            _worldOverrideFingerCurlDeg = fingerGripCurlDeg;
            _worldOverrideThumbCurlDeg = thumbCurlDeg;
            _worldRightIsPalmTarget = false;
        }

        public bool TryGetRightFistSocket(
            out Vector3 fistCenterWorld,
            out Vector3 shaftUpWorld,
            out Vector3 bladeForwardWorld)
        {
            fistCenterWorld = Vector3.zero;
            shaftUpWorld = Vector3.up;
            bladeForwardWorld = Vector3.forward;

            if (!_initialized || !_rightArm.valid || _rightArm.hand == null) return false;

            Vector3 handFwd = _rightArm.hand.TransformDirection(_rightArm.localHandForward).normalized;
            Vector3 handBack = _rightArm.hand.TransformDirection(_rightArm.localBackOfHand).normalized;

            if (_rightArm.indexProx != null && _rightArm.littleProx != null && _rightArm.middleProx != null)
            {
                Vector3 ringPos = _rightArm.ringProx != null ? _rightArm.ringProx.position : _rightArm.middleProx.position;
                Vector3 knuckleCenter = (_rightArm.indexProx.position + _rightArm.middleProx.position + ringPos + _rightArm.littleProx.position) * 0.25f;

                shaftUpWorld = (_rightArm.indexProx.position - _rightArm.littleProx.position).normalized;
                bladeForwardWorld = (handFwd - Vector3.Dot(handFwd, shaftUpWorld) * shaftUpWorld).normalized;
                if (bladeForwardWorld.sqrMagnitude < 0.001f) bladeForwardWorld = handFwd;

                Vector3 palmCrease = knuckleCenter - handBack * 0.030f + bladeForwardWorld * 0.008f;
                if (_rightArm.middleInter != null)
                {
                    Vector3 fingerArc = _rightArm.middleInter.position - handBack * 0.014f;
                    fistCenterWorld = Vector3.Lerp(palmCrease, fingerArc, 0.42f);
                }
                else
                {
                    fistCenterWorld = palmCrease;
                }
                return true;
            }

            shaftUpWorld = Vector3.Cross(handFwd, handBack).normalized;
            bladeForwardWorld = handFwd;
            fistCenterWorld = _rightArm.hand.position + handFwd * (_rightArm.palmForwardLen * 0.95f) - handBack * 0.026f;
            return true;
        }

        public void ClearWorldHandTargets()
        {
            _hasWorldOverride = false;
            _worldLeftWeight = 0f;
            _worldRightWeight = 0f;
            _worldRightIsPalmTarget = false;
        }

        private void Awake()
        {
            if (controller == null) controller = GetComponent<FirstPersonController>();
            if (bodyView == null) bodyView = GetComponent<FirstPersonBodyView>();
            if (characterAnimator == null) characterAnimator = GetComponentInChildren<Animator>();
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }

            InitializeRig();
        }

        private void OnEnable()
        {
            if (controller != null)
            {
                controller.OnJumped += HandleJumped;
                controller.OnLanded += HandleLanded;
            }
        }

        private void OnDisable()
        {
            if (controller != null)
            {
                controller.OnJumped -= HandleJumped;
                controller.OnLanded -= HandleLanded;
            }
        }

        private void Start()
        {
            if (!_initialized) InitializeRig();
            _activeIkWeight = ComputeTargetIkWeight();
        }

        private void HandleJumped()
        {
            if (disableAirborneHands) return;
            _verticalImpulseVel += jumpLiftAmount * 14f;
        }

        private void HandleLanded(float impact)
        {
            if (disableAirborneHands) return;
            float strength = Mathf.Lerp(0.45f, 1.0f, impact);
            _verticalImpulseVel -= landingDipAmount * strength * 22f;
        }

        private void InitializeRig()
        {
            if (_initialized || characterAnimator == null || !characterAnimator.isHuman) return;

            _spine = characterAnimator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = characterAnimator.GetBoneTransform(HumanBodyBones.Chest);
            _upperChest = characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest);

            _leftArm = BuildArmRig(isRight: false);
            _rightArm = BuildArmRig(isRight: true);
            _initialized = _leftArm.valid && _rightArm.valid;
        }

        private ArmRig BuildArmRig(bool isRight)
        {
            var rig = new ArmRig();
            rig.shoulder = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightShoulder : HumanBodyBones.LeftShoulder);
            rig.upperArm = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
            rig.lowerArm = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            rig.hand = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);

            if (rig.upperArm == null || rig.lowerArm == null || rig.hand == null)
            {
                return rig;
            }

            rig.upperLen = Vector3.Distance(rig.upperArm.position, rig.lowerArm.position);
            rig.lowerLen = Vector3.Distance(rig.lowerArm.position, rig.hand.position);
            if (rig.upperLen < 0.05f || rig.lowerLen < 0.05f) return rig;

            rig.bindHandLocalRot = rig.hand.localRotation;
            rig.localForearmAxis = rig.hand.localPosition.sqrMagnitude > 0.0001f
                ? rig.hand.localPosition.normalized
                : (isRight ? Vector3.right : Vector3.left);

            string twistName = isRight ? "lowerarm_twist_01_r" : "lowerarm_twist_01_l";
            foreach (Transform child in rig.lowerArm)
            {
                if (child.name.ToLowerInvariant().Contains(twistName))
                {
                    rig.lowerArmTwist = child;
                    rig.bindTwistLocalRot = child.localRotation;
                    break;
                }
            }

            Transform indexProx = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform middleProx = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform middleInter = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightMiddleIntermediate : HumanBodyBones.LeftMiddleIntermediate);
            Transform ringProx = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightRingProximal : HumanBodyBones.LeftRingProximal);
            Transform littleProx = characterAnimator.GetBoneTransform(isRight ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            rig.indexProx = indexProx;
            rig.middleProx = middleProx;
            rig.middleInter = middleInter;
            rig.ringProx = ringProx;
            rig.littleProx = littleProx;

            Vector3 localForward;
            Vector3 localBackOfHand;

            if (middleProx != null && indexProx != null && littleProx != null)
            {
                Vector3 middleLocal = rig.hand.InverseTransformPoint(middleProx.position);
                Vector3 indexLocal = rig.hand.InverseTransformPoint(indexProx.position);
                Vector3 littleLocal = rig.hand.InverseTransformPoint(littleProx.position);

                rig.palmForwardLen = Vector3.Distance(rig.hand.position, middleProx.position);
                localForward = middleLocal.normalized;
                Vector3 localThumbSide = (indexLocal - littleLocal).normalized;
                localThumbSide = (localThumbSide - Vector3.Dot(localThumbSide, localForward) * localForward).normalized;

                localBackOfHand = isRight
                    ? Vector3.Cross(localThumbSide, localForward).normalized
                    : Vector3.Cross(localForward, localThumbSide).normalized;
            }
            else
            {
                rig.palmForwardLen = 0.085f;
                localForward = rig.hand.InverseTransformDirection((rig.hand.position - rig.lowerArm.position).normalized);
                localBackOfHand = rig.hand.InverseTransformDirection(Vector3.up);
                localBackOfHand = (localBackOfHand - Vector3.Dot(localBackOfHand, localForward) * localForward).normalized;
            }

            if (localForward.sqrMagnitude < 0.01f) localForward = Vector3.forward;
            if (localBackOfHand.sqrMagnitude < 0.01f) localBackOfHand = Vector3.up;

            rig.localHandForward = localForward;
            rig.localBackOfHand = localBackOfHand;
            rig.localHandBasis = Quaternion.LookRotation(localForward, localBackOfHand);

            // True bind-pose forearm back axis
            Vector3 worldBackAtRest = rig.hand.TransformDirection(localBackOfHand);
            rig.localForearmBackAxis = rig.lowerArm.InverseTransformDirection(worldBackAtRest).normalized;

            Vector3 worldThumbSideAtRest = rig.hand.TransformDirection(
                isRight
                    ? Vector3.Cross(localForward, localBackOfHand).normalized
                    : Vector3.Cross(localBackOfHand, localForward).normalized
            );
            Vector3 fingerCurlWorldAxis = isRight ? -worldThumbSideAtRest : worldThumbSideAtRest;
            Vector3 thumbCurlWorldAxis = (rig.hand.TransformDirection(localBackOfHand) * (isRight ? 1f : -1f) + fingerCurlWorldAxis * 0.25f).normalized;

            var fingerSpecs = isRight
                ? new (HumanBodyBones bone, float phase, float freq, float weight, bool isThumb)[]
                {
                    (HumanBodyBones.RightIndexProximal,     0.0f, 1.00f, 0.80f, false),
                    (HumanBodyBones.RightIndexIntermediate, 0.2f, 1.00f, 0.94f, false),
                    (HumanBodyBones.RightIndexDistal,       0.3f, 1.00f, 0.58f, false),
                    (HumanBodyBones.RightMiddleProximal,    0.7f, 0.93f, 0.84f, false),
                    (HumanBodyBones.RightMiddleIntermediate,0.9f, 0.93f, 0.98f, false),
                    (HumanBodyBones.RightMiddleDistal,      1.0f, 0.93f, 0.60f, false),
                    (HumanBodyBones.RightRingProximal,      1.4f, 1.07f, 0.88f, false),
                    (HumanBodyBones.RightRingIntermediate,  1.6f, 1.07f, 1.00f, false),
                    (HumanBodyBones.RightRingDistal,        1.7f, 1.07f, 0.62f, false),
                    (HumanBodyBones.RightLittleProximal,    2.1f, 1.15f, 0.92f, false),
                    (HumanBodyBones.RightLittleIntermediate,2.3f, 1.15f, 1.02f, false),
                    (HumanBodyBones.RightLittleDistal,      2.4f, 1.15f, 0.64f, false),
                    (HumanBodyBones.RightThumbProximal,     0.9f, 0.82f, 0.35f, true),
                    (HumanBodyBones.RightThumbIntermediate, 1.1f, 0.82f, 0.50f, true),
                    (HumanBodyBones.RightThumbDistal,       1.3f, 0.82f, 0.42f, true),
                }
                : new (HumanBodyBones bone, float phase, float freq, float weight, bool isThumb)[]
                {
                    (HumanBodyBones.LeftIndexProximal,     0.4f, 1.03f, 0.80f, false),
                    (HumanBodyBones.LeftIndexIntermediate, 0.6f, 1.03f, 0.94f, false),
                    (HumanBodyBones.LeftIndexDistal,       0.7f, 1.03f, 0.58f, false),
                    (HumanBodyBones.LeftMiddleProximal,    1.1f, 0.96f, 0.84f, false),
                    (HumanBodyBones.LeftMiddleIntermediate,1.3f, 0.96f, 0.98f, false),
                    (HumanBodyBones.LeftMiddleDistal,      1.4f, 0.96f, 0.60f, false),
                    (HumanBodyBones.LeftRingProximal,      1.8f, 1.09f, 0.88f, false),
                    (HumanBodyBones.LeftRingIntermediate,  2.0f, 1.09f, 1.00f, false),
                    (HumanBodyBones.LeftRingDistal,        2.1f, 1.09f, 0.62f, false),
                    (HumanBodyBones.LeftLittleProximal,    2.5f, 1.18f, 0.92f, false),
                    (HumanBodyBones.LeftLittleIntermediate,2.7f, 1.18f, 1.02f, false),
                    (HumanBodyBones.LeftLittleDistal,      2.8f, 1.18f, 0.64f, false),
                    (HumanBodyBones.LeftThumbProximal,     1.3f, 0.86f, 0.35f, true),
                    (HumanBodyBones.LeftThumbIntermediate, 1.5f, 0.86f, 0.50f, true),
                    (HumanBodyBones.LeftThumbDistal,       1.7f, 0.86f, 0.42f, true),
                };

            var fingerList = new List<FingerJoint>(fingerSpecs.Length);
            for (int i = 0; i < fingerSpecs.Length; i++)
            {
                var spec = fingerSpecs[i];
                Transform bone = characterAnimator.GetBoneTransform(spec.bone);
                if (bone == null) continue;

                Vector3 worldAxis = spec.isThumb ? thumbCurlWorldAxis : fingerCurlWorldAxis;
                fingerList.Add(new FingerJoint
                {
                    bone = bone,
                    localCurlAxis = bone.InverseTransformDirection(worldAxis).normalized,
                    phaseOffset = spec.phase,
                    freqMultiplier = spec.freq,
                    weight = spec.weight,
                    isThumb = spec.isThumb
                });
            }

            rig.fingers = fingerList.ToArray();
            rig.valid = true;
            return rig;
        }

        private bool IsFirstPersonActive()
        {
            if (!enableFirstPersonHands || cameraTransform == null) return false;
            if (bodyView != null && bodyView.IsThirdPersonPreview) return false;
            return true;
        }

        private float ComputeTargetIkWeight()
        {
            if (!IsFirstPersonActive()) return 0f;

            bool isCrouching = controller != null && controller.IsCrouching;
            bool isGrounded = controller == null || controller.IsGrounded;
            float horizSpeed = controller != null ? controller.HorizontalSpeed : 0f;
            bool isSprinting = controller != null && controller.IsSprinting && horizSpeed > (controller.walkSpeed + 0.35f);

            float target = idleWalkHandsWeight;
            if (isCrouching) target = Mathf.Max(target, crouchHandsWeight);
            if (raiseHandsWhileRunning && isSprinting) target = Mathf.Max(target, sprintHandsWeight);
            if (!disableAirborneHands && !isGrounded) target = Mathf.Max(target, airborneHandsWeight);

            float pitch = controller != null ? controller.Pitch : 0f;
            float lookDownRelax = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(34f, 66f, pitch));
            return target * (1f - lookDownRelax);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            bool isCrouching = controller != null && controller.IsCrouching;
            bool isGrounded = controller == null || controller.IsGrounded;
            float horizSpeed = controller != null ? controller.HorizontalSpeed : 0f;
            bool isSprinting = controller != null && controller.IsSprinting && horizSpeed > (controller.walkSpeed + 0.35f);

            float targetIk = ComputeTargetIkWeight();
            float smoothTime = 1f / Mathf.Max(1f, stateBlendSpeed);
            _activeIkWeight = Mathf.SmoothDamp(_activeIkWeight, targetIk, ref _activeIkWeightVel, smoothTime);

            bool activeSprintHands = raiseHandsWhileRunning && isSprinting;
            _crouchPoseBlend = Mathf.Lerp(_crouchPoseBlend, isCrouching ? 1f : 0f, dt * 8f);
            _sprintPoseBlend = Mathf.Lerp(_sprintPoseBlend, activeSprintHands ? 1f : 0f, dt * 7f);
            _sprintMotionWeight = Mathf.Lerp(_sprintMotionWeight, (activeSprintHands && isGrounded) ? 1f : 0f, dt * 7f);
            _airPoseBlend = disableAirborneHands ? 0f : Mathf.Lerp(_airPoseBlend, isGrounded ? 0f : 1f, dt * 10f);

            _breathPhase += dt * idleBreathSpeed;
            _fingerTimer += dt * fingerWaveSpeed;

            if (isGrounded && horizSpeed > 0.15f)
            {
                float freq = isSprinting ? runPumpFreq : crouchStrideFreq;
                float maxRef = controller != null
                    ? (isSprinting ? controller.runSpeed : controller.crouchSpeed)
                    : 3f;
                float speedNorm = Mathf.Clamp01(horizSpeed / Mathf.Max(0.1f, maxRef));
                _stridePhase += dt * freq * (0.45f + 0.55f * speedNorm);
            }

            Vector2 look = controller != null ? controller.LastLookDelta : Vector2.zero;
            Vector2 targetSway = new Vector2(
                Mathf.Clamp(-look.x * lookSwayPosition, -maxLookSwayOffset, maxLookSwayOffset),
                Mathf.Clamp(-look.y * lookSwayPosition, -maxLookSwayOffset, maxLookSwayOffset)
            );
            _smoothedLookSway = Vector2.Lerp(_smoothedLookSway, targetSway, dt * lookSwaySmooth);

            // Spring impulse for jump & landing
            float springForce = -_verticalImpulse * (springRecoverySpeed * springRecoverySpeed);
            float dampingForce = -_verticalImpulseVel * (springRecoverySpeed * 1.45f);
            _verticalImpulseVel += (springForce + dampingForce) * dt;
            _verticalImpulse = Mathf.Clamp(_verticalImpulse + _verticalImpulseVel * dt, -0.09f, 0.07f);
        }

        private void LateUpdate()
        {
            if (!_initialized) InitializeRig();
            if (!_initialized) return;

            bool fpActive = IsFirstPersonActive();

            if (_hasWorldOverride && (_worldLeftWeight > 0.001f || _worldRightWeight > 0.001f))
            {
                if (_worldLeftWeight > 0.001f)
                {
                    SolveHandWorldTarget(ref _leftArm, _worldLeftPos, _worldLeftForward, _worldLeftUp, _worldLeftElbowHint, _worldLeftWeight);
                    if (enableFingerMovement)
                    {
                        ApplyOverrideFingerGrip(ref _leftArm, _worldOverrideFingerCurlDeg, _worldOverrideThumbCurlDeg, _worldLeftWeight);
                    }
                }

                if (_worldRightWeight > 0.001f)
                {
                    Vector3 rightTarget = _worldRightPos;
                    if (_worldRightIsPalmTarget)
                    {
                        Vector3 fwd = _worldRightForward.sqrMagnitude > 0.001f ? _worldRightForward.normalized : transform.forward;
                        Vector3 back = _worldRightUp - Vector3.Dot(_worldRightUp, fwd) * fwd;
                        if (back.sqrMagnitude > 0.001f) back.Normalize();
                        else back = transform.right;

                        float wristBackOffset = Mathf.Clamp(_rightArm.palmForwardLen * 0.82f, 0.055f, 0.095f);
                        rightTarget = _worldRightPos - fwd * wristBackOffset + back * 0.022f;
                    }

                    SolveHandWorldTarget(ref _rightArm, rightTarget, _worldRightForward, _worldRightUp, _worldRightElbowHint, _worldRightWeight);
                    if (enableFingerMovement)
                    {
                        ApplyOverrideFingerGrip(ref _rightArm, _worldOverrideFingerCurlDeg, _worldOverrideThumbCurlDeg, _worldRightWeight);
                    }
                }

                FixForearmTwist(ref _leftArm);
                FixForearmTwist(ref _rightArm);
                return;
            }

            if (fpActive && _activeIkWeight > 0.001f && cameraTransform != null)
            {
                ApplyLookUpSpineAssist();

                float horizSpeed = controller != null ? controller.HorizontalSpeed : 0f;
                bool isGrounded = controller == null || controller.IsGrounded;
                float moveWeight = isGrounded ? Mathf.Clamp01(horizSpeed / 1.2f) : 0f;

                float sprintShare = Mathf.Clamp01(_sprintPoseBlend / Mathf.Max(0.001f, _sprintPoseBlend + _crouchPoseBlend + 0.001f));
                float lookRoll = _smoothedLookSway.x * 16f;

                SolveHand(ref _leftArm, false, crouchLeftHandOffset, moveWeight, sprintShare, lookRoll, _activeIkWeight);
                SolveHand(ref _rightArm, true, crouchRightHandOffset, moveWeight, sprintShare, lookRoll, _activeIkWeight);
            }

            if (enableFingerMovement)
            {
                float horizSpeed = controller != null ? controller.HorizontalSpeed : 0f;
                float moveWeight = (controller == null || controller.IsGrounded) ? Mathf.Clamp01(horizSpeed / 1.4f) : 0f;
                float fingerInfluence = fpActive ? 1f : 0.4f;
                ApplyLivingFingerMotion(ref _leftArm, false, _stridePhase + Mathf.PI, moveWeight, fingerInfluence);
                ApplyLivingFingerMotion(ref _rightArm, true, _stridePhase, moveWeight, fingerInfluence);
            }

            FixForearmTwist(ref _leftArm);
            FixForearmTwist(ref _rightArm);
        }

        private void ApplyLookUpSpineAssist()
        {
            if (controller == null || lookUpSpineFollow <= 0.001f) return;

            float upPitch = Mathf.Clamp(controller.Pitch, -55f, 0f) * lookUpSpineFollow * _activeIkWeight;
            if (Mathf.Abs(upPitch) < 0.05f) return;

            Vector3 pitchAxis = transform.right;
            if (_spine != null)
                _spine.rotation = Quaternion.AngleAxis(upPitch * 0.35f, pitchAxis) * _spine.rotation;
            if (_chest != null)
                _chest.rotation = Quaternion.AngleAxis(upPitch * 0.40f, pitchAxis) * _chest.rotation;
            if (_upperChest != null)
                _upperChest.rotation = Quaternion.AngleAxis(upPitch * 0.25f, pitchAxis) * _upperChest.rotation;
        }

        private void SolveHand(
            ref ArmRig arm,
            bool isRight,
            Vector3 crouchBaseLocalOffset,
            float moveWeight,
            float sprintShare,
            float lookRoll,
            float weight)
        {
            float side = isRight ? 1f : -1f;

            float phase = isRight ? _stridePhase : (_stridePhase + Mathf.PI);
            float breath = Mathf.Sin(_breathPhase + (isRight ? 0.3f : 0f)) * idleBreathAmount;

            float crouchForward = Mathf.Sin(phase);
            float crouchUp = -Mathf.Abs(Mathf.Cos(_stridePhase)) * 0.5f + Mathf.Sin(phase) * 0.5f;
            float crouchInward = -Mathf.Sin(phase) * side;
            Vector3 crouchStrideOffset = new Vector3(
                crouchInward * crouchStrideAmp.x,
                crouchUp * crouchStrideAmp.y,
                crouchForward * crouchStrideAmp.z
            ) * moveWeight;
            Vector3 crouchLocalTarget = crouchBaseLocalOffset + crouchStrideOffset;
            Vector3 crouchLocalHint = new Vector3(elbowHintLocalOffset.x * side, elbowHintLocalOffset.y, elbowHintLocalOffset.z);

            float swingSin = Mathf.Sin(phase);
            float swingU = 0.5f + 0.5f * swingSin * _sprintMotionWeight * sprintSwingScale;
            swingU = Mathf.Clamp01(swingU);

            Vector3 peakLocal = new Vector3(sprintSwingPeakOffset.x * side, sprintSwingPeakOffset.y, sprintSwingPeakOffset.z);
            Vector3 bottomLocal = new Vector3(sprintSwingBottomOffset.x * side, sprintSwingBottomOffset.y, sprintSwingBottomOffset.z);

            float arcCurve = Mathf.Sin(swingU * Mathf.PI);
            Vector3 sprintLocalTarget = Vector3.Lerp(bottomLocal, peakLocal, swingU)
                                      + new Vector3(0f, sprintPendulumArc.x * arcCurve, sprintPendulumArc.y * arcCurve);

            Vector3 elbowPeakLocal = new Vector3(sprintElbowPeakHint.x * side, sprintElbowPeakHint.y, sprintElbowPeakHint.z);
            Vector3 elbowBottomLocal = new Vector3(sprintElbowBottomHint.x * side, sprintElbowBottomHint.y, sprintElbowBottomHint.z);
            Vector3 sprintLocalHint = Vector3.Lerp(elbowBottomLocal, elbowPeakLocal, swingU);

            Vector3 baseTarget = Vector3.Lerp(crouchLocalTarget, sprintLocalTarget, sprintShare);
            Vector3 localHint = Vector3.Lerp(crouchLocalHint, sprintLocalHint, sprintShare);

            Vector3 airDelta = new Vector3(airborneHandDelta.x * side, airborneHandDelta.y, airborneHandDelta.z) * _airPoseBlend;
            Vector3 swayOffset = new Vector3(_smoothedLookSway.x, _smoothedLookSway.y + _verticalImpulse + breath, 0f);

            float airFloatY = 0f;
            if (!disableAirborneHands && controller != null && !controller.IsGrounded)
            {
                airFloatY = Mathf.Clamp(-controller.VerticalVelocity * 0.004f, -0.025f, 0.05f);
            }

            Vector3 finalLocalTarget = baseTarget + airDelta + swayOffset + Vector3.up * airFloatY;
            Vector3 targetWorldPos = cameraTransform.TransformPoint(finalLocalTarget);
            Vector3 hintWorldPos = cameraTransform.TransformPoint(localHint);

            // Save Animator pre-IK rotations
            Quaternion animUpperRot = arm.upperArm.rotation;
            Quaternion animLowerRot = arm.lowerArm.rotation;
            Quaternion animHandRot = arm.hand.rotation;

            Vector3 shoulderPos = arm.upperArm.position;
            float lenA = arm.upperLen;
            float lenB = arm.lowerLen;

            Vector3 toTarget = targetWorldPos - shoulderPos;
            float dist = toTarget.magnitude;
            float minDist = Mathf.Abs(lenA - lenB) + 0.015f;
            float maxDist = (lenA + lenB) * 0.985f;
            float clampedDist = Mathf.Clamp(dist, minDist, maxDist);

            Vector3 dirAT = dist > 0.0001f ? (toTarget / dist) : cameraTransform.forward;
            Vector3 clampedTargetPos = shoulderPos + dirAT * clampedDist;

            Vector3 toHint = hintWorldPos - shoulderPos;
            Vector3 bendDir = toHint - Vector3.Dot(toHint, dirAT) * dirAT;
            if (bendDir.sqrMagnitude < 0.0001f)
            {
                bendDir = -cameraTransform.up;
                bendDir = bendDir - Vector3.Dot(bendDir, dirAT) * dirAT;
            }
            bendDir.Normalize();

            float cosAlpha = Mathf.Clamp((lenA * lenA + clampedDist * clampedDist - lenB * lenB) / (2f * lenA * clampedDist), -1f, 1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));
            Vector3 targetElbowPos = shoulderPos + dirAT * (lenA * cosAlpha) + bendDir * (lenA * sinAlpha);

            Vector3 curUpperDir = (arm.lowerArm.position - shoulderPos).normalized;
            Vector3 desUpperDir = (targetElbowPos - shoulderPos).normalized;
            if (curUpperDir.sqrMagnitude > 0.0001f && desUpperDir.sqrMagnitude > 0.0001f)
            {
                arm.upperArm.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * arm.upperArm.rotation;
            }

            Vector3 curLowerDir = (arm.hand.position - arm.lowerArm.position).normalized;
            Vector3 desLowerDir = (clampedTargetPos - arm.lowerArm.position).normalized;
            if (curLowerDir.sqrMagnitude > 0.0001f && desLowerDir.sqrMagnitude > 0.0001f)
            {
                arm.lowerArm.rotation = Quaternion.FromToRotation(curLowerDir, desLowerDir) * arm.lowerArm.rotation;
            }

            float activeWristAlign = Mathf.Lerp(wristForearmAlignment, 0.90f, sprintShare);
            float subtleWristFlex = Mathf.Sin(phase) * (1.2f + 4.0f * sprintShare * _sprintMotionWeight) * moveWeight + _verticalImpulse * 50f;
            float totalPitch = wristNaturalPitchDeg + sprintShare * 6f + subtleWristFlex;
            float totalYaw = wristInwardYawDeg + sprintShare * 10f;
            float totalRoll = Mathf.Lerp(crouchPalmRollDeg, sprintPalmRollDeg, sprintShare) + lookRoll * lookSwayRollDeg;

            Quaternion camHandRef = Quaternion.Euler(-totalPitch, -side * totalYaw, 0f);
            Vector3 camForwardWorld = cameraTransform.TransformDirection(camHandRef * Vector3.forward).normalized;

            Vector3 desiredWorldForward = Vector3.Slerp(camForwardWorld, desLowerDir, activeWristAlign).normalized;
            desiredWorldForward = (Quaternion.AngleAxis(-totalPitch * 0.35f, cameraTransform.right) * desiredWorldForward).normalized;

            Vector3 upPerp = cameraTransform.up - Vector3.Dot(cameraTransform.up, desiredWorldForward) * desiredWorldForward;
            if (upPerp.sqrMagnitude < 0.001f) upPerp = transform.up;
            upPerp.Normalize();
            Vector3 desiredWorldBack = (Quaternion.AngleAxis(-side * totalRoll, desiredWorldForward) * upPerp).normalized;

            Vector3 curForearmBack = arm.lowerArm.TransformDirection(arm.localForearmBackAxis);
            Vector3 projCurBack = curForearmBack - Vector3.Dot(curForearmBack, desLowerDir) * desLowerDir;
            Vector3 projDesBack = desiredWorldBack - Vector3.Dot(desiredWorldBack, desLowerDir) * desLowerDir;
            if (projCurBack.sqrMagnitude > 0.0001f && projDesBack.sqrMagnitude > 0.0001f)
            {
                float forearmRoll = Vector3.SignedAngle(projCurBack.normalized, projDesBack.normalized, desLowerDir);
                arm.lowerArm.rotation = Quaternion.AngleAxis(forearmRoll * 0.75f, desLowerDir) * arm.lowerArm.rotation;
            }

            Quaternion desiredHandRot = Quaternion.LookRotation(desiredWorldForward, desiredWorldBack) * Quaternion.Inverse(arm.localHandBasis);
            arm.hand.rotation = desiredHandRot;

            if (weight < 0.999f)
            {
                arm.upperArm.rotation = Quaternion.Slerp(animUpperRot, arm.upperArm.rotation, weight);
                arm.lowerArm.rotation = Quaternion.Slerp(animLowerRot, arm.lowerArm.rotation, weight);
                arm.hand.rotation = Quaternion.Slerp(animHandRot, arm.hand.rotation, weight);
            }
        }

        private void FixForearmTwist(ref ArmRig arm)
        {
            if (!arm.valid || arm.lowerArmTwist == null || arm.hand == null || arm.lowerArm == null) return;

            Vector3 axis = arm.localForearmAxis;
            if (axis.sqrMagnitude < 0.0001f) return;
            axis.Normalize();

            Vector3 curHandBackWorld = arm.hand.TransformDirection(arm.localBackOfHand);
            Vector3 curHandBackInLower = arm.lowerArm.InverseTransformDirection(curHandBackWorld);

            Vector3 restProj = Vector3.ProjectOnPlane(arm.localForearmBackAxis, axis);
            Vector3 curProj = Vector3.ProjectOnPlane(curHandBackInLower, axis);

            if (restProj.sqrMagnitude < 0.0001f || curProj.sqrMagnitude < 0.0001f)
            {
                arm.lowerArmTwist.localRotation = arm.bindTwistLocalRot;
                return;
            }

            float twistAngleDeg = Vector3.SignedAngle(restProj.normalized, curProj.normalized, axis);
            float share = Mathf.Clamp01(Mathf.Max(forearmTwistShare, 0.62f));
            arm.lowerArmTwist.localRotation = Quaternion.AngleAxis(twistAngleDeg * share, axis) * arm.bindTwistLocalRot;
        }

        private void ApplyLivingFingerMotion(ref ArmRig arm, bool isRight, float stridePhase, float moveWeight, float influence)
        {
            if (arm.fingers == null || arm.fingers.Length == 0) return;

            float baseRelax = Mathf.Lerp(0f, crouchRelaxOpenDeg, _crouchPoseBlend) * (1f - _sprintPoseBlend);
            float stateCurl = sprintFingerCurlDeg * _sprintPoseBlend
                            - 5f * _airPoseBlend
                            - _verticalImpulse * 130f;

            float strideRipple = Mathf.Sin(stridePhase - 0.5f) * (2.5f + 4.5f * _sprintPoseBlend) * moveWeight;

            for (int i = 0; i < arm.fingers.Length; i++)
            {
                FingerJoint fj = arm.fingers[i];
                if (fj.bone == null) continue;

                float t = _fingerTimer * fj.freqMultiplier + fj.phaseOffset + (isRight ? 0f : 0.85f);
                float organicWave = (Mathf.Sin(t) * 0.72f + Mathf.Sin(t * 1.73f + 1.1f) * 0.28f) * fingerWaveDeg;

                float totalDeg = (baseRelax + stateCurl + organicWave + strideRipple) * fj.weight * influence;
                fj.bone.localRotation = fj.bone.localRotation * Quaternion.AngleAxis(totalDeg, fj.localCurlAxis);
            }
        }

        private void SolveHandWorldTarget(
            ref ArmRig arm,
            Vector3 targetWorldPos,
            Vector3 desiredWorldForward,
            Vector3 desiredWorldBack,
            Vector3 hintWorldPos,
            float weight)
        {
            if (!arm.valid) return;

            Quaternion animUpperRot = arm.upperArm.rotation;
            Quaternion animLowerRot = arm.lowerArm.rotation;
            Quaternion animHandRot = arm.hand.rotation;

            Vector3 shoulderPos = arm.upperArm.position;
            float lenA = arm.upperLen;
            float lenB = arm.lowerLen;

            Vector3 toTarget = targetWorldPos - shoulderPos;
            float dist = toTarget.magnitude;
            float minDist = Mathf.Abs(lenA - lenB) + 0.015f;
            float maxDist = (lenA + lenB) * 0.992f;
            float clampedDist = Mathf.Clamp(dist, minDist, maxDist);

            Vector3 dirAT = dist > 0.0001f ? (toTarget / dist) : transform.forward;
            Vector3 clampedTargetPos = shoulderPos + dirAT * clampedDist;

            Vector3 toHint = hintWorldPos - shoulderPos;
            Vector3 bendDir = toHint - Vector3.Dot(toHint, dirAT) * dirAT;
            if (bendDir.sqrMagnitude < 0.0001f)
            {
                bendDir = -Vector3.up;
                bendDir = bendDir - Vector3.Dot(bendDir, dirAT) * dirAT;
            }
            bendDir.Normalize();

            float cosAlpha = Mathf.Clamp((lenA * lenA + clampedDist * clampedDist - lenB * lenB) / (2f * lenA * clampedDist), -1f, 1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));
            Vector3 targetElbowPos = shoulderPos + dirAT * (lenA * cosAlpha) + bendDir * (lenA * sinAlpha);

            Vector3 curUpperDir = (arm.lowerArm.position - shoulderPos).normalized;
            Vector3 desUpperDir = (targetElbowPos - shoulderPos).normalized;
            if (curUpperDir.sqrMagnitude > 0.0001f && desUpperDir.sqrMagnitude > 0.0001f)
            {
                arm.upperArm.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * arm.upperArm.rotation;
            }

            Vector3 curLowerDir = (arm.hand.position - arm.lowerArm.position).normalized;
            Vector3 desLowerDir = (clampedTargetPos - arm.lowerArm.position).normalized;
            if (curLowerDir.sqrMagnitude > 0.0001f && desLowerDir.sqrMagnitude > 0.0001f)
            {
                arm.lowerArm.rotation = Quaternion.FromToRotation(curLowerDir, desLowerDir) * arm.lowerArm.rotation;
            }

            Vector3 fwd = desiredWorldForward.sqrMagnitude > 0.001f ? desiredWorldForward.normalized : desLowerDir;
            Vector3 upPerp = desiredWorldBack - Vector3.Dot(desiredWorldBack, fwd) * fwd;
            if (upPerp.sqrMagnitude < 0.001f) upPerp = Vector3.up;
            upPerp.Normalize();

            Vector3 curForearmBack = arm.lowerArm.TransformDirection(arm.localForearmBackAxis);
            Vector3 projCurBack = curForearmBack - Vector3.Dot(curForearmBack, desLowerDir) * desLowerDir;
            Vector3 projDesBack = upPerp - Vector3.Dot(upPerp, desLowerDir) * desLowerDir;
            if (projCurBack.sqrMagnitude > 0.0001f && projDesBack.sqrMagnitude > 0.0001f)
            {
                float forearmRoll = Vector3.SignedAngle(projCurBack.normalized, projDesBack.normalized, desLowerDir);
                arm.lowerArm.rotation = Quaternion.AngleAxis(forearmRoll * 0.92f, desLowerDir) * arm.lowerArm.rotation;
            }

            arm.hand.rotation = Quaternion.LookRotation(fwd, upPerp) * Quaternion.Inverse(arm.localHandBasis);

            if (weight < 0.999f)
            {
                arm.upperArm.rotation = Quaternion.Slerp(animUpperRot, arm.upperArm.rotation, weight);
                arm.lowerArm.rotation = Quaternion.Slerp(animLowerRot, arm.lowerArm.rotation, weight);
                arm.hand.rotation = Quaternion.Slerp(animHandRot, arm.hand.rotation, weight);
            }
        }

        private void ApplyOverrideFingerGrip(ref ArmRig arm, float gripCurlDeg, float thumbCurlDeg, float weight)
        {
            if (arm.fingers == null || arm.fingers.Length == 0) return;
            for (int i = 0; i < arm.fingers.Length; i++)
            {
                FingerJoint fj = arm.fingers[i];
                if (fj.bone == null) continue;
                float baseDeg = fj.isThumb ? thumbCurlDeg : gripCurlDeg;
                float deg = baseDeg * fj.weight * weight;
                fj.bone.localRotation = fj.bone.localRotation * Quaternion.AngleAxis(deg, fj.localCurlAxis);
            }
        }
    }
}
