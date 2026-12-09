using LastSignal.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    [DefaultExecutionOrder(15)]
    public class FirstPersonAxeController : MonoBehaviour
    {
        [Header("References")]
        public FirstPersonController controller;
        public FirstPersonHandsView handsView;
        public FirstPersonLedgeClimb ledgeClimb;
        public FirstPersonBodyView bodyView;
        public Camera playerCamera;

        [Header("Equipped Axe Visual")]
        public GameObject axeRoot;
        public Transform axeSwingPivot;
        public Transform rightHandGrip;
        public Transform leftHandGrip;

        [Header("State")]
        public bool hasAxe = false;
        public bool axeEquipped = false;
        public int firewoodCount = 0;
        public int maxFirewoodCarry = 10;
        public int rabbitMeatCount = 0;
        public int maxRabbitMeatCarry = 6;

        [Header("Right Wrist Poses (Camera Local Space - Matches Sons of the Forest Right-Side Grip!)")]
        public Vector3 idleLocalPos = new Vector3(0.24f, -0.17f, 0.39f);
        public Vector3 idleLocalEuler = new Vector3(7.2f, -35.6f, -25.1f);
        public Vector3 sprintLocalPos = new Vector3(0.16f, -0.24f, 0.34f);
        public Vector3 sprintLocalEuler = new Vector3(22f, -46f, -14f);

        [Header("Chop / Hit Animation Pose (Camera Local Space)")]
        public Vector3 windUpPos = new Vector3(0.36f, 0.01f, 0.26f);
        public Vector3 windUpEuler = new Vector3(-38f, -26f, -34f);
        public Vector3 strikePos = new Vector3(-0.06f, -0.22f, 0.50f);
        public Vector3 strikeEuler = new Vector3(58f, 14f, 16f);
        public float swingDuration = 0.60f;
        [Range(0.2f, 0.7f)] public float impactNormalizedTime = 0.46f;
        public float chopRange = 3.0f;
        public float chopRadius = 0.32f;
        public LayerMask chopMask = ~0;

        [Header("Closed-Fist Right-Hand Grip")]
        public bool useRealHandsOnAxe = true;
        public float gripFingerCurlDeg = 52f;
        public float gripThumbCurlDeg = 26f;

        [Header("Motion & Hit-Stop")]
        public float walkBobSpeed = 7.8f;
        public float walkBobAmount = 0.011f;
        public float breathSpeed = 1.6f;
        public float breathAmount = 0.004f;
        public float impactHitStopSeconds = 0.045f;

        [Header("Axe Hitting Tree Sound")]
        public AudioClip axeTreeHitSoundClip;
        [Range(0f, 1.5f)] public float axeTreeHitVolume = 0.95f;

        [Header("Tree Falling Sound (Drag Your Falling Tree Clip Here - Works On Every Tree!)")]
        public AudioClip treeFallSoundClip;
        [Range(0f, 1.5f)] public float treeFallSoundVolume = 1.0f;
        public AudioClip treeGroundImpactClip;

        public bool IsSwinging => _isSwinging;
        public bool IsAxeHeldInFirstPerson =>
            hasAxe && axeEquipped &&
            (ledgeClimb == null || !ledgeClimb.IsClimbing) &&
            (bodyView == null || !bodyView.IsThirdPersonPreview);
        public ChoppableTree AimedTree => _aimedTree;
        public HuntableRabbit AimedRabbit => _aimedRabbit;
        public bool CanCarryMoreFirewood => firewoodCount < maxFirewoodCarry;
        public bool CanCarryMoreRabbitMeat => rabbitMeatCount < maxRabbitMeatCarry;
        public string LastLogToastMessage => _logToastTimer > 0f ? _logToastMessage : string.Empty;
        public float LastLogToastAlpha => Mathf.Clamp01(_logToastTimer / 0.5f);

        public string ChopPromptText
        {
            get
            {
                if (!axeEquipped) return string.Empty;
                if (_aimedRabbit != null && !_aimedRabbit.IsDead)
                {
                    return "HUNT RABBIT";
                }
                if (_aimedTree != null && !_aimedTree.IsFelled)
                {
                    return $"CHOP TREE  ({_aimedTree.CurrentHits}/{_aimedTree.hitsRequired})";
                }
                if (_aimedTerrainTreeSlot >= 0)
                {
                    int req = TerrainTreeChopper.Instance != null ? TerrainTreeChopper.Instance.hitsPerTree : 4;
                    return $"CHOP TREE  (0/{req})";
                }
                return string.Empty;
            }
        }

        private bool _isSwinging;
        private float _swingTime;
        private bool _impactFired;
        private float _hitStopTimer;
        private float _bobPhase;
        private float _sprintBlend;
        private float _equipPopBlend;
        private Vector2 _lookLag;
        private Vector3 _cameraKickEuler;
        private Vector3 _cameraKickVel;
        private Vector3 _curWristLocalPos;
        private Quaternion _curWristLocalRot = Quaternion.identity;
        private ChoppableTree _aimedTree;
        private HuntableRabbit _aimedRabbit;
        private int _aimedTerrainTreeSlot = -1;
        private AudioSource _audio;
        private AudioSource _treeHitAudio;
        private AudioClip _analyzedAxeHitClip;
        private float _resolvedAxeHitStartSec;
        private AudioClip _whooshClip;
        private AudioClip _woodHitClip;
        private string _logToastMessage = string.Empty;
        private float _logToastTimer;
        private float _scrollCooldown;

        public int ActiveSlot => (hasAxe && axeEquipped) ? 1 : 0;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<FirstPersonController>();
            if (handsView == null) handsView = GetComponent<FirstPersonHandsView>();
            if (ledgeClimb == null) ledgeClimb = GetComponent<FirstPersonLedgeClimb>();
            if (bodyView == null) bodyView = GetComponent<FirstPersonBodyView>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }

            _treeHitAudio = gameObject.AddComponent<AudioSource>();
            _treeHitAudio.spatialBlend = 0f;
            _treeHitAudio.playOnAwake = false;
            _treeHitAudio.loop = false;

            _whooshClip = BuildWhooshClip();
            _woodHitClip = BuildWoodChopClip();
            PrepareAxeTreeHitClip();

            SetAxeVisible(hasAxe && axeEquipped);
        }

        public void PickupAndEquipAxe()
        {
            hasAxe = true;
            axeEquipped = true;
            _equipPopBlend = 0f;
            SetAxeVisible(true);
        }

        public void EquipImmediatelyForFitting()
        {
            hasAxe = true;
            axeEquipped = true;
            _equipPopBlend = 1f;
            SetAxeVisible(true);
        }

        public bool TryAddFirewood(int amount = 1)
        {
            if (firewoodCount >= maxFirewoodCarry)
            {
                ShowLogToast($"CARRY LIMIT REACHED ({firewoodCount} / {maxFirewoodCarry} LOGS)");
                return false;
            }

            int added = Mathf.Min(amount, maxFirewoodCarry - firewoodCount);
            firewoodCount += added;
            ShowLogToast($"+{added} LOG COLLECTED  ({firewoodCount} / {maxFirewoodCarry})");
            return true;
        }

        public void AddFirewood(int amount = 1)
        {
            TryAddFirewood(amount);
        }

        public bool TryConsumeFirewood(int amount)
        {
            if (firewoodCount < amount) return false;
            firewoodCount -= amount;
            return true;
        }

        public bool TryAddRabbitMeat(int amount = 1)
        {
            if (rabbitMeatCount >= maxRabbitMeatCarry)
            {
                ShowLogToast($"MEAT BAG FULL ({rabbitMeatCount} / {maxRabbitMeatCarry})");
                return false;
            }

            int added = Mathf.Min(amount, maxRabbitMeatCarry - rabbitMeatCount);
            rabbitMeatCount += added;
            ShowLogToast($"+{added} RABBIT MEAT COLLECTED  ({rabbitMeatCount} / 3)");
            return true;
        }

        public bool TryConsumeRabbitMeat(int amount)
        {
            if (rabbitMeatCount < amount) return false;
            rabbitMeatCount -= amount;
            return true;
        }

        public void ShowLogToast(string message, float duration = 2.2f)
        {
            _logToastMessage = message;
            _logToastTimer = duration;
        }

        public void SetAxeVisible(bool visible)
        {
            if (axeRoot != null) axeRoot.SetActive(visible);
            if (!visible && handsView != null && (ledgeClimb == null || !ledgeClimb.IsClimbing))
            {
                handsView.ClearWorldHandTargets();
            }
        }

        public void SelectSlot(int slotIndex)
        {
            if (_isSwinging) return;

            if (slotIndex <= 0)
            {
                if (axeEquipped)
                {
                    axeEquipped = false;
                    SetAxeVisible(false);
                }
            }
            else if (slotIndex == 1 && hasAxe)
            {
                if (!axeEquipped)
                {
                    axeEquipped = true;
                    _equipPopBlend = 0f;
                    SetAxeVisible(true);
                }
            }
        }

        private void Update()
        {
            if (_logToastTimer > 0f) _logToastTimer -= Time.deltaTime;
            if (_scrollCooldown > 0f) _scrollCooldown -= Time.deltaTime;
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>() ?? Camera.main;

            if (!_isSwinging)
            {
                if (Keyboard.current != null)
                {
                    if (Keyboard.current.digit1Key.wasPressedThisFrame)
                    {
                        SelectSlot(0);
                    }
                    else if (Keyboard.current.digit2Key.wasPressedThisFrame && hasAxe)
                    {
                        SelectSlot(1);
                    }
                }

                if (hasAxe && _scrollCooldown <= 0f && Mouse.current != null)
                {
                    float scrollY = Mouse.current.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.05f)
                    {
                        SelectSlot(axeEquipped ? 0 : 1);
                        _scrollCooldown = 0.14f;
                    }
                }
            }

            bool climbing = ledgeClimb != null && ledgeClimb.IsClimbing;
            bool thirdPerson = bodyView != null && bodyView.IsThirdPersonPreview;

            if (!hasAxe || !axeEquipped || climbing || thirdPerson)
            {
                _aimedTree = null;
                _aimedRabbit = null;
                _aimedTerrainTreeSlot = -1;
                if (axeRoot != null && axeRoot.activeSelf) axeRoot.SetActive(false);
                if (handsView != null && !climbing) handsView.ClearWorldHandTargets();
                return;
            }

            if (axeRoot != null && !axeRoot.activeSelf) axeRoot.SetActive(true);

            DetectAimedTree();

            if (!_isSwinging && Cursor.lockState == CursorLockMode.Locked &&
                Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                StartSwing();
            }

            float dt = Time.deltaTime;
            if (_hitStopTimer > 0f)
            {
                _hitStopTimer -= dt;
                dt *= 0.08f;
            }

            _equipPopBlend = Mathf.MoveTowards(_equipPopBlend, 1f, dt * 4.5f);
            UpdateWristPose(dt);
            UpdateRecoilSpring(dt);
        }

        private void LateUpdate()
        {
            if (!IsAxeHeldInFirstPerson || playerCamera == null) return;

            Transform camT = playerCamera.transform;
            Vector3 wristWorldPos = camT.TransformPoint(_curWristLocalPos);
            Quaternion wristWorldRot = camT.rotation * _curWristLocalRot;

            Vector3 handFwd = wristWorldRot * Vector3.forward;
            Vector3 handBack = wristWorldRot * Vector3.right;
            Vector3 elbowHint = wristWorldPos - handFwd * 0.28f + camT.right * 0.16f - camT.up * 0.07f;

            if (useRealHandsOnAxe && handsView != null)
            {
                handsView.SetRightHandFistTarget(
                    weight: _equipPopBlend,
                    wristWorldPos: wristWorldPos,
                    handForward: handFwd,
                    handBack: handBack,
                    elbowHint: elbowHint,
                    fingerGripCurlDeg: gripFingerCurlDeg,
                    thumbCurlDeg: gripThumbCurlDeg
                );
            }
            else if (axeSwingPivot != null)
            {
                axeSwingPivot.position = wristWorldPos + handFwd * 0.08f;
                axeSwingPivot.rotation = Quaternion.LookRotation(handFwd, Vector3.Cross(handFwd, handBack));
            }
        }

        private void StartSwing()
        {
            _isSwinging = true;
            _swingTime = 0f;
            _impactFired = false;

            if (_audio != null && _whooshClip != null)
            {
                _audio.pitch = Random.Range(0.92f, 1.08f);
                _audio.PlayOneShot(_whooshClip, 0.45f);
            }
        }

        private void UpdateWristPose(float dt)
        {
            float horizSpeed = controller != null ? controller.HorizontalSpeed : 0f;
            bool isGrounded = controller == null || controller.IsGrounded;
            bool isSprinting = controller != null && controller.IsSprinting && horizSpeed > (controller.walkSpeed + 0.35f);

            _sprintBlend = Mathf.Lerp(_sprintBlend, (isSprinting && !_isSwinging) ? 1f : 0f, dt * 7f);

            if (isGrounded && horizSpeed > 0.15f)
            {
                float mult = isSprinting ? 1.45f : 1.0f;
                _bobPhase += dt * walkBobSpeed * mult;
            }

            Vector2 look = controller != null ? controller.LastLookDelta : Vector2.zero;
            Vector2 targetLag = new Vector2(
                Mathf.Clamp(-look.x * 0.0020f, -0.022f, 0.022f),
                Mathf.Clamp(-look.y * 0.0020f, -0.022f, 0.022f)
            );
            _lookLag = Vector2.Lerp(_lookLag, targetLag, dt * 9f);

            Vector3 basePos = Vector3.Lerp(idleLocalPos, sprintLocalPos, _sprintBlend);
            Vector3 baseEuler = Vector3.Lerp(idleLocalEuler, sprintLocalEuler, _sprintBlend);

            float drawEase = SmoothOutCubic(_equipPopBlend);
            basePos.y -= (1f - drawEase) * 0.28f;
            baseEuler.x += (1f - drawEase) * 28f;

            float bobStrength = isGrounded ? Mathf.Clamp01(horizSpeed / 3.2f) : 0f;
            float bobX = Mathf.Cos(_bobPhase * 0.5f) * walkBobAmount * bobStrength;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * walkBobAmount * 0.85f * bobStrength
                       + Mathf.Sin(Time.time * breathSpeed) * breathAmount;

            Vector3 finalPos = basePos + new Vector3(bobX + _lookLag.x, bobY + _lookLag.y, 0f);
            Quaternion finalRot = Quaternion.Euler(baseEuler + new Vector3(_lookLag.y * 110f, -_lookLag.x * 140f, 0f));

            if (_isSwinging)
            {
                _swingTime += dt;
                float t = Mathf.Clamp01(_swingTime / Mathf.Max(0.25f, swingDuration));

                const float windEnd = 0.30f;
                const float strikeEnd = 0.54f;

                if (!_impactFired && t >= impactNormalizedTime)
                {
                    _impactFired = true;
                    PerformChopImpactCheck();
                }

                if (t < windEnd)
                {
                    float u = SmoothOutCubic(t / windEnd);
                    finalPos = Vector3.Lerp(basePos, windUpPos, u);
                    finalRot = Quaternion.Slerp(Quaternion.Euler(baseEuler), Quaternion.Euler(windUpEuler), u);
                }
                else if (t < strikeEnd)
                {
                    float u = SmoothInOutQuad((t - windEnd) / (strikeEnd - windEnd));
                    finalPos = Vector3.Lerp(windUpPos, strikePos, u);
                    finalPos.z += Mathf.Sin(u * Mathf.PI) * 0.12f;
                    finalPos.y += Mathf.Sin(u * Mathf.PI) * 0.06f;
                    finalRot = Quaternion.Slerp(Quaternion.Euler(windUpEuler), Quaternion.Euler(strikeEuler), u);
                }
                else
                {
                    float u = SmoothOutCubic((t - strikeEnd) / (1f - strikeEnd));
                    finalPos = Vector3.Lerp(strikePos, basePos, u);
                    finalRot = Quaternion.Slerp(Quaternion.Euler(strikeEuler), Quaternion.Euler(baseEuler), u);
                }

                if (t >= 1f) _isSwinging = false;
            }

            _curWristLocalPos = finalPos;
            _curWristLocalRot = Quaternion.Euler(_cameraKickEuler * 0.25f) * finalRot;
        }

        private void UpdateRecoilSpring(float dt)
        {
            _cameraKickVel += (-_cameraKickEuler * 180f - _cameraKickVel * 18f) * dt;
            _cameraKickEuler += _cameraKickVel * dt;
        }

        private void DetectAimedTree()
        {
            _aimedRabbit = FindHuntableRabbitInFront(out _);
            _aimedTree = _aimedRabbit == null ? FindSceneChoppableTreeInFront(out _) : null;
            _aimedTerrainTreeSlot = -1;

            if (_aimedRabbit == null && _aimedTree == null && playerCamera != null && TerrainTreeChopper.Instance != null)
            {
                if (TerrainTreeChopper.Instance.TryFindTerrainTreeInFront(
                        playerCamera.transform.position,
                        playerCamera.transform.forward,
                        chopRange,
                        chopRadius,
                        out int slot,
                        out _,
                        out _))
                {
                    _aimedTerrainTreeSlot = slot;
                }
            }
        }

        private void PerformChopImpactCheck()
        {
            HuntableRabbit rabbit = FindHuntableRabbitInFront(out RaycastHit rHit);
            if (rabbit != null && !rabbit.IsDead)
            {
                TriggerWoodImpactFeedback(isTreeHit: false);
                Vector3 hitPoint = rHit.distance > 0.01f ? rHit.point : (rabbit.transform.position + Vector3.up * 0.22f);
                Vector3 hitNormal = rHit.normal.sqrMagnitude > 0.01f ? rHit.normal : -playerCamera.transform.forward;
                rabbit.OnAxeHit(hitPoint, hitNormal, gameObject);
                return;
            }

            ChoppableTree tree = FindSceneChoppableTreeInFront(out RaycastHit hit);
            if (tree != null && !tree.IsFelled)
            {
                TriggerWoodImpactFeedback(isTreeHit: true);
                Vector3 hitPoint = hit.distance > 0.01f ? hit.point : tree.transform.position + Vector3.up * 1.25f;
                Vector3 hitNormal = hit.normal.sqrMagnitude > 0.01f ? hit.normal : -playerCamera.transform.forward;
                tree.OnAxeHit(hitPoint, hitNormal, gameObject);
                return;
            }

            if (playerCamera != null && TerrainTreeChopper.Instance != null &&
                TerrainTreeChopper.Instance.TryFindTerrainTreeInFront(
                    playerCamera.transform.position,
                    playerCamera.transform.forward,
                    chopRange,
                    chopRadius,
                    out int slot,
                    out Vector3 tHitPoint,
                    out Vector3 tHitNormal))
            {
                TriggerWoodImpactFeedback(isTreeHit: true);
                TerrainTreeChopper.Instance.ConvertAndHitTerrainTree(slot, tHitPoint, tHitNormal, gameObject);
                return;
            }

            // Light recoil on an open-air swing
            _cameraKickVel += new Vector3(14f, -6f, 8f);
        }

        private HuntableRabbit FindHuntableRabbitInFront(out RaycastHit bestHit)
        {
            bestHit = default;
            if (playerCamera == null) return null;

            Vector3 origin = playerCamera.transform.position;
            Vector3 fwd = playerCamera.transform.forward;

            // Generous melee spherecast for small hopping targets
            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.45f, fwd, chopRange + 0.35f, chopMask, QueryTriggerInteraction.Ignore);
            HuntableRabbit best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;

                HuntableRabbit rabbit = c.GetComponentInParent<HuntableRabbit>();
                if (rabbit != null && !rabbit.IsDead && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestHit = hits[i];
                    best = rabbit;
                }
            }

            if (best == null)
            {
                HuntableRabbit[] all = FindObjectsByType<HuntableRabbit>(FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    HuntableRabbit r = all[i];
                    if (r == null || r.IsDead) continue;
                    Vector3 toR = (r.transform.position + Vector3.up * 0.2f) - origin;
                    float dist = toR.magnitude;
                    if (dist <= 2.75f && Vector3.Dot(fwd, toR.normalized) > 0.62f && dist < bestDist)
                    {
                        bestDist = dist;
                        best = r;
                    }
                }
            }

            return best;
        }

        private void TriggerWoodImpactFeedback(bool isTreeHit)
        {
            _hitStopTimer = impactHitStopSeconds;
            _cameraKickVel += new Vector3(44f, -18f, 24f);

            if (isTreeHit && axeTreeHitSoundClip != null && _treeHitAudio != null)
            {
                if (_analyzedAxeHitClip != axeTreeHitSoundClip)
                {
                    PrepareAxeTreeHitClip();
                }

                _treeHitAudio.Stop();
                _treeHitAudio.clip = axeTreeHitSoundClip;
                _treeHitAudio.volume = Mathf.Clamp(axeTreeHitVolume, 0f, 1.5f);
                _treeHitAudio.pitch = Random.Range(0.94f, 1.06f);
                _treeHitAudio.time = Mathf.Clamp(_resolvedAxeHitStartSec, 0f, Mathf.Max(0f, axeTreeHitSoundClip.length - 0.05f));
                _treeHitAudio.Play();
                return;
            }

            if (_audio != null && _woodHitClip != null)
            {
                _audio.pitch = Random.Range(0.86f, 1.12f);
                _audio.PlayOneShot(_woodHitClip, 0.85f);
            }
        }

        private void PrepareAxeTreeHitClip()
        {
            _analyzedAxeHitClip = axeTreeHitSoundClip;
            _resolvedAxeHitStartSec = 0f;
            if (axeTreeHitSoundClip == null) return;

            if (axeTreeHitSoundClip.loadState != AudioDataLoadState.Loaded)
            {
                axeTreeHitSoundClip.LoadAudioData();
            }

            int totalFrames = axeTreeHitSoundClip.samples;
            int channels = Mathf.Max(1, axeTreeHitSoundClip.channels);
            int freq = Mathf.Max(8000, axeTreeHitSoundClip.frequency);
            if (totalFrames <= 0 || axeTreeHitSoundClip.loadState != AudioDataLoadState.Loaded) return;

            try
            {
                float[] data = new float[totalFrames * channels];
                if (!axeTreeHitSoundClip.GetData(data, 0)) return;

                float maxPeak = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float a = Mathf.Abs(data[i]);
                    if (a > maxPeak) maxPeak = a;
                }
                if (maxPeak < 0.005f) return;

                float trigger = Mathf.Max(0.015f, maxPeak * 0.10f);
                int windowFrames = Mathf.Max(1, freq / 250);
                for (int f = 0; f < totalFrames; f += windowFrames)
                {
                    int endFrame = Mathf.Min(totalFrames, f + windowFrames);
                    float winPeak = 0f;
                    for (int s = f * channels; s < endFrame * channels; s++)
                    {
                        float a = Mathf.Abs(data[s]);
                        if (a > winPeak) winPeak = a;
                    }
                    if (winPeak >= trigger)
                    {
                        _resolvedAxeHitStartSec = Mathf.Clamp(Mathf.Max(0f, (f / (float)freq) - 0.015f), 0f, Mathf.Max(0f, axeTreeHitSoundClip.length - 0.08f));
                        break;
                    }
                }
            }
            catch
            {
                _resolvedAxeHitStartSec = 0f;
            }
        }

        private ChoppableTree FindSceneChoppableTreeInFront(out RaycastHit bestHit)
        {
            bestHit = default;
            if (playerCamera == null) return null;

            Vector3 origin = playerCamera.transform.position;
            Vector3 fwd = playerCamera.transform.forward;

            RaycastHit[] hits = Physics.SphereCastAll(origin, chopRadius, fwd, chopRange, chopMask, QueryTriggerInteraction.Ignore);
            ChoppableTree best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;

                ChoppableTree tree = c.GetComponentInParent<ChoppableTree>();
                if (tree != null && !tree.IsFelled && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestHit = hits[i];
                    best = tree;
                }
            }
            return best;
        }

        private static AudioClip BuildWhooshClip()
        {
            const int sr = 22050;
            int len = (int)(sr * 0.20f);
            float[] data = new float[len];
            float lp = 0f;
            var rng = new System.Random(42);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.4f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.86f + white * 0.14f;
                data[i] = lp * env * 0.55f;
            }
            AudioClip clip = AudioClip.Create("AxeWhoosh_Proc", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildWoodChopClip()
        {
            const int sr = 22050;
            int len = (int)(sr * 0.16f);
            float[] data = new float[len];
            var rng = new System.Random(108);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Exp(-t * 24f);
                float thud = Mathf.Sin(2f * Mathf.PI * (145f - t * 70f) * (i / (float)sr));
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 48f);
                data[i] = Mathf.Clamp((thud * 0.72f + crack * 0.45f) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("WoodChop_Proc", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float SmoothOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }

        private static float SmoothInOutQuad(float x)
        {
            x = Mathf.Clamp01(x);
            return x < 0.5f ? 2f * x * x : 1f - Mathf.Pow(-2f * x + 2f, 2f) * 0.5f;
        }
    }
}
