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
        public NetworkBool Moving;
        public uint MoveSequence;
        public uint ShotSequence;
        public Vector4 ShotYaws;
        public NetworkBool Valid;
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
        private SteamFPSInput _controls;
        private bool _cursorLocked;

        [Networked] public ulong SteamID { get; set; }
        [Networked] public Vector2 YawPitch { get; set; }
        [Networked] public uint LastShot { get; set; }
        [Networked] private uint LastMove { get; set; }
        [Networked(relevancy: Relevancy.InputOwner)] Vector3 Velocity { get; set; }

        public override void NetworkStart()
        {
            _controller = GetComponent<CharacterController>();

            if (IsInputOwner)
            {
                _controls.YawPitch = YawPitch;
                _controls.ShotSequence = LastShot;
                _controls.MoveSequence = LastMove;
                _controls.Valid = true;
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

            var movement = keyboard == null ? Vector2.zero : new Vector2(
                keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue(),
                keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue());
            if (movement != Vector2.zero)
            {
                if (!_controls.Moving || movement != _controls.Movement)
                    _controls.MoveSequence++;
                _controls.Movement = movement;
                _controls.SprintInput = keyboard.leftShiftKey.isPressed;
            }
            _controls.Moving = movement != Vector2.zero;

            if (mouse != null && _cursorLocked)
            {
                var look = mouse.delta.ReadValue() * 0.1f;
                _controls.YawPitch = ClampAngles(_controls.YawPitch.x + look.x * _sensitivityX,
                    _controls.YawPitch.y + look.y * _sensitivityY);
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _controls.ShotSequence++;
                    _controls.ShotYaws[(int)(_controls.ShotSequence & 3)] = _controls.YawPitch.x;
                }
            }

            Sandbox.SetInput(_controls);
        }

        public override void NetworkFixedUpdate()
        {
            if (IsProxy)
                return;

            var movement = Vector2.zero;
            bool valid = FetchInput(out SteamFPSInput input, out _) && input.Valid;
            if (valid)
            {
                YawPitch = ClampAngles(input.YawPitch.x, input.YawPitch.y);
                // a press and release can both pass before the next input arrives
                if (input.Moving || input.MoveSequence != LastMove)
                    movement = Vector2.ClampMagnitude(input.Movement, 1f);
                LastMove = input.MoveSequence;
            }

            ApplyRotations(YawPitch);
            float speed = _movementSpeed * (input.SprintInput ? _sprintMultiplier : 1);
            var targetMovement = transform.TransformDirection(new Vector3(movement.x, 0, movement.y)) * speed;

            Velocity = Vector3.MoveTowards(Velocity, targetMovement, Sandbox.FixedDeltaTime * _movementAcceleration);

            _controller.Move((Velocity + 15f * Vector3.down) * Sandbox.FixedDeltaTime);

            if (valid && IsStateOwner && !IsResimulating)
                FirePending(input);
        }

        private void FirePending(in SteamFPSInput input)
        {
            int pending = unchecked((int)(input.ShotSequence - LastShot));
            if (pending <= 0)
                return;

            // keep the original aim for up to four queued clicks, one shot per tick
            LastShot = unchecked(input.ShotSequence - (uint)Mathf.Min(pending, 4) + 1);
            int ballLimit = Mathf.Min(480, Sandbox.Config.MaxObjects - Sandbox.Config.MaxPlayers);
            if (Sandbox.ObjectCount - Sandbox.PlayerCount >= ballLimit)
                return;

            float yaw = input.ShotYaws[(int)(LastShot & 3)];
            var direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var ball = Sandbox.NetworkInstantiate(_ballPrefab, transform.position + direction + transform.up, Quaternion.identity);
            if (ball != null)
                ball.GetComponent<Rigidbody>().AddForce(direction * _ShootForce, ForceMode.Impulse);
        }

        public override void NetcodeIntoGameEngine()
        {
            ApplyRotations(YawPitch);
        }

        public override void NetworkRender()
        {
            if (IsInputOwner)
                ApplyRotations(_controls.YawPitch);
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
