using UnityEngine;
using UnityEngine.InputSystem;
using Netick;
using Netick.Unity;

namespace Netick.Examples.Steam
{
    public struct SteamFPSInput : INetworkInput
    {
        public Vector2 YawPitch;
        public Vector2 Movement;
        public NetworkBool SprintInput;
        public NetworkBool ShootInput;
    }

    public class SteamFPSController : NetworkBehaviour
    {
        [SerializeField] private float _movementSpeed = 2.5f;
        [SerializeField] private float _sprintMultiplier = 1.65f;
        [SerializeField] private float _movementAcceleration = 35;
        [SerializeField] private float _sensitivityX = 1.6f;
        [SerializeField] private float _sensitivityY = -1f;
        [SerializeField] private float _ShootForce = 10f;
        [SerializeField] private Transform _cameraParent;
        [SerializeField] private GameObject _ballPrefab;
        private CharacterController _controller;
        private Vector2 _camAngles;
        private bool _cursorLocked;

        [Networked] public ulong SteamID { get; set; }
        [Networked] public Vector2 YawPitch { get; set; }
        [Networked(relevancy: Relevancy.InputOwner)] Vector3 Velocity { get; set; }

        public override void NetworkStart()
        {
            _controller = GetComponent<CharacterController>();

            if (IsInputOwner)
            {
                var cam = Sandbox.FindObjectOfType<Camera>();
                if (cam != null)
                {
                    if (Sandbox.IsPrimary && cam.TryGetComponent<AudioListener>(out var listener))
                        listener.enabled = true;
                    cam.transform.SetParent(_cameraParent, false);
                    cam.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                }
                ToggleCursor();
            }

            if (IsStateOwner)
                SteamID = Sandbox.IdentityOf(InputOwner);
        }

        void ToggleCursor()
        {
            _cursorLocked = !_cursorLocked;
            Cursor.lockState = _cursorLocked ? CursorLockMode.Locked : CursorLockMode.Confined;
            Cursor.visible = !_cursorLocked;
        }

        public override void NetworkUpdate()
        {
            if (!IsInputOwner || !Sandbox.InputEnabled)
                return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                ToggleCursor();

            var networkInput = Sandbox.GetInput<SteamFPSInput>();
            networkInput.Movement = keyboard == null ? Vector2.zero : new Vector2(
                keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue(),
                keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue());
            networkInput.SprintInput = keyboard != null && keyboard.leftShiftKey.isPressed;
            if (mouse != null && _cursorLocked)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                    networkInput.ShootInput = true;
                var look = mouse.delta.ReadValue() * 0.1f;
                var delta = new Vector2(look.x * _sensitivityX, look.y * _sensitivityY);
                networkInput.YawPitch += delta;
                _camAngles = ClampAngles(_camAngles.x + delta.x, _camAngles.y + delta.y);
                ApplyRotations(_camAngles);
            }

            Sandbox.SetInput<SteamFPSInput>(networkInput);
        }

        public override void NetworkFixedUpdate()
        {
            if (IsProxy)
                return;

            FetchInput(out SteamFPSInput input, out bool duplicated);
            if (!duplicated)
                YawPitch = ClampAngles(YawPitch.x + input.YawPitch.x, YawPitch.y + input.YawPitch.y);
            ApplyRotations(YawPitch);
            _camAngles = YawPitch;
            input.Movement = Vector2.ClampMagnitude(input.Movement, 1f);
            float speed = _movementSpeed * (input.SprintInput ? _sprintMultiplier : 1);
            var targetMovement = transform.TransformDirection(new Vector3(input.Movement.x, 0, input.Movement.y)) * speed;

            Velocity = Vector3.MoveTowards(Velocity, targetMovement, Sandbox.FixedDeltaTime * _movementAcceleration);

            _controller.Move((Velocity + 15f * Vector3.down) * Sandbox.FixedDeltaTime);

            int ballLimit = Mathf.Min(480, Sandbox.Config.MaxObjects - Sandbox.Config.MaxPlayers);
            if (IsStateOwner && !IsResimulating && !duplicated && input.ShootInput && Sandbox.ObjectCount - Sandbox.PlayerCount < ballLimit)
            {
                var ball = Sandbox.NetworkInstantiate(_ballPrefab, transform.position + transform.forward + transform.up, Quaternion.identity);
                if (ball != null)
                    ball.GetComponent<Rigidbody>().AddForce(transform.forward * _ShootForce, ForceMode.Impulse);
            }
        }

        public override void NetcodeIntoGameEngine()
        {
            ApplyRotations(YawPitch);
            _camAngles = YawPitch;
        }

        private void ApplyRotations(Vector2 camAngles)
        {
            transform.rotation = Quaternion.Euler(new Vector3(0, camAngles.x, 0));

            _cameraParent.localEulerAngles = new Vector3(camAngles.y, 0, 0);
        }

        private static Vector2 ClampAngles(float yaw, float pitch)
        {
            return new Vector2(ClampAngle(yaw, -360, 360), ClampAngle(pitch, -80, 80));
        }

        private static float ClampAngle(float angle, float min, float max)
        {
            if (angle < -360F)
                angle += 360F;
            if (angle > 360F)
                angle -= 360F;
            return Mathf.Clamp(angle, min, max);
        }
    }
}
