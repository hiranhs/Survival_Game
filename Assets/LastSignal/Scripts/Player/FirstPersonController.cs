using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        public Transform cameraPivot;

        public Camera playerCamera;

        public Animator characterAnimator;

        public FirstPersonLedgeClimb ledgeClimb;

        public InputActionAsset inputActions;

        [Header("Movement Speeds (m/s)")]
        public float walkSpeed = 2.6f;
        public float runSpeed = 5.4f;
        public float crouchSpeed = 1.45f;
        public float groundAcceleration = 14f;
        public float groundDeceleration = 16f;
        [Range(0f, 1f)] public float airControl = 0.35f;

        [Header("Jump & Gravity")]
        public float jumpHeight = 1.15f;
        public float gravity = -19.62f;
        public float coyoteTime = 0.12f;
        public float jumpBufferTime = 0.12f;

        [Header("Crouch Settings")]
        public bool toggleCrouch = true;
        public float standingHeight = 1.82f;
        public float crouchHeight = 1.16f;
        public float standingEyeHeight = 1.73f;
        public float crouchEyeHeight = 1.12f;
        public float eyeForwardOffset = 0.09f;
        public float crouchTransitionSpeed = 10f;
        public LayerMask ceilingMask = ~0;

        [Header("Mouse Look")]
        public float mouseSensitivity = 0.14f;
        public float gamepadLookSensitivity = 120f;
        public float minPitch = -82f;
        public float maxPitch = 82f;
        public bool lockCursorOnStart = true;

        [Header("Realistic Camera Feel")]
        public bool enableHeadbob = true;
        public bool disableFallingAnimation = true;
        public bool disableLandingFallDip = true;
        public float slopeStickDownForce = 9.0f;
        public float slopeSnapProbeDistance = 0.65f;
        public float walkBobFrequency = 8.5f;
        public float walkBobAmplitude = 0.028f;
        public float runBobFrequency = 13.5f;
        public float runBobAmplitude = 0.055f;
        public float crouchBobFrequency = 6.0f;
        public float crouchBobAmplitude = 0.018f;
        public float baseFov = 68f;
        public float sprintFov = 74f;
        public float fovLerpSpeed = 7f;
        public float landingDipStrength = 0.08f;
        public float landingDipRecovery = 10f;

        public enum FootstepPlaybackMode
        {
            Auto,
            SingleStepOneShot,
            LoopingTrack
        }

        [Header("Footstep Audio (Clean Normal Footsteps + Optional Custom Clip Slot)")]
        public AudioClip footstepClip;
        public bool useBuiltInMaleFootstep = true;
        public FootstepPlaybackMode footstepPlaybackMode = FootstepPlaybackMode.Auto;
        [Range(0f, 1.5f)] public float walkFootstepVolume = 0.48f;
        [Range(0f, 1.5f)] public float runFootstepVolume = 0.68f;
        [Range(0f, 1.5f)] public float crouchFootstepVolume = 0.22f;
        public float walkStepInterval = 0.50f;
        public float runStepInterval = 0.31f;
        public float crouchStepInterval = 0.68f;
        [Range(0f, 0.25f)] public float stepTimingVariation = 0.05f;
        public float footstepBasePitch = 1.0f;
        [Range(0f, 0.25f)] public float footstepPitchRandomness = 0.05f;
        public float runLoopPitch = 1.35f;

        public void RestoreFullStamina() { }

        public void TeleportTo(Vector3 worldPos, float worldYawDeg, float pitchDeg = 0f)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            bool wasEnabled = _cc != null && _cc.enabled;
            if (wasEnabled) _cc.enabled = false;

            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _airborneTime = 0f;
            _groundedGraceTimer = 0.16f;
            _landingDipOffset = 0f;
            _pitch = Mathf.Clamp(pitchDeg, minPitch, maxPitch);

            transform.position = worldPos;
            transform.rotation = Quaternion.Euler(0f, worldYawDeg, 0f);

            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }

            Physics.SyncTransforms();
            if (wasEnabled) _cc.enabled = true;
        }
        public bool IsGrounded => _isGrounded || _groundedGraceTimer > 0f;
        public bool IsCrouching => _isCrouching;
        public bool IsSprinting => _isSprinting;
        public float HorizontalSpeed => new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude;
        public float VerticalVelocity => _verticalVelocity;
        public float Pitch => _pitch;
        public Vector2 LastLookDelta => _lastLookDelta;
        public string CurrentStateName { get; private set; } = "Idle";

        public event System.Action OnJumped;
        public event System.Action<float> OnLanded;

        private CharacterController _cc;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _pitch;
        private Vector2 _lastLookDelta;
        private bool _isGrounded;
        private bool _wasGrounded;
        private bool _isCrouching;
        private bool _isSprinting;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _groundedGraceTimer;
        private float _airborneTime;
        private float _currentEyeHeight;
        private float _bobTimer;
        private float _bobBlend;
        private float _landingDipOffset;
        private float _animSpeedParam;
        private bool _cursorLocked;
        private enum FootstepSurface
        {
            Dirt,
            Wood,
            Stone,
            Metal
        }

        private AudioSource _footstepAudio;
        private AudioClip[] _dirtStepClips;
        private AudioClip[] _dirtRunStepClips;
        private AudioClip[] _woodStepClips;
        private AudioClip[] _stoneStepClips;
        private AudioClip[] _metalStepClips;
        private int _lastStepClipIndex = -1;
        private float _footstepTimer;
        private bool _wasMovingForSteps;
        private bool _isLeftFootStep = true;

        // Input System actions
        private InputActionAsset _runtimeInputActions;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _crouchAction;
        private InputAction _jumpAction;

        // Animator parameter hashes
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashVerticalVelocity = Animator.StringToHash("VerticalVelocity");
        private static readonly int HashJump = Animator.StringToHash("Jump");

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            if (cameraPivot == null && playerCamera != null)
            {
                cameraPivot = playerCamera.transform.parent != transform ? playerCamera.transform.parent : playerCamera.transform;
            }
            if (characterAnimator == null)
            {
                characterAnimator = GetComponentInChildren<Animator>();
            }
            if (ledgeClimb == null)
            {
                ledgeClimb = GetComponent<FirstPersonLedgeClimb>();
            }

            _currentEyeHeight = standingEyeHeight;
            ApplyControllerHeight(standingHeight);

            if (characterAnimator != null)
            {
                characterAnimator.applyRootMotion = false;
            }

            if (playerCamera != null)
            {
                playerCamera.fieldOfView = baseFov;
            }

            _footstepAudio = gameObject.AddComponent<AudioSource>();
            _footstepAudio.spatialBlend = 0f;
            _footstepAudio.playOnAwake = false;
            _footstepAudio.loop = false;

            BuildNaturalFootstepBanks();
        }

        private void OnEnable()
        {
            BindInputActions();
            if (lockCursorOnStart)
            {
                SetCursorLock(true);
            }
        }

        private void OnDisable()
        {
            UnbindInputActions();
            StopFootstepAudioImmediate();
        }

        private void OnDestroy()
        {
            DestroyClipBank(ref _dirtStepClips);
            DestroyClipBank(ref _dirtRunStepClips);
            DestroyClipBank(ref _woodStepClips);
            DestroyClipBank(ref _stoneStepClips);
            DestroyClipBank(ref _metalStepClips);
            if (_runtimeInputActions != null)
            {
                Destroy(_runtimeInputActions);
                _runtimeInputActions = null;
            }
        }

        private void BindInputActions()
        {
            if (inputActions != null)
            {
                if (_runtimeInputActions == null)
                {
                    _runtimeInputActions = Instantiate(inputActions);
                }

                var playerMap = _runtimeInputActions.FindActionMap("Player", throwIfNotFound: false);
                if (playerMap != null)
                {
                    _moveAction = playerMap.FindAction("Move", throwIfNotFound: false);
                    _lookAction = playerMap.FindAction("Look", throwIfNotFound: false);
                    _sprintAction = playerMap.FindAction("Sprint", throwIfNotFound: false);
                    _crouchAction = playerMap.FindAction("Crouch", throwIfNotFound: false);
                    _jumpAction = playerMap.FindAction("Jump", throwIfNotFound: false);
                    playerMap.Enable();
                }
            }
        }

        private void UnbindInputActions()
        {
            if (_runtimeInputActions != null)
            {
                var playerMap = _runtimeInputActions.FindActionMap("Player", throwIfNotFound: false);
                playerMap?.Disable();
            }
        }

        private void Update()
        {
            if (LastSignal.UI.PauseMenuController.IsPaused) return;

            HandleCursorToggle();

            if (ledgeClimb != null && ledgeClimb.IsClimbing)
            {
                StopFootstepAudioImmediate();
                HandleLookWhileClimbing();
                UpdateCameraRig();
                CurrentStateName = "Climb";
                return;
            }

            HandleLook();
            HandleCrouchInput();
            HandleMovementAndJump();
            UpdateFootstepAudio();
            UpdateCameraRig();
            UpdateAnimator();
        }

        private void HandleLookWhileClimbing()
        {
            if (!_cursorLocked)
            {
                _lastLookDelta = Vector2.zero;
                return;
            }

            Vector2 lookDelta = _lookAction != null
                ? _lookAction.ReadValue<Vector2>()
                : (Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero);

            float pitchDelta = lookDelta.y * mouseSensitivity * 0.45f;
            _lastLookDelta = new Vector2(0f, pitchDelta);
            _pitch = Mathf.Clamp(_pitch - pitchDelta, -45f, 45f);
        }

        public void NotifyClimbFinished(bool restoreCrouch)
        {
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = -2f;
            _isGrounded = true;
            _coyoteTimer = coyoteTime;
            _jumpBufferTimer = 0f;
            _isCrouching = restoreCrouch && !CanStandUp();
            ApplyControllerHeight(_isCrouching ? crouchHeight : standingHeight);
        }

        private void HandleCursorToggle()
        {
            if (LastSignal.UI.PauseMenuController.IsPaused || LastSignal.World.CursedPriestAI.IsCaughtMenuActive)
            {
                return;
            }

            var mouse = Mouse.current;
            if (!_cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                SetCursorLock(true);
            }
        }

        public void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLook()
        {
            if (!_cursorLocked)
            {
                _lastLookDelta = Vector2.zero;
                return;
            }

            Vector2 lookDelta = Vector2.zero;
            bool isGamepad = false;

            if (_lookAction != null)
            {
                lookDelta = _lookAction.ReadValue<Vector2>();
                if (_lookAction.activeControl != null && _lookAction.activeControl.device is Gamepad)
                {
                    isGamepad = true;
                }
            }
            else if (Mouse.current != null)
            {
                lookDelta = Mouse.current.delta.ReadValue();
            }

            float yawDelta;
            float pitchDelta;

            if (isGamepad)
            {
                yawDelta = lookDelta.x * gamepadLookSensitivity * Time.deltaTime;
                pitchDelta = lookDelta.y * gamepadLookSensitivity * Time.deltaTime;
            }
            else
            {
                yawDelta = lookDelta.x * mouseSensitivity;
                pitchDelta = lookDelta.y * mouseSensitivity;
            }

            _lastLookDelta = new Vector2(yawDelta, pitchDelta);
            transform.Rotate(Vector3.up * yawDelta);
            _pitch = Mathf.Clamp(_pitch - pitchDelta, minPitch, maxPitch);
        }

        private Vector2 ReadMoveInput()
        {
            if (_moveAction != null)
            {
                return Vector2.ClampMagnitude(_moveAction.ReadValue<Vector2>(), 1f);
            }

            var kb = Keyboard.current;
            if (kb == null) return Vector2.zero;

            float x = 0f;
            float y = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
        }

        private bool ReadSprintHeld()
        {
            if (_sprintAction != null && _sprintAction.IsPressed()) return true;
            var kb = Keyboard.current;
            return kb != null && kb.leftShiftKey.isPressed;
        }

        private bool ReadJumpPressed()
        {
            if (_jumpAction != null && _jumpAction.WasPressedThisFrame()) return true;
            var kb = Keyboard.current;
            return kb != null && kb.spaceKey.wasPressedThisFrame;
        }

        private bool ReadJumpHeld()
        {
            if (_jumpAction != null && _jumpAction.IsPressed()) return true;
            var kb = Keyboard.current;
            return kb != null && kb.spaceKey.isPressed;
        }

        private void HandleCrouchInput()
        {
            var kb = Keyboard.current;

            if (toggleCrouch)
            {
                bool pressed = (_crouchAction != null && _crouchAction.WasPressedThisFrame()) ||
                               (kb != null && (kb.cKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame));
                if (pressed)
                {
                    if (_isCrouching)
                    {
                        if (CanStandUp())
                        {
                            _isCrouching = false;
                        }
                    }
                    else
                    {
                        _isCrouching = true;
                    }
                }
            }
            else
            {
                bool held = (_crouchAction != null && _crouchAction.IsPressed()) ||
                            (kb != null && (kb.cKey.isPressed || kb.leftCtrlKey.isPressed));
                if (held)
                {
                    _isCrouching = true;
                }
                else if (_isCrouching && CanStandUp())
                {
                    _isCrouching = false;
                }
            }

            float targetHeight = _isCrouching ? crouchHeight : standingHeight;
            float nextHeight = Mathf.Lerp(_cc.height, targetHeight, Time.deltaTime * crouchTransitionSpeed);
            ApplyControllerHeight(nextHeight);
        }

        private void ApplyControllerHeight(float height)
        {
            _cc.height = height;
            _cc.center = new Vector3(0f, height * 0.5f, 0f);
        }

        private bool CanStandUp()
        {
            float radius = Mathf.Max(0.1f, _cc.radius * 0.9f);
            Vector3 origin = transform.position + Vector3.up * (_cc.height - radius);
            float checkDist = Mathf.Max(0.05f, standingHeight - _cc.height + 0.05f);

            var hits = Physics.SphereCastAll(origin, radius, Vector3.up, checkDist, ceilingMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (!hits[i].transform.IsChildOf(transform) && hits[i].transform != transform)
                {
                    return false;
                }
            }
            return true;
        }

        private void HandleMovementAndJump()
        {
            float dt = Time.deltaTime;
            bool wasGroundedBeforeMove = _isGrounded || _cc.isGrounded;
            _wasGrounded = _isGrounded;
            _isGrounded = _cc.isGrounded;

            if (_isGrounded)
            {
                if (!disableLandingFallDip && !_wasGrounded && _airborneTime >= 0.35f && _verticalVelocity < -6.5f)
                {
                    float impact = Mathf.Clamp01((-_verticalVelocity - 6.5f) / 10f);
                    _landingDipOffset = -landingDipStrength * (0.4f + 0.6f * impact);
                    OnLanded?.Invoke(impact);
                }
                _airborneTime = 0f;
                _groundedGraceTimer = 0.16f;
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
            }
            else
            {
                _coyoteTimer -= dt;
                _groundedGraceTimer = Mathf.Max(0f, _groundedGraceTimer - dt);
                _airborneTime += dt;
            }

            bool stableGrounded = _isGrounded || _groundedGraceTimer > 0f;
            bool jumpPressed = ReadJumpPressed();

            if (ledgeClimb != null && ledgeClimb.enableLedgeClimb && (jumpPressed || (!_isGrounded && ReadJumpHeld())))
            {
                if (ledgeClimb.TryStartClimb())
                {
                    _jumpBufferTimer = 0f;
                    _horizontalVelocity = Vector3.zero;
                    _verticalVelocity = 0f;
                    CurrentStateName = "Climb";
                    return;
                }
            }

            if (jumpPressed)
            {
                _jumpBufferTimer = jumpBufferTime;
            }
            else
            {
                _jumpBufferTimer -= dt;
            }

            Vector2 moveInput = ReadMoveInput();
            bool hasMoveInput = moveInput.sqrMagnitude > 0.01f;
            bool wantsSprint = ReadSprintHeld() && hasMoveInput && moveInput.y > 0.1f;

            if (wantsSprint && _isCrouching && CanStandUp())
            {
                _isCrouching = false;
            }

            _isSprinting = !_isCrouching && stableGrounded && wantsSprint;

            float targetSpeed = _isCrouching ? crouchSpeed : (_isSprinting ? runSpeed : walkSpeed);
            Vector3 desiredDirection = (transform.right * moveInput.x + transform.forward * moveInput.y);
            if (desiredDirection.sqrMagnitude > 1f) desiredDirection.Normalize();
            Vector3 desiredHorizontal = desiredDirection * targetSpeed;

            float accelRate = hasMoveInput ? groundAcceleration : groundDeceleration;
            if (!stableGrounded) accelRate *= airControl;

            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, desiredHorizontal, accelRate * dt);

            bool jumpedThisFrame = false;
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                if (_isCrouching)
                {
                    if (CanStandUp())
                    {
                        _isCrouching = false;
                    }
                    else
                    {
                        _jumpBufferTimer = 0f;
                    }
                }

                if (!_isCrouching)
                {
                    _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    _isGrounded = false;
                    _groundedGraceTimer = 0f;
                    _coyoteTimer = 0f;
                    _jumpBufferTimer = 0f;
                    jumpedThisFrame = true;

                    if (characterAnimator != null && !disableFallingAnimation)
                    {
                        characterAnimator.SetTrigger(HashJump);
                    }
                    OnJumped?.Invoke();
                }
            }

            // Apply gravity
            _verticalVelocity += gravity * dt;

            Vector3 motion = _horizontalVelocity + Vector3.up * _verticalVelocity;
            bool onWalkableSlope = false;

            if (!jumpedThisFrame && (wasGroundedBeforeMove || _groundedGraceTimer > 0f) && _verticalVelocity <= 0.1f)
            {
                if (TryProbeWalkableGroundBelow(slopeSnapProbeDistance, out RaycastHit slopeHit))
                {
                    onWalkableSlope = true;
                    Vector3 projected = Vector3.ProjectOnPlane(_horizontalVelocity, slopeHit.normal);
                    if (projected.y < 0f)
                    {
                        motion.x = projected.x;
                        motion.z = projected.z;
                        float downhillDrop = projected.y - Mathf.Max(slopeStickDownForce, HorizontalSpeed * 1.35f);
                        motion.y = Mathf.Min(motion.y, downhillDrop);
                    }
                    else
                    {
                        motion.y = Mathf.Min(motion.y, -Mathf.Max(4.0f, slopeStickDownForce * 0.55f));
                    }
                }
            }

            _cc.Move(motion * dt);

            if (!jumpedThisFrame && (wasGroundedBeforeMove || onWalkableSlope) && !_cc.isGrounded)
            {
                if (TryProbeWalkableGroundBelow(0.45f, out RaycastHit snapHit))
                {
                    float snapDist = Mathf.Clamp(snapHit.distance + 0.02f, 0.005f, 0.45f);
                    _cc.Move(Vector3.down * snapDist);
                }
            }

            _isGrounded = _cc.isGrounded;
            if (_isGrounded && !jumpedThisFrame)
            {
                _groundedGraceTimer = 0.16f;
                _airborneTime = 0f;
                if (_verticalVelocity < -2f)
                {
                    _verticalVelocity = -2f;
                }
            }

            // Update readable state string
            UpdateStateLabel();
        }

        private bool TryProbeWalkableGroundBelow(float maxDistance, out RaycastHit bestHit)
        {
            bestHit = default;
            if (_cc == null || maxDistance <= 0.01f) return false;

            float probeRadius = Mathf.Max(0.12f, _cc.radius * 0.82f);
            float startLift = probeRadius + 0.10f;
            Vector3 origin = transform.position + Vector3.up * startLift;
            float castDist = maxDistance + 0.10f;

            RaycastHit[] hits = Physics.SphereCastAll(origin, probeRadius, Vector3.down, castDist, ~0, QueryTriggerInteraction.Ignore);
            float closestSurfaceGap = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (h.normal.y < 0.42f) continue;

                float verticalGap = transform.position.y - h.point.y;
                if (verticalGap >= -0.15f && verticalGap <= maxDistance && verticalGap < closestSurfaceGap)
                {
                    closestSurfaceGap = verticalGap;
                    bestHit = h;
                    bestHit.distance = Mathf.Max(0f, verticalGap);
                    found = true;
                }
            }

            return found;
        }

        private void UpdateStateLabel()
        {
            if (!_isGrounded)
            {
                CurrentStateName = _verticalVelocity > 0.25f ? "Jump" : "Fall";
            }
            else if (_isCrouching)
            {
                CurrentStateName = HorizontalSpeed > 0.15f ? "Crouch Walk" : "Crouch Idle";
            }
            else if (_isSprinting && HorizontalSpeed > walkSpeed + 0.4f)
            {
                CurrentStateName = "Run";
            }
            else if (HorizontalSpeed > 0.15f)
            {
                CurrentStateName = "Walk";
            }
            else
            {
                CurrentStateName = "Idle";
            }
        }

        private void UpdateCameraRig()
        {
            if (cameraPivot == null) return;

            float dt = Time.deltaTime;
            float targetEyeY = _isCrouching ? crouchEyeHeight : standingEyeHeight;
            _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, targetEyeY, dt * crouchTransitionSpeed);
            _landingDipOffset = disableLandingFallDip
                ? 0f
                : Mathf.Lerp(_landingDipOffset, 0f, dt * landingDipRecovery);

            bool wantsBob = enableHeadbob && IsGrounded && HorizontalSpeed > 0.2f;
            _bobBlend = Mathf.MoveTowards(_bobBlend, wantsBob ? 1f : 0f, dt * 7.5f);

            float bobY = 0f;
            float bobX = 0f;

            if (_bobBlend > 0.001f)
            {
                float freq = _isCrouching ? crouchBobFrequency : (_isSprinting ? runBobFrequency : walkBobFrequency);
                float amp = _isCrouching ? crouchBobAmplitude : (_isSprinting ? runBobAmplitude : walkBobAmplitude);
                float speedScale = Mathf.Clamp01(HorizontalSpeed / (_isCrouching ? crouchSpeed : (_isSprinting ? runSpeed : walkSpeed)));

                _bobTimer += dt * freq * Mathf.Max(0.25f, speedScale);
                float effectiveAmp = amp * speedScale * _bobBlend;
                bobY = Mathf.Sin(_bobTimer) * effectiveAmp;
                bobX = Mathf.Cos(_bobTimer * 0.5f) * effectiveAmp * 0.55f;
            }

            Vector3 climbPosOffset = ledgeClimb != null ? ledgeClimb.CameraLocalPosOffset : Vector3.zero;
            Vector3 climbEulerOffset = ledgeClimb != null ? ledgeClimb.CameraEulerOffset : Vector3.zero;

            Vector3 pivotLocal = cameraPivot.localPosition;
            pivotLocal.x = Mathf.Lerp(pivotLocal.x, bobX, dt * 12f) + climbPosOffset.x;
            pivotLocal.y = _currentEyeHeight + bobY + _landingDipOffset + climbPosOffset.y;
            pivotLocal.z = eyeForwardOffset + climbPosOffset.z;
            cameraPivot.localPosition = pivotLocal;
            cameraPivot.localRotation = Quaternion.Euler(_pitch + climbEulerOffset.x, climbEulerOffset.y, climbEulerOffset.z);

            if (playerCamera != null)
            {
                float targetFov = (_isSprinting && HorizontalSpeed > walkSpeed + 0.4f) ? sprintFov : baseFov;
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, dt * fovLerpSpeed);
            }
        }

        private void UpdateAnimator()
        {
            if (characterAnimator == null) return;

            float speed = HorizontalSpeed;
            float targetAnimSpeed;

            if (speed < 0.08f)
            {
                targetAnimSpeed = 0f;
            }
            else if (_isCrouching)
            {
                targetAnimSpeed = Mathf.Clamp01(speed / Mathf.Max(0.1f, crouchSpeed)) * 0.35f;
            }
            else if (speed <= walkSpeed + 0.15f)
            {
                targetAnimSpeed = Mathf.Clamp01(speed / Mathf.Max(0.1f, walkSpeed)) * 0.5f;
            }
            else
            {
                float runT = Mathf.InverseLerp(walkSpeed, runSpeed, speed);
                targetAnimSpeed = Mathf.Lerp(0.5f, 1.0f, runT);
            }

            _animSpeedParam = Mathf.Lerp(_animSpeedParam, targetAnimSpeed, Time.deltaTime * 10f);

            characterAnimator.SetFloat(HashSpeed, _animSpeedParam);
            characterAnimator.SetBool(HashIsCrouching, _isCrouching);
            characterAnimator.SetBool(HashIsGrounded, disableFallingAnimation ? true : _isGrounded);
            characterAnimator.SetFloat(HashVerticalVelocity, disableFallingAnimation ? 0f : _verticalVelocity);
        }

        private void UpdateFootstepAudio()
        {
            if (_footstepAudio == null) return;

            bool hasCustomClip = footstepClip != null;
            if (!hasCustomClip && !useBuiltInMaleFootstep) return;

            bool isMovingOnGround = IsGrounded && HorizontalSpeed > 0.30f;
            bool useLoopMode = hasCustomClip &&
                               (footstepPlaybackMode == FootstepPlaybackMode.LoopingTrack ||
                                (footstepPlaybackMode == FootstepPlaybackMode.Auto && footstepClip.length > 1.0f));

            if (useLoopMode)
            {
                if (_footstepAudio.clip != footstepClip)
                {
                    _footstepAudio.clip = footstepClip;
                }
                _footstepAudio.loop = true;

                if (isMovingOnGround)
                {
                    float targetVol = _isCrouching ? crouchFootstepVolume : (_isSprinting ? runFootstepVolume : walkFootstepVolume);
                    float targetPitch = _isCrouching ? 0.78f : (_isSprinting ? runLoopPitch : 1.0f);
                    if (!_footstepAudio.isPlaying)
                    {
                        _footstepAudio.volume = targetVol * 0.4f;
                        _footstepAudio.pitch = targetPitch;
                        _footstepAudio.Play();
                    }
                    _footstepAudio.volume = Mathf.MoveTowards(_footstepAudio.volume, targetVol, Time.deltaTime * 8.0f);
                    _footstepAudio.pitch = Mathf.Lerp(_footstepAudio.pitch, targetPitch, Time.deltaTime * 10.0f);
                }
                else if (_footstepAudio.isPlaying)
                {
                    _footstepAudio.volume = Mathf.MoveTowards(_footstepAudio.volume, 0f, Time.deltaTime * 12.0f);
                    if (_footstepAudio.volume <= 0.005f)
                    {
                        _footstepAudio.Pause();
                    }
                }
                return;
            }

            if (_footstepAudio.loop)
            {
                _footstepAudio.Stop();
                _footstepAudio.loop = false;
                _footstepAudio.clip = null;
            }

            if (!isMovingOnGround)
            {
                _wasMovingForSteps = false;
                _footstepTimer = 0.08f;
                return;
            }

            float baseInterval;
            if (_isCrouching)
            {
                baseInterval = Mathf.Max(0.22f, crouchStepInterval);
            }
            else
            {
                float speedT = Mathf.InverseLerp(walkSpeed * 0.85f, runSpeed, HorizontalSpeed);
                baseInterval = Mathf.Lerp(Mathf.Max(0.20f, walkStepInterval), Mathf.Max(0.16f, runStepInterval), speedT);
            }

            if (!_wasMovingForSteps)
            {
                _wasMovingForSteps = true;
                _footstepTimer = Mathf.Min(_footstepTimer, 0.08f);
            }

            _footstepTimer -= Time.deltaTime;
            if (_footstepTimer <= 0f)
            {
                float delta = baseInterval * stepTimingVariation;
                _footstepTimer = Mathf.Max(0.14f, baseInterval + Random.Range(-delta, delta));

                AudioClip clipToPlay = hasCustomClip
                    ? footstepClip
                    : PickNaturalSurfaceFootstepClip();

                if (clipToPlay != null)
                {
                    // Natural left/right gait alternation
                    float gaitOffset = _isLeftFootStep ? -0.025f : 0.025f;
                    _isLeftFootStep = !_isLeftFootStep;

                    float vol = _isCrouching ? crouchFootstepVolume : (_isSprinting ? runFootstepVolume : walkFootstepVolume);
                    float modePitchOffset = _isCrouching ? -0.05f : (_isSprinting ? 0.07f : 0f);
                    float jitter = Random.Range(-footstepPitchRandomness, footstepPitchRandomness);

                    _footstepAudio.volume = 1f;
                    _footstepAudio.pitch = Mathf.Clamp(footstepBasePitch + modePitchOffset + gaitOffset + jitter, 0.72f, 1.32f);
                    _footstepAudio.PlayOneShot(clipToPlay, vol);
                }
            }
        }

        private void StopFootstepAudioImmediate()
        {
            _wasMovingForSteps = false;
            _footstepTimer = 0.08f;
            if (_footstepAudio != null && _footstepAudio.isPlaying)
            {
                _footstepAudio.Stop();
            }
        }

        private void BuildNaturalFootstepBanks()
        {
            _dirtStepClips = new AudioClip[6];
            _dirtRunStepClips = new AudioClip[6];
            for (int i = 0; i < _dirtStepClips.Length; i++)
            {
                _dirtStepClips[i] = BuildNormalFootstepClip($"Footstep_NormalWalk_{i}", (uint)(1401 + i * 7919));
                _dirtRunStepClips[i] = BuildNormalFootstepClip($"Footstep_NormalRun_{i}", (uint)(5407 + i * 5381));
            }
        }

        private static void DestroyClipBank(ref AudioClip[] bank)
        {
            if (bank == null) return;
            for (int i = 0; i < bank.Length; i++)
            {
                if (bank[i] != null) Destroy(bank[i]);
            }
            bank = null;
        }

        private AudioClip PickNaturalSurfaceFootstepClip()
        {
            AudioClip[] bank = _isSprinting ? _dirtRunStepClips : _dirtStepClips;
            if (bank == null || bank.Length == 0) return null;
            int idx = Random.Range(0, bank.Length);
            if (bank.Length > 1 && idx == _lastStepClipIndex)
            {
                idx = (idx + 1 + Random.Range(0, bank.Length - 1)) % bank.Length;
            }
            _lastStepClipIndex = idx;
            return bank[idx];
        }

        private FootstepSurface DetectGroundSurface()
        {
            if (!TryProbeWalkableGroundBelow(0.75f, out RaycastHit hit) || hit.collider == null)
            {
                return FootstepSurface.Dirt;
            }

            if (hit.collider is TerrainCollider)
            {
                return FootstepSurface.Dirt;
            }

            string nameChain = hit.collider.gameObject.name.ToLowerInvariant();
            Transform p = hit.collider.transform.parent;
            int depth = 0;
            while (p != null && depth < 3)
            {
                nameChain += " " + p.name.ToLowerInvariant();
                p = p.parent;
                depth++;
            }

            Renderer rend = hit.collider.GetComponent<Renderer>() ?? hit.collider.GetComponentInParent<Renderer>();
            if (rend != null && rend.sharedMaterial != null)
            {
                nameChain += " " + rend.sharedMaterial.name.ToLowerInvariant();
            }

            if (nameChain.Contains("metal") || nameChain.Contains("steel") || nameChain.Contains("tower") ||
                nameChain.Contains("iron") || nameChain.Contains("grate") || nameChain.Contains("stair") ||
                nameChain.Contains("cage"))
            {
                return FootstepSurface.Metal;
            }

            if (nameChain.Contains("wood") || nameChain.Contains("plank") || nameChain.Contains("bridge") ||
                nameChain.Contains("cabin") || nameChain.Contains("crate") || nameChain.Contains("deck") ||
                nameChain.Contains("dock") || nameChain.Contains("floor"))
            {
                return FootstepSurface.Wood;
            }

            if (nameChain.Contains("stone") || nameChain.Contains("rock") || nameChain.Contains("temple") ||
                nameChain.Contains("shrine") || nameChain.Contains("pagoda") || nameChain.Contains("brick") ||
                nameChain.Contains("ruin") || nameChain.Contains("pillar") || nameChain.Contains("concrete"))
            {
                return FootstepSurface.Stone;
            }

            return FootstepSurface.Dirt;
        }

        private static uint NextRng(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        private static float NextWhite(ref uint state)
        {
            return (NextRng(ref state) / 2147483647.5f) - 1f;
        }

        private static float NextUnit(ref uint state)
        {
            return NextRng(ref state) / 4294967295f;
        }

        private static float[] ApplyBiquadLowPass(float[] input, float cutoffHz, float q, int sr)
        {
            float w0 = 2f * Mathf.PI * cutoffHz / sr;
            float cosW = Mathf.Cos(w0);
            float alpha = Mathf.Sin(w0) / (2f * q);
            float a0 = 1f + alpha;
            float b0 = ((1f - cosW) * 0.5f) / a0;
            float b1 = (1f - cosW) / a0;
            float b2 = b0;
            float a1 = (-2f * cosW) / a0;
            float a2 = (1f - alpha) / a0;
            return RunBiquad(input, b0, b1, b2, a1, a2);
        }

        private static float[] ApplyBiquadHighPass(float[] input, float cutoffHz, float q, int sr)
        {
            float w0 = 2f * Mathf.PI * cutoffHz / sr;
            float cosW = Mathf.Cos(w0);
            float alpha = Mathf.Sin(w0) / (2f * q);
            float a0 = 1f + alpha;
            float b0 = ((1f + cosW) * 0.5f) / a0;
            float b1 = -(1f + cosW) / a0;
            float b2 = b0;
            float a1 = (-2f * cosW) / a0;
            float a2 = (1f - alpha) / a0;
            return RunBiquad(input, b0, b1, b2, a1, a2);
        }

        private static float[] ApplyBiquadBandPass(float[] input, float centerHz, float q, int sr)
        {
            float w0 = 2f * Mathf.PI * centerHz / sr;
            float alpha = Mathf.Sin(w0) / (2f * q);
            float a0 = 1f + alpha;
            float b0 = alpha / a0;
            float b2 = -alpha / a0;
            float a1 = (-2f * Mathf.Cos(w0)) / a0;
            float a2 = (1f - alpha) / a0;
            return RunBiquad(input, b0, 0f, b2, a1, a2);
        }

        private static float[] RunBiquad(float[] input, float b0, float b1, float b2, float a1, float a2)
        {
            int n = input.Length;
            float[] output = new float[n];
            float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float x0 = input[i];
                float y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x0;
                y2 = y1; y1 = y0;
                output[i] = y0;
            }
            return output;
        }

        private static float SoftTanh(float x)
        {
            float e2 = Mathf.Exp(2f * Mathf.Clamp(x, -6f, 6f));
            return (e2 - 1f) / (e2 + 1f);
        }

        private static AudioClip BuildNormalFootstepClip(string clipName, uint seed)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.115f);
            uint rng = seed == 0 ? 0x12345678u : seed;

            float[] rawHeel = new float[n];
            float[] rawSole = new float[n];
            float[] rawStep = new float[n];

            float tHeel = 0.008f + NextUnit(ref rng) * 0.003f;
            float tBall = 0.042f + NextUnit(ref rng) * 0.008f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float dh = (t - tHeel) / 0.005f;
                float eH = t < tHeel ? Mathf.Exp(-(dh * dh)) : Mathf.Exp(-(t - tHeel) / 0.015f);
                float db = (t - tBall) / 0.008f;
                float eB = 0.55f * (t < tBall ? Mathf.Exp(-(db * db)) : Mathf.Exp(-(t - tBall) / 0.018f));

                rawHeel[i] = NextWhite(ref rng) * (eH + eB * 0.7f);
                rawSole[i] = NextWhite(ref rng) * (eH * 0.9f + eB);
                rawStep[i] = NextWhite(ref rng) * (eH * 0.5f + eB * 0.8f);
            }

            float[] lowBody = ApplyBiquadLowPass(rawHeel, 175f + NextUnit(ref rng) * 25f, 0.72f, sr);
            float[] midSole = ApplyBiquadBandPass(rawSole, 380f + NextUnit(ref rng) * 90f, 1.1f, sr);
            float[] softGrit = ApplyBiquadBandPass(rawStep, 1050f + NextUnit(ref rng) * 250f, 1.0f, sr);

            float[] mixed = new float[n];
            for (int i = 0; i < n; i++)
            {
                float att = Mathf.Clamp01(i / (sr * 0.0025f));
                float rel = Mathf.Clamp01((n - 1 - i) / (sr * 0.014f));
                mixed[i] = (lowBody[i] * 1.65f + midSole[i] * 1.15f + softGrit[i] * 0.35f) * att * rel;
            }

            float[] smooth = ApplyBiquadLowPass(mixed, 1900f, 0.707f, sr);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                data[i] = Mathf.Clamp(SoftTanh(smooth[i] * 1.25f) * 0.72f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildWoodFootstepClip(string clipName, uint seed)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.19f);
            uint rng = seed == 0 ? 0x2468ACE1u : seed;

            float[] rawLow = new float[n];
            float[] rawKnock = new float[n];
            float[] rawScuff = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float dh = (t - 0.008f) / 0.008f;
                float eHit = t < 0.008f ? Mathf.Exp(-(dh * dh)) : Mathf.Exp(-(t - 0.008f) / 0.022f);
                float dt2 = (t - 0.052f) / 0.014f;
                float eToe = 0.45f * Mathf.Exp(-(dt2 * dt2));
                float ds = (t - 0.035f) / 0.032f;

                rawLow[i] = NextWhite(ref rng) * (eHit + eToe);
                rawKnock[i] = NextWhite(ref rng) * (eHit * 1.2f + eToe * 0.6f);
                rawScuff[i] = NextWhite(ref rng) * Mathf.Exp(-(ds * ds));
            }

            float[] lowF = ApplyBiquadBandPass(rawLow, 135f + NextUnit(ref rng) * 25f, 2.2f, sr);
            float[] bodyF = ApplyBiquadBandPass(rawKnock, 340f + NextUnit(ref rng) * 80f, 3.0f, sr);
            float[] scuffF = ApplyBiquadBandPass(rawScuff, 1600f + NextUnit(ref rng) * 400f, 1.0f, sr);

            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float att = Mathf.Clamp01(i / (sr * 0.002f));
                float rel = Mathf.Clamp01((n - 1 - i) / (sr * 0.012f));
                float s = (lowF[i] * 2.4f + bodyF[i] * 1.15f + scuffF[i] * 0.28f) * att * rel;
                data[i] = Mathf.Clamp(SoftTanh(s * 1.3f) * 0.82f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildStoneFootstepClip(string clipName, uint seed)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.16f);
            uint rng = seed == 0 ? 0x3579BDF1u : seed;

            float[] rawTap = new float[n];
            float[] rawGrit = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float d1 = (t - 0.006f) / 0.006f;
                float e1 = t < 0.006f ? Mathf.Exp(-(d1 * d1)) : Mathf.Exp(-(t - 0.006f) / 0.015f);
                float d2 = (t - 0.048f) / 0.012f;
                float e2 = 0.55f * Mathf.Exp(-(d2 * d2));

                rawTap[i] = NextWhite(ref rng) * (e1 + e2);
                rawGrit[i] = NextWhite(ref rng) * (e1 * 0.7f + e2 * 0.9f);
            }

            float[] lowF = ApplyBiquadLowPass(rawTap, 260f, 0.8f, sr);
            float[] tapF = ApplyBiquadBandPass(rawTap, 980f + NextUnit(ref rng) * 260f, 1.8f, sr);
            float[] gritF = ApplyBiquadBandPass(rawGrit, 2900f + NextUnit(ref rng) * 600f, 1.1f, sr);

            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float att = Mathf.Clamp01(i / (sr * 0.002f));
                float rel = Mathf.Clamp01((n - 1 - i) / (sr * 0.010f));
                float s = (lowF[i] * 1.5f + tapF[i] * 0.95f + gritF[i] * 0.42f) * att * rel;
                data[i] = Mathf.Clamp(SoftTanh(s * 1.3f) * 0.80f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMetalFootstepClip(string clipName, uint seed)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.18f);
            uint rng = seed == 0 ? 0x468ACE13u : seed;

            float[] rawHit = new float[n];
            float[] rawRing = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float d1 = (t - 0.005f) / 0.005f;
                float e1 = t < 0.005f ? Mathf.Exp(-(d1 * d1)) : Mathf.Exp(-(t - 0.005f) / 0.016f);
                float d2 = (t - 0.048f) / 0.012f;
                float e2 = 0.40f * Mathf.Exp(-(d2 * d2));

                rawHit[i] = NextWhite(ref rng) * (e1 + e2);
                rawRing[i] = NextWhite(ref rng) * (e1 * 0.9f + e2 * 0.4f);
            }

            float[] lowF = ApplyBiquadLowPass(rawHit, 220f, 0.8f, sr);
            float[] ring1 = ApplyBiquadBandPass(rawRing, 620f + NextUnit(ref rng) * 90f, 5.5f, sr);
            float[] ring2 = ApplyBiquadBandPass(rawRing, 1380f + NextUnit(ref rng) * 180f, 6.0f, sr);

            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float att = Mathf.Clamp01(i / (sr * 0.002f));
                float rel = Mathf.Clamp01((n - 1 - i) / (sr * 0.014f));
                float s = (lowF[i] * 1.9f + ring1[i] * 0.95f + ring2[i] * 0.45f) * att * rel;
                data[i] = Mathf.Clamp(SoftTanh(s * 1.25f) * 0.80f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
