using UnityEngine;

namespace LastSignal.Player
{
    [DefaultExecutionOrder(-5)]
    public class FirstPersonLedgeClimb : MonoBehaviour
    {
        [Header("Enable Ledge Climb")]
        public bool enableLedgeClimb = false;

        [Header("References")]
        public FirstPersonController controller;
        public FirstPersonHandsView handsView;
        public Animator characterAnimator;

        [Header("Ledge Detection")]
        public LayerMask climbableMask = ~0;
        public float wallCheckDistance = 0.92f;
        public float minGroundedClimbHeight = 0.85f;
        public float minAirborneClimbHeight = 0.45f;
        public float maxClimbHeight = 2.45f;
        [Range(0.5f, 0.98f)] public float minTopNormalY = 0.72f;
        public float handDepthOnLedge = 0.11f;
        public float handHalfSpacing = 0.22f;

        [Header("Climb Timing & Feel")]
        public float shortClimbDuration = 0.72f;
        public float tallClimbDuration = 0.96f;
        public float climbCooldown = 0.22f;
        public float effortPitchDipDeg = 11f;
        public float effortRollDeg = 3.8f;
        public float grabImpactJolt = 0.032f;

        [Header("Hand Grip Pose")]
        public float ledgeGripFingerCurlDeg = 24f;

        public bool IsClimbing => enableLedgeClimb && _isClimbing;
        public bool CanClimbNow => enableLedgeClimb && !_isClimbing && _hasValidCandidate;
        public float ClimbProgress => _climbProgress;
        public Vector3 CameraEulerOffset => _cameraEulerOffset;
        public Vector3 CameraLocalPosOffset => _cameraLocalPosOffset;

        private struct LedgeCandidate
        {
            public Vector3 wallPoint;
            public Vector3 wallInward;
            public Vector3 ledgeRight;
            public float ledgeTopY;
            public float relativeHeight;
            public Vector3 leftHandGrabPos;
            public Vector3 rightHandGrabPos;
            public Vector3 standPos;
        }

        private CharacterController _cc;
        private bool _hasValidCandidate;
        private LedgeCandidate _candidate;

        private bool _isClimbing;
        private float _climbTimer;
        private float _climbDuration;
        private float _climbProgress;
        private float _cooldownTimer;

        private LedgeCandidate _activeLedge;
        private Vector3 _startPos;
        private Quaternion _startRot;
        private Quaternion _targetRot;
        private Vector3 _hangPos;
        private Vector3 _apexPos;
        private Vector3 _standPos;
        private Vector3 _leftReachStartPos;
        private Vector3 _rightReachStartPos;
        private bool _wasCrouchingBeforeClimb;

        private Vector3 _cameraEulerOffset;
        private Vector3 _cameraLocalPosOffset;

        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashVerticalVelocity = Animator.StringToHash("VerticalVelocity");

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (controller == null) controller = GetComponent<FirstPersonController>();
            if (handsView == null) handsView = GetComponent<FirstPersonHandsView>();
            if (characterAnimator == null) characterAnimator = GetComponentInChildren<Animator>();
        }

        private void Update()
        {
            if (!enableLedgeClimb)
            {
                if (_isClimbing) FinishClimb();
                _hasValidCandidate = false;
                _cameraEulerOffset = Vector3.zero;
                _cameraLocalPosOffset = Vector3.zero;
                return;
            }

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.deltaTime;
            }

            if (_isClimbing)
            {
                UpdateActiveClimb();
            }
            else
            {
                _cameraEulerOffset = Vector3.Lerp(_cameraEulerOffset, Vector3.zero, Time.deltaTime * 12f);
                _cameraLocalPosOffset = Vector3.Lerp(_cameraLocalPosOffset, Vector3.zero, Time.deltaTime * 12f);
                _hasValidCandidate = (_cooldownTimer <= 0f) && TryDetectLedge(out _candidate);
            }
        }

        public bool TryStartClimb()
        {
            if (!enableLedgeClimb || _isClimbing || _cooldownTimer > 0f) return false;

            if (!TryDetectLedge(out LedgeCandidate ledge))
            {
                return false;
            }

            BeginClimb(ledge);
            return true;
        }

        private void BeginClimb(LedgeCandidate ledge)
        {
            _activeLedge = ledge;
            _isClimbing = true;
            _hasValidCandidate = false;
            _climbTimer = 0f;
            _climbProgress = 0f;

            float heightT = Mathf.InverseLerp(minGroundedClimbHeight, maxClimbHeight, ledge.relativeHeight);
            _climbDuration = Mathf.Lerp(shortClimbDuration, tallClimbDuration, heightT);

            _startPos = transform.position;
            _startRot = transform.rotation;

            Vector3 currentFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 blendedFwd = Vector3.Slerp(currentFwd, ledge.wallInward, 0.72f).normalized;
            _targetRot = Quaternion.LookRotation(blendedFwd, Vector3.up);

            float radius = _cc != null ? _cc.radius : 0.32f;
            Vector3 wallFaceXZ = new Vector3(ledge.wallPoint.x, 0f, ledge.wallPoint.z);

            float hangY = Mathf.Max(_startPos.y, ledge.ledgeTopY - 1.38f);
            Vector3 hangXZ = wallFaceXZ - ledge.wallInward * (radius + 0.14f);
            _hangPos = new Vector3(hangXZ.x, hangY, hangXZ.z);

            float mantleY = Mathf.Max(hangY + 0.25f, ledge.ledgeTopY - 0.48f);
            Vector3 apexXZ = wallFaceXZ + ledge.wallInward * 0.06f;
            _apexPos = new Vector3(apexXZ.x, mantleY, apexXZ.z);

            // Final grounded stand point cleanly on top of the ledge
            _standPos = ledge.standPos;

            Transform lHand = characterAnimator != null && characterAnimator.isHuman
                ? characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            Transform rHand = characterAnimator != null && characterAnimator.isHuman
                ? characterAnimator.GetBoneTransform(HumanBodyBones.RightHand) : null;

            _leftReachStartPos = lHand != null
                ? lHand.position
                : _startPos + Vector3.up * 1.15f - ledge.ledgeRight * 0.25f + ledge.wallInward * 0.2f;
            _rightReachStartPos = rHand != null
                ? rHand.position
                : _startPos + Vector3.up * 1.15f + ledge.ledgeRight * 0.25f + ledge.wallInward * 0.2f;

            _wasCrouchingBeforeClimb = controller != null && controller.IsCrouching;

            if (_cc != null)
            {
                _cc.enabled = false;
            }
        }

        private void UpdateActiveClimb()
        {
            _climbTimer += Time.deltaTime;
            float t = Mathf.Clamp01(_climbTimer / Mathf.Max(0.2f, _climbDuration));
            _climbProgress = t;

            // Phase boundaries:
            const float p1End = 0.28f;
            const float p2End = 0.66f;

            Vector3 newBodyPos;
            if (t < p1End)
            {
                float u = SmoothOutCubic(t / p1End);
                newBodyPos = Vector3.Lerp(_startPos, _hangPos, u);
            }
            else if (t < p2End)
            {
                float rawU = (t - p1End) / (p2End - p1End);
                float u = SmoothStep(rawU);
                float horizU = SmoothStep(Mathf.Clamp01((rawU - 0.35f) / 0.65f));
                Vector3 xz = Vector3.Lerp(_hangPos, _apexPos, horizU);
                float y = Mathf.Lerp(_hangPos.y, _apexPos.y, u);
                newBodyPos = new Vector3(xz.x, y, xz.z);
            }
            else
            {
                float rawU = (t - p2End) / (1f - p2End);
                float u = SmoothStep(rawU);
                newBodyPos = Vector3.Lerp(_apexPos, _standPos, u);
            }

            transform.position = newBodyPos;
            transform.rotation = Quaternion.Slerp(_startRot, _targetRot, SmoothOutCubic(Mathf.Clamp01(t / 0.35f)));

            UpdateClimbCameraFeel(t, p1End, p2End);

            UpdateClimbHandsIK(t, p1End, p2End);

            UpdateClimbAnimator(t, p1End, p2End);

            if (t >= 1f)
            {
                FinishClimb();
            }
        }

        private void UpdateClimbCameraFeel(float t, float p1End, float p2End)
        {
            float pitchDip = 0f;
            float roll = 0f;
            float joltY = 0f;

            if (t < p1End)
            {
                float u = t / p1End;
                pitchDip = -4.5f * Mathf.Sin(u * Mathf.PI);
                float contactPulse = Mathf.Exp(-Mathf.Pow((u - 0.88f) / 0.14f, 2f));
                joltY = -grabImpactJolt * contactPulse;
                roll = -1.2f * u;
            }
            else if (t < p2End)
            {
                float u = (t - p1End) / (p2End - p1End);
                pitchDip = effortPitchDipDeg * Mathf.Sin(u * Mathf.PI);
                roll = Mathf.Lerp(-effortRollDeg, effortRollDeg * 0.75f, SmoothStep(u));
                // Subtle physical heave pulse
                joltY = Mathf.Sin(u * Mathf.PI * 2f) * 0.015f;
            }
            else
            {
                float u = (t - p2End) / (1f - p2End);
                float fade = 1f - SmoothStep(u);
                pitchDip = 3.5f * fade;
                roll = (effortRollDeg * 0.75f) * fade;
                // Grounded foot-plant settle at the very end
                float settle = Mathf.Sin(u * Mathf.PI);
                joltY = -0.025f * settle;
            }

            _cameraEulerOffset = new Vector3(pitchDip, 0f, roll);
            _cameraLocalPosOffset = new Vector3(0f, joltY, 0f);
        }

        private void UpdateClimbHandsIK(float t, float p1End, float p2End)
        {
            if (handsView == null) return;

            Vector3 inward = _activeLedge.wallInward;
            Vector3 right = _activeLedge.ledgeRight;

            float rightReachT = SmoothOutCubic(Mathf.Clamp01(t / (p1End * 0.84f)));
            float leftReachT = SmoothOutCubic(Mathf.Clamp01((t - 0.035f) / (p1End * 0.86f)));

            Vector3 leftGrab = _activeLedge.leftHandGrabPos;
            Vector3 rightGrab = _activeLedge.rightHandGrabPos;

            Vector3 leftPos = Vector3.Lerp(_leftReachStartPos, leftGrab, leftReachT)
                            + Vector3.up * (Mathf.Sin(leftReachT * Mathf.PI) * 0.08f)
                            - inward * (Mathf.Sin(leftReachT * Mathf.PI) * 0.05f);

            Vector3 rightPos = Vector3.Lerp(_rightReachStartPos, rightGrab, rightReachT)
                             + Vector3.up * (Mathf.Sin(rightReachT * Mathf.PI) * 0.08f)
                             - inward * (Mathf.Sin(rightReachT * Mathf.PI) * 0.05f);

            float ikWeight;
            float fingerCurl = ledgeGripFingerCurlDeg;

            if (t < p1End)
            {
                ikWeight = SmoothOutCubic(Mathf.Clamp01(t / 0.14f));
                fingerCurl = Mathf.Lerp(6f, ledgeGripFingerCurlDeg, rightReachT);
            }
            else if (t < p2End)
            {
                ikWeight = 1f;
                leftPos = leftGrab;
                rightPos = rightGrab;
                fingerCurl = ledgeGripFingerCurlDeg + 4f * Mathf.Sin(((t - p1End) / (p2End - p1End)) * Mathf.PI);
            }
            else
            {
                float u = (t - p2End) / (1f - p2End);
                float releaseT = Mathf.Clamp01((u - 0.25f) / 0.75f);
                ikWeight = 1f - SmoothStep(releaseT);
                Vector3 pushLift = Vector3.up * (releaseT * 0.08f) - inward * (releaseT * 0.04f);
                leftPos = leftGrab + pushLift;
                rightPos = rightGrab + pushLift;
                fingerCurl = Mathf.Lerp(ledgeGripFingerCurlDeg, 4f, releaseT);
            }

            Vector3 leftFwd = (inward + right * 0.16f).normalized;
            Vector3 rightFwd = (inward - right * 0.16f).normalized;
            Vector3 leftUp = (Vector3.up - right * 0.14f).normalized;
            Vector3 rightUp = (Vector3.up + right * 0.14f).normalized;

            float pullOverT = Mathf.Clamp01((t - p1End) / (1f - p1End));
            Vector3 leftElbowHint = leftPos
                - right * Mathf.Lerp(0.28f, 0.42f, pullOverT)
                - Vector3.up * Mathf.Lerp(0.42f, 0.18f, pullOverT)
                - inward * Mathf.Lerp(0.22f, 0.36f, pullOverT);

            Vector3 rightElbowHint = rightPos
                + right * Mathf.Lerp(0.28f, 0.42f, pullOverT)
                - Vector3.up * Mathf.Lerp(0.42f, 0.18f, pullOverT)
                - inward * Mathf.Lerp(0.22f, 0.36f, pullOverT);

            handsView.SetWorldHandTargets(
                ikWeight,
                leftPos, leftFwd, leftUp, leftElbowHint,
                rightPos, rightFwd, rightUp, rightElbowHint,
                fingerCurl
            );
        }

        private void UpdateClimbAnimator(float t, float p1End, float p2End)
        {
            if (characterAnimator == null) return;

            bool tuckKnees = t >= p1End && t <= 0.86f;
            characterAnimator.SetBool(HashIsGrounded, t > 0.86f);
            characterAnimator.SetBool(HashIsCrouching, tuckKnees);
            characterAnimator.SetFloat(HashSpeed, t > p2End ? 0.3f : 0f);
            characterAnimator.SetFloat(HashVerticalVelocity, t < p2End ? 2.5f : 0f);
        }

        private void FinishClimb()
        {
            _isClimbing = false;
            _climbProgress = 0f;
            _cooldownTimer = climbCooldown;

            transform.position = _standPos;

            if (_cc != null)
            {
                _cc.enabled = true;
            }

            if (handsView != null)
            {
                handsView.ClearWorldHandTargets();
            }

            if (controller != null)
            {
                controller.NotifyClimbFinished(_wasCrouchingBeforeClimb);
            }
        }

        private bool TryDetectLedge(out LedgeCandidate result)
        {
            result = default;
            if (_cc == null) return false;

            Vector3 originFeet = transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.001f) return false;
            fwd.Normalize();

            bool isGrounded = controller == null || controller.IsGrounded;
            float minH = isGrounded ? minGroundedClimbHeight : minAirborneClimbHeight;

            float[] probeHeights = { 1.35f, 0.90f, 1.75f, 0.55f };
            bool foundWall = false;
            RaycastHit bestWallHit = default;
            float bestWallDist = float.MaxValue;

            for (int i = 0; i < probeHeights.Length; i++)
            {
                Vector3 rayOrigin = originFeet + Vector3.up * probeHeights[i];
                if (RaycastIgnoringSelf(rayOrigin, fwd, wallCheckDistance, out RaycastHit hit))
                {
                    if (Mathf.Abs(hit.normal.y) < 0.48f && hit.distance < bestWallDist)
                    {
                        Vector3 candidateInward = Vector3.ProjectOnPlane(-hit.normal, Vector3.up);
                        if (candidateInward.sqrMagnitude > 0.01f && Vector3.Dot(fwd, candidateInward.normalized) > 0.45f)
                        {
                            bestWallHit = hit;
                            bestWallDist = hit.distance;
                            foundWall = true;
                        }
                    }
                }
            }

            if (!foundWall) return false;

            if (bestWallHit.collider != null &&
                (bestWallHit.collider.GetComponentInParent<LastSignal.World.StoryBarrierWall>() != null ||
                 bestWallHit.collider.GetComponentInParent<LastSignal.World.StoryBarrierBlock>() != null))
            {
                return false;
            }

            Vector3 wallInward = Vector3.ProjectOnPlane(-bestWallHit.normal, Vector3.up).normalized;
            Vector3 ledgeRight = Vector3.Cross(Vector3.up, wallInward).normalized;

            Vector3 topProbeXZ = new Vector3(bestWallHit.point.x, 0f, bestWallHit.point.z) + wallInward * 0.22f;
            float probeTopY = originFeet.y + maxClimbHeight + 0.35f;
            float probeDownDist = (maxClimbHeight - minH) + 0.55f;

            if (!RaycastIgnoringSelf(new Vector3(topProbeXZ.x, probeTopY, topProbeXZ.z), Vector3.down, probeDownDist, out RaycastHit topHit))
            {
                return false;
            }

            if (topHit.distance < 0.05f || topHit.normal.y < minTopNormalY)
            {
                return false;
            }
            if (topHit.collider != null &&
                (topHit.collider.GetComponentInParent<LastSignal.World.StoryBarrierWall>() != null ||
                 topHit.collider.GetComponentInParent<LastSignal.World.StoryBarrierBlock>() != null))
            {
                return false;
            }

            float relativeHeight = topHit.point.y - originFeet.y;
            if (relativeHeight < minH || relativeHeight > maxClimbHeight)
            {
                return false;
            }

            float playerTopY = originFeet.y + _cc.height;
            float overheadNeeded = Mathf.Max(0.15f, (topHit.point.y + 0.45f) - playerTopY);
            if (SphereCastIgnoringSelf(originFeet + Vector3.up * (_cc.height - _cc.radius), _cc.radius * 0.72f, Vector3.up, overheadNeeded))
            {
                return false;
            }

            float standHeight = controller != null ? controller.standingHeight : 1.82f;
            float checkRadius = Mathf.Max(0.18f, _cc.radius * 0.90f);
            Vector3 standPos = new Vector3(bestWallHit.point.x, topHit.point.y + 0.02f, bestWallHit.point.z)
                             + wallInward * (_cc.radius + 0.24f);

            // Confirm solid floor beneath standPos as well
            if (RaycastIgnoringSelf(standPos + Vector3.up * 0.45f, Vector3.down, 0.75f, out RaycastHit standFloorHit))
            {
                standPos.y = standFloorHit.point.y + 0.02f;
            }

            Vector3 capBottom = standPos + Vector3.up * (checkRadius + 0.05f);
            Vector3 capTop = standPos + Vector3.up * Mathf.Max(checkRadius + 0.15f, standHeight - checkRadius);

            if (OverlapCapsuleIgnoringSelf(capBottom, capTop, checkRadius))
            {
                return false;
            }

            Vector3 lipCenter = new Vector3(bestWallHit.point.x, topHit.point.y, bestWallHit.point.z) + wallInward * handDepthOnLedge;
            Vector3 leftProbe = lipCenter - ledgeRight * handHalfSpacing;
            Vector3 rightProbe = lipCenter + ledgeRight * handHalfSpacing;

            Vector3 leftGrab = SampleHandSurfacePoint(leftProbe, topHit.point.y);
            Vector3 rightGrab = SampleHandSurfacePoint(rightProbe, topHit.point.y);

            result = new LedgeCandidate
            {
                wallPoint = bestWallHit.point,
                wallInward = wallInward,
                ledgeRight = ledgeRight,
                ledgeTopY = topHit.point.y,
                relativeHeight = relativeHeight,
                leftHandGrabPos = leftGrab,
                rightHandGrabPos = rightGrab,
                standPos = standPos
            };

            return true;
        }

        private Vector3 SampleHandSurfacePoint(Vector3 approxLipPos, float fallbackY)
        {
            Vector3 start = new Vector3(approxLipPos.x, fallbackY + 0.35f, approxLipPos.z);
            if (RaycastIgnoringSelf(start, Vector3.down, 0.65f, out RaycastHit hit) && hit.normal.y >= 0.5f)
            {
                return hit.point + Vector3.up * 0.028f;
            }
            return new Vector3(approxLipPos.x, fallbackY + 0.028f, approxLipPos.z);
        }

        private bool RaycastIgnoringSelf(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit closestHit)
        {
            closestHit = default;
            var hits = Physics.RaycastAll(origin, dir, maxDist, climbableMask, QueryTriggerInteraction.Ignore);
            float minDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (hits[i].distance < minDist)
                {
                    minDist = hits[i].distance;
                    closestHit = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool SphereCastIgnoringSelf(Vector3 origin, float radius, Vector3 dir, float maxDist)
        {
            var hits = Physics.SphereCastAll(origin, radius, dir, maxDist, climbableMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (ht != transform && !ht.IsChildOf(transform)) return true;
            }
            return false;
        }

        private bool OverlapCapsuleIgnoringSelf(Vector3 point0, Vector3 point1, float radius)
        {
            var cols = Physics.OverlapCapsule(point0, point1, radius, climbableMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < cols.Length; i++)
            {
                Transform ct = cols[i].transform;
                if (ct != transform && !ct.IsChildOf(transform)) return true;
            }
            return false;
        }

        private static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float SmoothOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }
    }
}
