using UnityEngine;

namespace LastSignal.World
{
    public class InteractableDoor : MonoBehaviour, IInteractable
    {
        [Header("Door Swing Settings")]
        public bool startClosed = true;
        public float closedLocalY = 0f;
        public float openAngleOffset = -98f;
        public float swingSpeed = 5.5f;
        public float interactionRange = 2.85f;

        [Header("Prompts & Story Lock")]
        public string openPrompt = "OPEN DOOR";
        public string closePrompt = "CLOSE DOOR";
        public bool isLocked = false;
        public string lockedPrompt = "LOCKED";

        [Header("Optional Audio")]
        public AudioClip openSound;
        public AudioClip closeSound;
        public AudioClip lockedSound;

        public bool IsOpen => _isOpen;
        public float InteractionRange => interactionRange;

        private bool _isOpen;
        private float _currentY;
        private float _targetY;
        private Vector3 _baseEuler;
        private Collider _doorCollider;
        private CharacterController _ignoredPlayerCC;
        private float _ignoreTimer;
        private AudioSource _audio;

        private void Awake()
        {
            _baseEuler = transform.localEulerAngles;
            _doorCollider = GetComponentInChildren<Collider>();
            _audio = GetComponent<AudioSource>();

            _isOpen = !startClosed;
            _currentY = _isOpen ? closedLocalY + openAngleOffset : closedLocalY;
            _targetY = _currentY;
            ApplyDoorAngle(_currentY);
        }

        private void Update()
        {
            // Smoothly swing door toward target hinge angle
            if (Mathf.Abs(Mathf.DeltaAngle(_currentY, _targetY)) > 0.05f)
            {
                _currentY = Mathf.LerpAngle(_currentY, _targetY, 1f - Mathf.Exp(-swingSpeed * Time.deltaTime));
                ApplyDoorAngle(_currentY);
            }
            else if (_currentY != _targetY)
            {
                _currentY = _targetY;
                ApplyDoorAngle(_currentY);
            }

            if (_ignoredPlayerCC != null)
            {
                _ignoreTimer -= Time.deltaTime;
                if (_ignoreTimer <= 0f)
                {
                    bool overlapping = _doorCollider != null && _ignoredPlayerCC.bounds.Intersects(_doorCollider.bounds);
                    if (!overlapping)
                    {
                        if (_doorCollider != null)
                        {
                            Physics.IgnoreCollision(_doorCollider, _ignoredPlayerCC, false);
                        }
                        _ignoredPlayerCC = null;
                    }
                }
            }
        }

        public string GetPromptText()
        {
            if (isLocked) return lockedPrompt;
            return _isOpen ? closePrompt : openPrompt;
        }

        public bool CanInteract()
        {
            return enabled && gameObject.activeInHierarchy;
        }

        public Vector3 GetInteractionCenter()
        {
            if (_doorCollider != null)
            {
                return _doorCollider.bounds.center;
            }
            Renderer r = GetComponentInChildren<Renderer>();
            if (r != null)
            {
                return r.bounds.center;
            }
            return transform.position;
        }

        public void Interact(GameObject interactor)
        {
            if (isLocked)
            {
                PlayClip(lockedSound);
                return;
            }

            if (interactor != null && _doorCollider != null)
            {
                CharacterController cc = interactor.GetComponent<CharacterController>();
                if (cc != null)
                {
                    Physics.IgnoreCollision(_doorCollider, cc, true);
                    _ignoredPlayerCC = cc;
                    _ignoreTimer = 0.55f;
                }
            }

            Toggle();
        }

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            _isOpen = true;
            _targetY = closedLocalY + openAngleOffset;
            PlayClip(openSound);
        }

        public void Close()
        {
            _isOpen = false;
            _targetY = closedLocalY;
            PlayClip(closeSound);
        }

        public void SetLocked(bool locked)
        {
            isLocked = locked;
            if (locked && _isOpen)
            {
                Close();
            }
        }

        private void ApplyDoorAngle(float yAngle)
        {
            transform.localRotation = Quaternion.Euler(_baseEuler.x, yAngle, _baseEuler.z);
        }

        private void PlayClip(AudioClip clip)
        {
            if (clip == null) return;
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 1f;
                _audio.playOnAwake = false;
            }
            _audio.PlayOneShot(clip, 0.85f);
        }
    }
}
