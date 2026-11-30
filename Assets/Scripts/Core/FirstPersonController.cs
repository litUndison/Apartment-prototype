using ApartmentSim.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ApartmentSim.Core
{
    /// <summary>
    /// First-person movement, circle-vs-AABB sliding collisions, head bob, footsteps,
    /// room zone tracking, mouse look, and peephole fisheye camera.
    /// </summary>
    public class FirstPersonController : MonoBehaviour
    {
        [Header("Player Tuning")]
        public float eyeHeight = 1.66f;
        public float radius = 0.22f;
        public float moveSpeed = 2.35f;
        public float mouseSensitivity = 0.12f; // deg per pixel (~0.0021 rad)
        public float normalFov = 68f;
        public float peepholeFov = 114f;

        [Header("References")]
        public Camera playerCamera;
        public ColliderRegistry colliderRegistry;
        public ApartmentState state;
        public ProceduralAudioEngine audioEngine;

        [Header("Runtime State")]
        public Vector3 playerPos = new Vector3(-2.72f, 0f, -2.35f);
        public float yawDeg = 14.3239f;  // -(-0.25 rad)
        public float pitchDeg = 2.8648f; // -(-0.05 rad)
        public bool isLocked = false;
        [HideInInspector] public Vector2 mobileMoveInput;

        private float _bobTimer;
        private float _stepAccum;
        private float _peepYawDeg;
        private float _peepPitchDeg;

        private bool _hasDebugCam;
        private Vector3 _debugPos;
        private float _debugYawDeg;
        private float _debugPitchDeg;

        public bool HasDebugCamera => _hasDebugCam;

        public void ResetToDefaultSpawn()
        {
            playerPos = new Vector3(-2.72f, 0f, -2.35f);
            yawDeg = 0.25f * Mathf.Rad2Deg;
            pitchDeg = 0.05f * Mathf.Rad2Deg;
            _bobTimer = 0f;
            _stepAccum = 0f;
            _peepYawDeg = 0f;
            _peepPitchDeg = 0f;
            _hasDebugCam = false;
            UpdateCameraTransform();
        }

        public void SetDebugCamera(Vector3 pos, float yawUnityDeg, float pitchUnityDeg)
        {
            _hasDebugCam = true;
            _debugPos = pos;
            _debugYawDeg = yawUnityDeg;
            _debugPitchDeg = pitchUnityDeg;
            UpdateCameraTransform();
        }

        public void ClearDebugCamera()
        {
            _hasDebugCam = false;
        }

        public void ResetPeepholeOffset()
        {
            _peepYawDeg = 0f;
            _peepPitchDeg = 0f;
        }

        public void ApplyPeepholeFov(bool entering)
        {
            if (playerCamera != null)
            {
                playerCamera.fieldOfView = entering ? peepholeFov : normalFov;
            }
        }

        public void AddLookDelta(Vector2 delta, float sensitivityScale = 1f)
        {
            if (!isLocked || delta.sqrMagnitude < 0.0001f) return;

            float sens = mouseSensitivity * sensitivityScale;
            if (state != null && state.inPeephole)
            {
                float maxYaw = 0.32f * Mathf.Rad2Deg;
                float maxPitch = 0.25f * Mathf.Rad2Deg;
                _peepYawDeg = Mathf.Clamp(_peepYawDeg + delta.x * sens * 0.45f, -maxYaw, maxYaw);
                _peepPitchDeg = Mathf.Clamp(_peepPitchDeg - delta.y * sens * 0.45f, -maxPitch, maxPitch);
                return;
            }

            yawDeg += delta.x * sens;
            float maxP = (Mathf.PI * 0.5f - 0.08f) * Mathf.Rad2Deg;
            pitchDeg = Mathf.Clamp(pitchDeg - delta.y * sens, -maxP, maxP);
        }

        public void TickLook()
        {
            if (!isLocked || Mouse.current == null) return;
            AddLookDelta(Mouse.current.delta.ReadValue());
        }

        public void TickMovement(float dt, System.Action<string> onRoomChanged)
        {
            if (!isLocked || (state != null && state.inPeephole))
            {
                _bobTimer = 0f;
                return;
            }

            Keyboard kb = Keyboard.current;
            float yawRad = yawDeg * Mathf.Deg2Rad;
            Vector3 forward = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            Vector3 right = new Vector3(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));
            Vector3 move = Vector3.zero;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += forward;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= forward;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= right;
            }

            if (mobileMoveInput.sqrMagnitude > 0.002f)
            {
                move += forward * mobileMoveInput.y + right * mobileMoveInput.x;
            }

            if (move.sqrMagnitude > 0.0001f)
            {
                Vector3 dir = move.sqrMagnitude > 1f ? move.normalized : move;
                move = dir * (moveSpeed * dt);

                float nextX = playerPos.x + move.x;
                if (colliderRegistry == null || !colliderRegistry.CollidesAt(nextX, playerPos.z, radius, state))
                {
                    playerPos.x = nextX;
                }

                float nextZ = playerPos.z + move.z;
                if (colliderRegistry == null || !colliderRegistry.CollidesAt(playerPos.x, nextZ, radius, state))
                {
                    playerPos.z = nextZ;
                }

                _bobTimer += dt * 9.5f;
                _stepAccum += dt * moveSpeed;
                if (_stepAccum >= 1.15f)
                {
                    _stepAccum = 0f;
                    bool isTile = state != null &&
                                  (state.playerRoom == "Кухня" ||
                                   state.playerRoom == "Ванная" ||
                                   state.playerRoom == "Туалет");
                    audioEngine?.PlayFootstep(isTile);
                }
            }
            else
            {
                _bobTimer = 0f;
            }

            // Room zone check using Three.js Z = -UnityZ
            float threeZ = -playerPos.z;
            string roomName = "Главная комната";
            if (playerPos.x < -4.27f)
            {
                if (threeZ < 0.62f) roomName = "Ванная";
                else if (threeZ > 1.92f) roomName = "Туалет";
                else roomName = "Коридор";
            }
            else if (playerPos.x < -1.20f)
            {
                roomName = threeZ > 0.50f ? "Прихожая" : "Кухня";
            }

            if (state != null && roomName != state.playerRoom)
            {
                state.playerRoom = roomName;
                onRoomChanged?.Invoke(roomName);
                state.Emit("player:room", roomName);
            }
        }

        public void UpdateCameraTransform()
        {
            if (playerCamera == null) return;
            Transform camT = playerCamera.transform;

            if (state != null && state.inPeephole)
            {
                camT.position = new Vector3(-2.70f, 1.56f, -3.31f);
                camT.rotation = Quaternion.Euler(_peepPitchDeg, 180f + _peepYawDeg, 0f);
                return;
            }

            if (_hasDebugCam)
            {
                camT.position = _debugPos;
                camT.rotation = Quaternion.Euler(_debugPitchDeg, _debugYawDeg, 0f);
                return;
            }

            float bobY = Mathf.Sin(_bobTimer) * 0.022f;
            camT.position = new Vector3(playerPos.x, eyeHeight + bobY, playerPos.z);
            camT.rotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
        }
    }
}
