using System.Collections.Generic;
using ApartmentSim.Audio;
using ApartmentSim.Interactables;
using ApartmentSim.UI;
using ApartmentSim.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ApartmentSim.Core
{
    /// <summary>
    /// Main coordinator porting ApartmentGame from js/main.js.
    /// Orchestrates input, cursor lock, raycast interactions, animations, lighting, water, and audio.
    /// </summary>
    public class ApartmentGame : MonoBehaviour
    {
        [Header("Core Subsystems")]
        public ApartmentState state;
        public ProceduralAudioEngine audioEngine;
        public LightingController lightingController;
        public FirstPersonController playerController;
        public ColliderRegistry colliderRegistry;
        public ApartmentHUD hud;

        [Header("Animated Pivots & Transforms")]
        public Transform windowSidePivot;
        public Transform windowTiltPivot;
        public Transform windowHandlePivot;
        public Transform frontDoorPivot;
        public Transform deadboltKnob;
        public Transform breakerDoorPivot;
        public Transform wardrobeDoorPivot;
        public Transform fridgeDoorPivot;
        public Transform underSinkDoorPivot;
        public Transform upperLeftDoorPivot;
        public Transform upperRightDoorPivot;
        public Transform[] kitchenDrawerTransforms;
        public float kitchenDrawerRestZ = 3.44f;
        public MicrowaveController microwaveController;
        public Transform bathroomDoorPivot;
        public Transform toiletDoorPivot;
        public Transform toiletLidPivot;
        public Transform toiletWaterTransform;
        public WaterBasin[] waterBasins;

        [Header("Interaction Settings")]
        public float interactDistance = 2.6f;

        private struct ButtonPushAnim
        {
            public Transform target;
            public float restLocalZ;
            public float timer;
        }

        private readonly List<ButtonPushAnim> _buttonPushes = new();

        private InteractableTarget _hoveredTarget;
        private int _selectedActionIndex;
        private float _elapsedTime;
        private float _mwTimerAccum;
        private float _flickerTimer;
        private int _lastDrainingCount;
        private bool _hasEnteredOnce;
        private bool _mobilePlaying;
        [HideInInspector] public bool isMobileMode;

        // Smooth animation states (radians)
        private float _windowSideAngle;
        private float _windowTiltAngle;
        private float _windowHandleAngle;
        private float _mwDoorAngle;
        private float _fridgeDoorAngle;
        private float _wardrobeDoorAngle;
        private float _breakerDoorAngle;
        private float _frontDoorAngle;
        private float _deadboltAngle;
        private float _bathroomDoorAngle;
        private float _toiletDoorAngle;
        private float _toiletLidAngle;
        private float _toiletFlushTimer;
        private float _underSinkAngle;
        private float _upperLeftAngle;
        private float _upperRightAngle;
        private readonly float[] _drawerOffsets = new float[3];
        private readonly Dictionary<string, float> _switchAngles = new();

        public ApartmentState State => state;
        public static ApartmentGame Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (state == null) state = GetComponent<ApartmentState>();
            if (audioEngine == null) audioEngine = GetComponent<ProceduralAudioEngine>();
            if (lightingController == null) lightingController = GetComponent<LightingController>();
            if (playerController == null) playerController = GetComponent<FirstPersonController>();
            if (colliderRegistry == null) colliderRegistry = GetComponent<ColliderRegistry>();

            if (playerController != null)
            {
                playerController.state = state;
                playerController.colliderRegistry = colliderRegistry;
                playerController.audioEngine = audioEngine;
                playerController.ResetToDefaultSpawn();
            }

            isMobileMode = Application.isMobilePlatform || (Touchscreen.current != null && Mouse.current == null);
            hud?.Initialize(
                OnStartOrResumeClicked,
                ExecuteActionAt,
                OnMobilePauseClicked,
                () => hud?.ToggleStateHud(state),
                ExitPeephole,
                OnTouchLookDelta);
            hud?.SetMobileMode(isMobileMode, false);
            hud?.SetClock(state.GetFormattedClock());
            hud?.SetRoomName(state.playerRoom);

            UpdateAllLights();
            UpdateMicrowaveDisplay();

            state.On("*", _ => hud?.RefreshStateHud(state));
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _elapsedTime += dt;

            if (!isMobileMode && Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                isMobileMode = true;
                hud?.SetMobileMode(true, _mobilePlaying || (playerController != null && playerController.isLocked));
                if (playerController != null && playerController.isLocked)
                {
                    _mobilePlaying = true;
                    UnlockPointer();
                }
            }

            SyncLockState();
            HandleInput();

            if (playerController != null)
            {
                playerController.mobileMoveInput = (isMobileMode && _mobilePlaying && hud != null)
                    ? hud.MobileMoveInput
                    : Vector2.zero;
                if (!isMobileMode) playerController.TickLook();
                playerController.TickMovement(dt, room => hud?.SetRoomName(room));
            }

            UpdateAnimations(dt);
            playerController?.UpdateCameraTransform();
            UpdateInteractionRay();
        }

        private void SyncLockState()
        {
            if (playerController == null) return;
            bool cursorLocked = isMobileMode
                ? _mobilePlaying
                : (UnityEngine.Cursor.lockState == CursorLockMode.Locked);

            if (cursorLocked != playerController.isLocked)
            {
                playerController.isLocked = cursorLocked;
                if (cursorLocked)
                {
                    _hasEnteredOnce = true;
                    playerController.ClearDebugCamera();
                    hud?.SetMenuVisible(false, true);
                    hud?.SetHudTopVisible(true);
                    hud?.SetMobileMode(isMobileMode, true);
                    if (!state.inPeephole) hud?.SetCrosshairVisible(true);
                }
                else
                {
                    if (state.inPeephole) ExitPeephole();
                    ClearHover();
                    hud?.SetCrosshairVisible(false);
                    hud?.HideInteractCard();
                    hud?.SetMobileMode(isMobileMode, false);
                    if (!playerController.HasDebugCamera)
                    {
                        hud?.SetMenuVisible(true, _hasEnteredOnce);
                    }
                }
            }
        }

        private void OnStartOrResumeClicked()
        {
            audioEngine?.Init();
            if (isMobileMode)
            {
                _mobilePlaying = true;
                SyncLockState();
            }
            else
            {
                RequestPointerLock();
            }
        }

        private void OnMobilePauseClicked()
        {
            _mobilePlaying = false;
            SyncLockState();
        }

        private void OnTouchLookDelta(Vector2 delta)
        {
            if (isMobileMode && _mobilePlaying && playerController != null)
            {
                playerController.AddLookDelta(delta, 1.45f);
            }
        }

        private void ExecuteActionAt(int index)
        {
            if (_hoveredTarget == null) return;
            List<InteractAction> actions = _hoveredTarget.GetActions(this);
            if (index < 0 || index >= actions.Count) return;
            _selectedActionIndex = index;
            RenderInteractCard();
            ExecuteSelectedAction();
        }

        public void RequestPointerLock()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.Locked;
            UnityEngine.Cursor.visible = false;
            if (playerController != null)
            {
                playerController.isLocked = true;
                playerController.ClearDebugCamera();
            }
            _hasEnteredOnce = true;
            hud?.SetMenuVisible(false, true);
            hud?.SetHudTopVisible(true);
            if (!state.inPeephole) hud?.SetCrosshairVisible(true);
        }

        public void UnlockPointer()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private void HandleInput()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || playerController == null) return;

            if (kb.tabKey.wasPressedThisFrame && (playerController.isLocked || playerController.HasDebugCamera))
            {
                hud?.ToggleStateHud(state);
            }

            if (!playerController.isLocked) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (state.inPeephole) ExitPeephole();
                else UnlockPointer();
                return;
            }

            if (state.inPeephole)
            {
                if (kb.eKey.wasPressedThisFrame ||
                    (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)))
                {
                    ExitPeephole();
                }
                return;
            }

            if (!isMobileMode && mouse != null && _hoveredTarget != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    List<InteractAction> actions = _hoveredTarget.GetActions(this);
                    if (actions.Count > 1)
                    {
                        int dir = scrollY < 0f ? 1 : -1;
                        _selectedActionIndex = (_selectedActionIndex + dir + actions.Count) % actions.Count;
                        RenderInteractCard();
                    }
                }

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    ExecuteSelectedAction();
                    return;
                }
            }

            if (kb.eKey.wasPressedThisFrame && _hoveredTarget != null)
            {
                ExecuteSelectedAction();
                return;
            }

            if (_hoveredTarget != null)
            {
                int digitIdx = -1;
                if (kb.digit1Key.wasPressedThisFrame) digitIdx = 0;
                else if (kb.digit2Key.wasPressedThisFrame) digitIdx = 1;
                else if (kb.digit3Key.wasPressedThisFrame) digitIdx = 2;

                if (digitIdx >= 0)
                {
                    List<InteractAction> actions = _hoveredTarget.GetActions(this);
                    if (digitIdx < actions.Count)
                    {
                        _selectedActionIndex = digitIdx;
                        RenderInteractCard();
                        ExecuteSelectedAction();
                    }
                }
            }
        }

        private void UpdateInteractionRay()
        {
            if (playerController == null || !playerController.isLocked || state.inPeephole || playerController.playerCamera == null)
                return;

            Ray ray = playerController.playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(ray, out RaycastHit hit, interactDistance, ~0, QueryTriggerInteraction.Collide))
            {
                ClearHover();
                return;
            }

            InteractableHitbox hitbox = hit.collider.GetComponent<InteractableHitbox>();
            if (hitbox == null || hitbox.target == null)
            {
                ClearHover();
                return;
            }

            InteractableTarget target = hitbox.target;
            if (_hoveredTarget != target)
            {
                SetHover(target);
            }
            else
            {
                hud?.UpdateInteractStatus(target.GetStatusDisplay(this));
            }
        }

        private void SetHover(InteractableTarget target)
        {
            if (_hoveredTarget != null) _hoveredTarget.SetHighlighted(false);
            _hoveredTarget = target;

            List<InteractAction> actions = target.GetActions(this);
            int firstAvail = actions.FindIndex(a => !a.disabled);
            _selectedActionIndex = firstAvail >= 0 ? firstAvail : 0;

            _hoveredTarget.SetHighlighted(true);
            hud?.SetCrosshairActive(true);
            RenderInteractCard();
        }

        private void ClearHover()
        {
            if (_hoveredTarget == null) return;
            _hoveredTarget.SetHighlighted(false);
            _hoveredTarget = null;
            _selectedActionIndex = 0;
            hud?.SetCrosshairActive(false);
            hud?.HideInteractCard();
        }

        private void RenderInteractCard()
        {
            if (_hoveredTarget == null) return;
            List<InteractAction> actions = _hoveredTarget.GetActions(this);
            if (_selectedActionIndex >= actions.Count)
            {
                _selectedActionIndex = Mathf.Max(0, actions.Count - 1);
            }
            hud?.ShowInteractCard(_hoveredTarget.title, _hoveredTarget.GetStatusDisplay(this), actions, _selectedActionIndex);
        }

        private void ExecuteSelectedAction()
        {
            if (_hoveredTarget == null) return;
            List<InteractAction> actions = _hoveredTarget.GetActions(this);
            if (_selectedActionIndex < 0 || _selectedActionIndex >= actions.Count) return;

            InteractAction act = actions[_selectedActionIndex];
            if (act.disabled) return;

            act.execute?.Invoke();

            if (_hoveredTarget != null && !state.inPeephole)
            {
                List<InteractAction> updated = _hoveredTarget.GetActions(this);
                if (_selectedActionIndex < updated.Count && updated[_selectedActionIndex].disabled)
                {
                    int nextAvail = updated.FindIndex(a => !a.disabled);
                    if (nextAvail >= 0) _selectedActionIndex = nextAvail;
                }
                RenderInteractCard();
            }
        }

        /* =========================================================================
         * PUBLIC INTERACTION COMMANDS
         * ========================================================================= */

        public void ToggleRoomLight(string roomKey)
        {
            bool next = !state.lights.Get(roomKey);
            state.lights.Set(roomKey, next);
            audioEngine?.PlaySwitchClick(next);
            UpdateAllLights();
            if (!state.powerOn)
            {
                ShowToast("Щелчок есть, но электричество отключено (проверь щиток)");
            }
            state.Emit("light:toggle", roomKey);
        }

        public void ToggleBreakerDoor()
        {
            state.breakerDoorOpen = !state.breakerDoorOpen;
            audioEngine?.PlaySoftDoor(state.breakerDoorOpen);
            state.Emit("breaker:door", state.breakerDoorOpen);
        }

        public void ToggleMainBreaker()
        {
            if (!state.breakerDoorOpen)
            {
                ShowToast("Сначала откройте дверцу электрощитка");
                return;
            }

            state.powerOn = !state.powerOn;
            audioEngine?.PlayBreakerClunk(state.powerOn);
            audioEngine?.SetPowerHum(state.powerOn);

            if (!state.powerOn && state.microwave.running)
            {
                state.microwave.running = false;
                audioEngine?.SetMicrowaveHum(false);
            }

            UpdateAllLights();
            UpdateMicrowaveDisplay();
            state.Emit("power:toggle", state.powerOn);
            ShowToast(state.powerOn ? "Питание восстановлено" : "Электричество в квартире отключено");
        }

        public void InteractFrontDoorHandle()
        {
            if (state.doorLocked)
            {
                audioEngine?.PlayDoorRattle();
                ShowToast("Дверь заперта на ночную задвижку");
                state.Emit("door:rattle");
                return;
            }
            state.doorCracked = !state.doorCracked;
            audioEngine?.PlaySoftDoor(state.doorCracked);
            state.Emit("door:crack", state.doorCracked);
        }

        public void ToggleDeadbolt()
        {
            if (state.doorCracked && !state.doorLocked)
            {
                ShowToast("Сначала плотно закройте входную дверь");
                return;
            }
            state.doorLocked = !state.doorLocked;
            audioEngine?.PlayDeadbolt(state.doorLocked);
            state.Emit("door:lock", state.doorLocked);
        }

        public void TryEnterPeephole()
        {
            if (state.doorCracked)
            {
                ShowToast("Сначала закройте дверь, чтобы посмотреть в глазок");
                return;
            }
            EnterPeephole();
        }

        public void EnterPeephole()
        {
            if (state.inPeephole) return;
            state.inPeephole = true;
            playerController?.ResetPeepholeOffset();
            ClearHover();
            hud?.SetPeepholeVisible(true);
            hud?.SetCrosshairVisible(false);
            hud?.HideInteractCard();
            playerController?.ApplyPeepholeFov(true);
            lightingController?.SetPeepholeLensEffect(true);
            audioEngine?.PlaySoftDoor(true);
            state.Emit("peephole:enter");
        }

        public void ExitPeephole()
        {
            if (!state.inPeephole) return;
            state.inPeephole = false;
            hud?.SetPeepholeVisible(false);
            if (playerController != null && playerController.isLocked)
            {
                hud?.SetCrosshairVisible(true);
            }
            playerController?.ApplyPeepholeFov(false);
            lightingController?.SetPeepholeLensEffect(false);
            audioEngine?.PlaySoftDoor(false);
            state.Emit("peephole:exit");
        }

        public void RingDoorbell(Transform btn, float restLocalZ)
        {
            AnimateButtonPush(btn, restLocalZ);
            if (!state.powerOn)
            {
                audioEngine?.PlaySwitchClick(false);
                ShowToast("Звонок не работает без электричества");
                return;
            }
            state.doorbellCount += 1;
            audioEngine?.PlayDoorbell();
            state.Emit("doorbell:ring", state.doorbellCount);
        }

        public void SetWindowMode(WindowMode mode)
        {
            if (state.windowMode == mode) return;
            state.windowMode = mode;
            audioEngine?.PlayWindowHandle(mode);
            audioEngine?.SetWindLevel(mode);
            state.Emit("window:mode", mode);
        }

        public void ToggleDeskLamp()
        {
            state.lights.desk = !state.lights.desk;
            audioEngine?.PlaySwitchClick(state.lights.desk);
            UpdateAllLights();
            if (!state.powerOn)
            {
                ShowToast("Нет электричества (проверь щиток)");
            }
            state.Emit("deskLamp:toggle", state.lights.desk);
        }

        public void ToggleWardrobe()
        {
            state.wardrobeOpen = !state.wardrobeOpen;
            audioEngine?.PlaySoftDoor(state.wardrobeOpen);
            state.Emit("wardrobe:toggle", state.wardrobeOpen);
        }

        public void ToggleBasinPlug(string key)
        {
            WaterBasinState b = state.GetBasin(key);
            if (b == null) return;
            b.plugged = !b.plugged;
            audioEngine?.PlayPlugSound(b.plugged);
            UpdateWaterAudio();
            state.Emit("water:plug", key);
        }

        public void ToggleKitchenFaucet()
        {
            state.FaucetOn = !state.FaucetOn;
            UpdateWaterAudio();
            audioEngine?.PlaySwitchClick(state.FaucetOn);
            state.Emit("kitchen:faucet", state.FaucetOn);
        }

        public void ToggleKitchenCabinet(string id)
        {
            bool open = false;
            if (id == "underSink")
            {
                state.kitchenCabinets.underSink = !state.kitchenCabinets.underSink;
                open = state.kitchenCabinets.underSink;
            }
            else if (id == "upperLeft")
            {
                state.kitchenCabinets.upperLeft = !state.kitchenCabinets.upperLeft;
                open = state.kitchenCabinets.upperLeft;
            }
            else if (id == "upperRight")
            {
                state.kitchenCabinets.upperRight = !state.kitchenCabinets.upperRight;
                open = state.kitchenCabinets.upperRight;
            }
            audioEngine?.PlaySoftDoor(open);
            state.Emit("kitchen:cabinet", id);
        }

        public void ToggleKitchenDrawer(int index)
        {
            if (index < 0 || index >= state.kitchenDrawers.Length) return;
            state.kitchenDrawers[index] = !state.kitchenDrawers[index];
            audioEngine?.PlayDrawerSlide(state.kitchenDrawers[index]);
            state.Emit("kitchen:drawer", index);
        }

        public void ToggleFridge()
        {
            state.fridgeOpen = !state.fridgeOpen;
            audioEngine?.PlaySoftDoor(state.fridgeOpen);
            UpdateAllLights();
            state.Emit("fridge:toggle", state.fridgeOpen);
        }

        public void ToggleMicrowaveDoor()
        {
            state.microwave.doorOpen = !state.microwave.doorOpen;
            if (state.microwave.doorOpen && state.microwave.running)
            {
                state.microwave.running = false;
                audioEngine?.SetMicrowaveHum(false);
            }
            audioEngine?.PlaySoftDoor(state.microwave.doorOpen);
            UpdateAllLights();
            UpdateMicrowaveDisplay();
            state.Emit("microwave:door", state.microwave.doorOpen);
        }

        public void PressMicrowaveButton(string label, Transform btn, float restLocalZ)
        {
            AnimateButtonPush(btn, restLocalZ);
            if (!state.powerOn)
            {
                audioEngine?.PlaySwitchClick(false);
                ShowToast("Нет электричества (проверь щиток)");
                return;
            }

            if (label == "+10с") AddMicrowaveTime(10);
            else if (label == "+30с") AddMicrowaveTime(30);
            else if (label == "+1м") AddMicrowaveTime(60);
            else if (label == "СТАРТ")
            {
                if (state.microwave.doorOpen)
                {
                    audioEngine?.PlayMicrowaveBeep(520f, 0.14f);
                    ShowToast("Закройте дверцу микроволновки перед запуском");
                    return;
                }
                if (state.microwave.timeSeconds <= 0) state.microwave.timeSeconds = 30;
                state.microwave.doneFlash = false;
                state.microwave.running = true;
                audioEngine?.PlayMicrowaveBeep(2100f);
                audioEngine?.SetMicrowaveHum(true);
                UpdateAllLights();
                UpdateMicrowaveDisplay();
                state.Emit("microwave:start", state.microwave.timeSeconds);
            }
            else if (label == "СТОП")
            {
                if (state.microwave.running)
                {
                    state.microwave.running = false;
                    audioEngine?.SetMicrowaveHum(false);
                }
                else
                {
                    state.microwave.timeSeconds = 0;
                    state.microwave.doneFlash = false;
                }
                audioEngine?.PlayMicrowaveBeep(1350f);
                UpdateAllLights();
                UpdateMicrowaveDisplay();
                state.Emit("microwave:stop", state.microwave.timeSeconds);
            }
        }

        private void AddMicrowaveTime(int sec)
        {
            state.microwave.doneFlash = false;
            state.microwave.timeSeconds = Mathf.Min(599, state.microwave.timeSeconds + sec);
            audioEngine?.PlayMicrowaveBeep(1900f);
            UpdateMicrowaveDisplay();
            state.Emit("microwave:time", state.microwave.timeSeconds);
        }

        public void ToggleBathroomDoor()
        {
            state.bathroomDoorOpen = !state.bathroomDoorOpen;
            audioEngine?.PlaySoftDoor(state.bathroomDoorOpen);
            state.Emit("bathroom:door", state.bathroomDoorOpen);
        }

        public void ToggleBathFaucet()
        {
            state.BathFaucetOn = !state.BathFaucetOn;
            SyncBathShowerVisual();
            UpdateWaterAudio();
            audioEngine?.PlaySwitchClick(state.BathFaucetOn);
            state.Emit("bath:faucet", state.BathFaucetOn);
        }

        public void ToggleBathShowerMode()
        {
            state.bathShowerMode = !state.bathShowerMode;
            SyncBathShowerVisual();
            UpdateWaterAudio();
            audioEngine?.PlaySwitchClick(state.bathShowerMode);
            state.Emit("bath:showerMode", state.bathShowerMode);
        }

        private void SyncBathShowerVisual()
        {
            if (waterBasins == null) return;
            foreach (WaterBasin wb in waterBasins)
            {
                if (wb != null && wb.basinKey == "bath")
                {
                    wb.useAltStream = state.bathShowerMode;
                    break;
                }
            }
        }

        public void ToggleBathSinkFaucet()
        {
            state.BathSinkOn = !state.BathSinkOn;
            UpdateWaterAudio();
            audioEngine?.PlaySwitchClick(state.BathSinkOn);
            state.Emit("bath:sink", state.BathSinkOn);
        }

        public void ToggleToiletDoor()
        {
            state.toiletDoorOpen = !state.toiletDoorOpen;
            audioEngine?.PlaySoftDoor(state.toiletDoorOpen);
            state.Emit("toilet:door", state.toiletDoorOpen);
        }

        public void ToggleToiletLid()
        {
            state.toiletLidOpen = !state.toiletLidOpen;
            audioEngine?.PlaySoftDoor(state.toiletLidOpen);
            state.Emit("toilet:lid", state.toiletLidOpen);
        }

        public void TriggerToiletFlush()
        {
            if (state.toiletFlushing) return;
            state.toiletFlushing = true;
            _toiletFlushTimer = 2.6f;
            audioEngine?.PlayToiletFlush();
            state.Emit("toilet:flush");
            ShowToast("Шум сливающейся воды...");
        }

        public void ToggleToiletSinkFaucet()
        {
            state.ToiletSinkOn = !state.ToiletSinkOn;
            UpdateWaterAudio();
            audioEngine?.PlaySwitchClick(state.ToiletSinkOn);
            state.Emit("toilet:sink", state.ToiletSinkOn);
        }

        public void UpdateAllLights()
        {
            lightingController?.UpdateAllLights(state);
            hud?.SetPowerDot(state.powerOn);
        }

        public void UpdateMicrowaveDisplay()
        {
            microwaveController?.UpdateDisplay(state);
        }

        public void UpdateWaterAudio()
        {
            if (audioEngine == null) return;
            bool showerOn = state.BathFaucetOn && state.bathShowerMode;
            int activeCount =
                (state.FaucetOn ? 1 : 0) +
                (state.BathFaucetOn && !state.bathShowerMode ? 1 : 0) +
                (state.BathSinkOn ? 1 : 0) +
                (state.ToiletSinkOn ? 1 : 0);
            audioEngine.SetWaterRunning(activeCount);
            audioEngine.SetShowerRunning(showerOn);

            int drainingCount = 0;
            foreach (WaterBasinState b in state.AllBasins())
            {
                if (!b.plugged && b.level > 0.005f) drainingCount++;
            }
            _lastDrainingCount = drainingCount;
            audioEngine.SetWaterDraining(drainingCount);
        }

        public void AnimateButtonPush(Transform mesh, float restLocalZ)
        {
            if (mesh == null) return;
            _buttonPushes.RemoveAll(b => b.target == mesh);
            _buttonPushes.Add(new ButtonPushAnim
            {
                target = mesh,
                restLocalZ = restLocalZ,
                timer = 0.14f
            });
        }

        public void ShowToast(string text, float durationSec = 2.6f)
        {
            hud?.ShowToast(text, durationSec);
        }

        public static string FormatTime(int seconds)
        {
            int s = Mathf.Max(0, seconds);
            int m = s / 60;
            int rem = s % 60;
            return $"{m:00}:{rem:00}";
        }

        /* =========================================================================
         * ANIMATION LOOP
         * ========================================================================= */
        private void UpdateAnimations(float dt)
        {
            float LerpAngle(float a, float b, float speed) => Mathf.Lerp(a, b, Mathf.Clamp01(dt * speed));

            // 1. Plastic window (Z -> -Z reflection: Y and X angles invert, Z handle angle keeps sign)
            float targetSide = state.windowMode == WindowMode.Open ? -1.15f : 0f;
            float targetTilt = state.windowMode == WindowMode.Micro ? -0.16f : 0f;
            float targetHandle = state.windowMode == WindowMode.Micro ? Mathf.PI : (state.windowMode == WindowMode.Open ? Mathf.PI * 0.5f : 0f);

            _windowSideAngle = LerpAngle(_windowSideAngle, targetSide, 6f);
            _windowTiltAngle = LerpAngle(_windowTiltAngle, targetTilt, 7f);
            _windowHandleAngle = LerpAngle(_windowHandleAngle, targetHandle, 11f);

            if (windowSidePivot != null) windowSidePivot.localRotation = Quaternion.Euler(0f, _windowSideAngle * Mathf.Rad2Deg, 0f);
            if (windowTiltPivot != null) windowTiltPivot.localRotation = Quaternion.Euler(_windowTiltAngle * Mathf.Rad2Deg, 0f, 0f);
            if (windowHandlePivot != null) windowHandlePivot.localRotation = Quaternion.Euler(0f, 0f, _windowHandleAngle * Mathf.Rad2Deg);

            // 2. Front door, deadbolt, breaker door
            _frontDoorAngle = LerpAngle(_frontDoorAngle, state.doorCracked ? 0.38f : 0f, 6.5f);
            if (frontDoorPivot != null) frontDoorPivot.localRotation = Quaternion.Euler(0f, _frontDoorAngle * Mathf.Rad2Deg, 0f);

            _deadboltAngle = LerpAngle(_deadboltAngle, state.doorLocked ? 0f : Mathf.PI * 0.5f, 12f);
            if (deadboltKnob != null) deadboltKnob.localRotation = Quaternion.Euler(0f, 0f, _deadboltAngle * Mathf.Rad2Deg);

            _breakerDoorAngle = LerpAngle(_breakerDoorAngle, state.breakerDoorOpen ? 1.85f : 0f, 8f);
            if (breakerDoorPivot != null) breakerDoorPivot.localRotation = Quaternion.Euler(0f, _breakerDoorAngle * Mathf.Rad2Deg, 0f);

            // 3. Wardrobe door
            _wardrobeDoorAngle = LerpAngle(_wardrobeDoorAngle, state.wardrobeOpen ? 1.65f : 0f, 6.5f);
            if (wardrobeDoorPivot != null) wardrobeDoorPivot.localRotation = Quaternion.Euler(0f, _wardrobeDoorAngle * Mathf.Rad2Deg, 0f);

            // 4. Light switch rockers
            if (lightingController != null && lightingController.ceilingRigs != null)
            {
                foreach (CeilingLightRig rig in lightingController.ceilingRigs)
                {
                    if (rig.switchRocker == null) continue;
                    bool on = state.lights.Get(rig.key);
                    float targetRot = on ? 0.26f : -0.26f;
                    _switchAngles.TryGetValue(rig.key, out float cur);
                    cur = LerpAngle(cur, targetRot, 16f);
                    _switchAngles[rig.key] = cur;
                    rig.switchRocker.localRotation = Quaternion.Euler(cur * Mathf.Rad2Deg, 0f, 0f);
                }
            }

            // 5. Kitchen: fridge, under-sink, upper cabinets, 3 drawers
            _fridgeDoorAngle = LerpAngle(_fridgeDoorAngle, state.fridgeOpen ? 1.75f : 0f, 6.5f);
            if (fridgeDoorPivot != null) fridgeDoorPivot.localRotation = Quaternion.Euler(0f, _fridgeDoorAngle * Mathf.Rad2Deg, 0f);

            _underSinkAngle = LerpAngle(_underSinkAngle, state.kitchenCabinets.underSink ? 1.60f : 0f, 7f);
            if (underSinkDoorPivot != null) underSinkDoorPivot.localRotation = Quaternion.Euler(0f, _underSinkAngle * Mathf.Rad2Deg, 0f);

            _upperLeftAngle = LerpAngle(_upperLeftAngle, state.kitchenCabinets.upperLeft ? 1.55f : 0f, 7f);
            if (upperLeftDoorPivot != null) upperLeftDoorPivot.localRotation = Quaternion.Euler(0f, _upperLeftAngle * Mathf.Rad2Deg, 0f);

            _upperRightAngle = LerpAngle(_upperRightAngle, state.kitchenCabinets.upperRight ? -1.55f : 0f, 7f);
            if (upperRightDoorPivot != null) upperRightDoorPivot.localRotation = Quaternion.Euler(0f, _upperRightAngle * Mathf.Rad2Deg, 0f);

            if (kitchenDrawerTransforms != null)
            {
                for (int i = 0; i < kitchenDrawerTransforms.Length && i < 3; i++)
                {
                    if (kitchenDrawerTransforms[i] == null) continue;
                    float targetOff = state.kitchenDrawers[i] ? 0.36f : 0f;
                    _drawerOffsets[i] = LerpAngle(_drawerOffsets[i], targetOff, 8.5f);
                    Vector3 p = kitchenDrawerTransforms[i].localPosition;
                    p.z = kitchenDrawerRestZ - _drawerOffsets[i]; // Slides out toward -Z_unity (into kitchen)
                    kitchenDrawerTransforms[i].localPosition = p;
                }
            }

            // 6. Microwave
            _mwDoorAngle = LerpAngle(_mwDoorAngle, state.microwave.doorOpen ? 1.68f : 0f, 7.5f);
            if (microwaveController != null && microwaveController.doorPivot != null)
            {
                microwaveController.doorPivot.localRotation = Quaternion.Euler(0f, _mwDoorAngle * Mathf.Rad2Deg, 0f);
            }

            if (state.microwave.running && state.powerOn)
            {
                if (microwaveController != null && microwaveController.turntable != null)
                {
                    microwaveController.turntable.Rotate(0f, -dt * 1.45f * Mathf.Rad2Deg, 0f, Space.Self);
                }
                _mwTimerAccum += dt;
                if (_mwTimerAccum >= 1f)
                {
                    _mwTimerAccum -= 1f;
                    state.microwave.timeSeconds = Mathf.Max(0, state.microwave.timeSeconds - 1);
                    if (state.microwave.timeSeconds <= 0)
                    {
                        state.microwave.running = false;
                        state.microwave.doneFlash = true;
                        audioEngine?.SetMicrowaveHum(false);
                        audioEngine?.PlayMicrowaveDing();
                        UpdateAllLights();
                        ShowToast("Микроволновка: ДЗИНЬ! Готово");
                        state.Emit("microwave:done");
                    }
                    UpdateMicrowaveDisplay();
                    hud?.RefreshStateHud(state);
                }
            }

            // 7. Sanitary doors, toilet lid & flush, and 4 water basins
            _bathroomDoorAngle = LerpAngle(_bathroomDoorAngle, state.bathroomDoorOpen ? 1.48f : 0f, 6.5f);
            if (bathroomDoorPivot != null) bathroomDoorPivot.localRotation = Quaternion.Euler(0f, _bathroomDoorAngle * Mathf.Rad2Deg, 0f);

            // Toilet door opens inward left toward east wall X = -4.34 (-1.48 rad in Unity!)
            _toiletDoorAngle = LerpAngle(_toiletDoorAngle, state.toiletDoorOpen ? -1.48f : 0f, 6.5f);
            if (toiletDoorPivot != null) toiletDoorPivot.localRotation = Quaternion.Euler(0f, _toiletDoorAngle * Mathf.Rad2Deg, 0f);

            _toiletLidAngle = LerpAngle(_toiletLidAngle, state.toiletLidOpen ? 1.45f : 0f, 9f);
            if (toiletLidPivot != null) toiletLidPivot.localRotation = Quaternion.Euler(_toiletLidAngle * Mathf.Rad2Deg, 0f, 0f);

            if (state.toiletFlushing)
            {
                _toiletFlushTimer -= dt;
                if (toiletWaterTransform != null)
                {
                    Vector3 wp = toiletWaterTransform.localPosition;
                    wp.y = 0.35f - Mathf.Sin(Mathf.Max(0f, _toiletFlushTimer) * 4f) * 0.025f;
                    toiletWaterTransform.localPosition = wp;
                }
                if (_toiletFlushTimer <= 0f)
                {
                    state.toiletFlushing = false;
                    if (toiletWaterTransform != null)
                    {
                        Vector3 wp = toiletWaterTransform.localPosition;
                        wp.y = 0.35f;
                        toiletWaterTransform.localPosition = wp;
                    }
                    hud?.RefreshStateHud(state);
                }
            }

            if (waterBasins != null && waterBasins.Length > 0)
            {
                int drainingCount = 0;
                bool hudDirty = false;
                for (int i = 0; i < waterBasins.Length; i++)
                {
                    if (waterBasins[i] == null) continue;
                    waterBasins[i].TickBasin(state, dt, _elapsedTime, i, out bool isDraining, out bool bucketChanged);
                    if (isDraining) drainingCount++;
                    if (bucketChanged) hudDirty = true;
                }
                if (_lastDrainingCount != drainingCount)
                {
                    _lastDrainingCount = drainingCount;
                    audioEngine?.SetWaterDraining(drainingCount);
                }
                if (hudDirty) hud?.RefreshStateHud(state);
            }

            // 8. Button push animations
            for (int i = _buttonPushes.Count - 1; i >= 0; i--)
            {
                ButtonPushAnim b = _buttonPushes[i];
                b.timer -= dt;
                if (b.target == null || b.timer <= 0f)
                {
                    if (b.target != null)
                    {
                        Vector3 p = b.target.localPosition;
                        p.z = b.restLocalZ;
                        b.target.localPosition = p;
                    }
                    _buttonPushes.RemoveAt(i);
                }
                else
                {
                    float depth = Mathf.Sin((b.timer / 0.14f) * Mathf.PI) * 0.006f;
                    Vector3 p = b.target.localPosition;
                    p.z = b.restLocalZ + depth; // Pressed inward toward +Z_local
                    b.target.localPosition = p;
                    _buttonPushes[i] = b;
                }
            }

            // 9. Stairwell flickering bulb (active only in peephole or when front door cracked)
            _flickerTimer += dt;
            lightingController?.UpdateStairwellFlicker(state, _frontDoorAngle, _flickerTimer);

            // 10. Game clock (1 game minute = 18 real seconds)
            int prevMin = Mathf.FloorToInt(state.gameMinutes);
            state.gameMinutes += dt / 18f;
            if (Mathf.FloorToInt(state.gameMinutes) != prevMin)
            {
                hud?.SetClock(state.GetFormattedClock());
            }
        }
    }
}
