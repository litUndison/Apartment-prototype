using System;
using System.Collections.Generic;
using System.Text;
using ApartmentSim.Core;
using ApartmentSim.Interactables;
using ApartmentSim.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace ApartmentSim.UI
{
    /// <summary>
    /// UI Toolkit HUD & Menu controller mirroring index.html + css/style.css.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ApartmentHUD : MonoBehaviour
    {
        public UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _hudTop;
        private VisualElement _powerDot;
        private Label _roomName;
        private Label _clockDisplay;
        private VisualElement _crosshair;
        private VisualElement _interactCard;
        private Label _interactTitle;
        private VisualElement _interactStatusDot;
        private Label _interactStatus;
        private VisualElement _interactActions;
        private VisualElement _peepholeOverlay;
        private VisualElement _peepholeLens;
        private VisualElement _toastBox;
        private Label _toastLabel;
        private VisualElement _stateHud;
        private VisualElement _stateHudBody;
        private VisualElement _overlayMenu;
        private Button _btnStart;

        private float _toastTimer;
        private Texture2D _peepholeTex;
        private Action _onStartClicked;
        private bool _bound;

        public void Initialize(Action onStartClicked)
        {
            _onStartClicked = onStartClicked;
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null) return;

            _root = uiDocument.rootVisualElement;
            if (_root == null) return;

            _hudTop = _root.Q<VisualElement>("hud-top");
            _powerDot = _root.Q<VisualElement>("power-dot");
            _roomName = _root.Q<Label>("room-name");
            _clockDisplay = _root.Q<Label>("clock-display");
            _crosshair = _root.Q<VisualElement>("crosshair");
            _interactCard = _root.Q<VisualElement>("interact-card");
            _interactTitle = _root.Q<Label>("interact-title");
            _interactStatusDot = _root.Q<VisualElement>("interact-status-dot");
            _interactStatus = _root.Q<Label>("interact-status");
            _interactActions = _root.Q<VisualElement>("interact-actions");
            _peepholeOverlay = _root.Q<VisualElement>("peephole-overlay");
            _peepholeLens = _root.Q<VisualElement>("peephole-lens");
            _toastBox = _root.Q<VisualElement>("toast-box");
            _toastLabel = _root.Q<Label>("toast-label");
            _stateHud = _root.Q<VisualElement>("state-hud");
            _stateHudBody = _root.Q<VisualElement>("state-hud-body");
            _overlayMenu = _root.Q<VisualElement>("overlay-menu");
            _btnStart = _root.Q<Button>("btn-start");

            if (_peepholeTex == null) _peepholeTex = TextureFactory.PeepholeOverlay();
            if (_peepholeLens != null)
            {
                _peepholeLens.style.backgroundImage = new StyleBackground(_peepholeTex);
            }
            else if (_peepholeOverlay != null)
            {
                _peepholeOverlay.style.backgroundImage = new StyleBackground(_peepholeTex);
            }

            if (!_bound)
            {
                _bound = true;
                _root.RegisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
                if (_btnStart != null)
                {
                    _btnStart.clicked += () => _onStartClicked?.Invoke();
                }
            }
            UpdatePeepholeLensSize(_root.layout.width, _root.layout.height);

            SetMenuVisible(true, isResume: false);
            SetHudTopVisible(false);
            SetCrosshairVisible(false);
            HideInteractCard();
            SetPeepholeVisible(false);
            SetStateHudVisible(false);
            if (_toastBox != null) _toastBox.AddToClassList("hidden");
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && _toastBox != null)
                {
                    _toastBox.AddToClassList("hidden");
                }
            }
        }

        public void SetMenuVisible(bool visible, bool isResume)
        {
            if (_overlayMenu == null) return;
            _overlayMenu.EnableInClassList("hidden", !visible);
            if (_btnStart != null)
            {
                _btnStart.text = isResume ? "Вернуться в квартиру" : "Войти в квартиру";
            }
        }

        public void SetHudTopVisible(bool visible)
        {
            _hudTop?.EnableInClassList("hidden", !visible);
        }

        public void SetCrosshairVisible(bool visible)
        {
            _crosshair?.EnableInClassList("hidden", !visible);
        }

        public void SetCrosshairActive(bool active)
        {
            _crosshair?.EnableInClassList("active", active);
        }

        public void SetPowerDot(bool powerOn)
        {
            _powerDot?.EnableInClassList("no-power", !powerOn);
        }

        public void SetRoomName(string roomName)
        {
            if (_roomName != null) _roomName.text = roomName;
        }

        public void SetClock(string clockStr)
        {
            if (_clockDisplay != null) _clockDisplay.text = clockStr;
        }

        public void SetPeepholeVisible(bool visible)
        {
            _peepholeOverlay?.EnableInClassList("hidden", !visible);
            if (visible && _root != null)
            {
                UpdatePeepholeLensSize(_root.layout.width, _root.layout.height);
            }
        }

        private void OnRootGeometryChanged(GeometryChangedEvent evt)
        {
            UpdatePeepholeLensSize(evt.newRect.width, evt.newRect.height);
        }

        private void UpdatePeepholeLensSize(float width, float height)
        {
            if (_peepholeLens == null || float.IsNaN(width) || float.IsNaN(height) || width <= 1f || height <= 1f)
            {
                return;
            }
            float size = Mathf.Floor(Mathf.Min(width, height));
            _peepholeLens.style.width = size;
            _peepholeLens.style.height = size;
        }

        public void ShowToast(string message, float durationSec = 2.6f)
        {
            if (_toastBox == null || _toastLabel == null) return;
            _toastLabel.text = message;
            _toastBox.RemoveFromClassList("hidden");
            _toastTimer = durationSec;
        }

        public void ShowInteractCard(string title, InteractStatusDisplay status, List<InteractAction> actions, int selectedIdx)
        {
            if (_interactCard == null || _interactActions == null) return;

            _interactCard.RemoveFromClassList("hidden");
            if (_interactTitle != null) _interactTitle.text = title;
            UpdateInteractStatus(status);

            _interactActions.Clear();
            for (int i = 0; i < actions.Count; i++)
            {
                InteractAction act = actions[i];
                var row = new VisualElement();
                row.AddToClassList("interact-item");
                if (i == selectedIdx) row.AddToClassList("selected");
                if (act.disabled) row.AddToClassList("disabled");

                var keyBadge = new Label((i + 1).ToString());
                keyBadge.AddToClassList("action-key");

                var label = new Label(act.label);
                label.AddToClassList("action-label");

                row.Add(keyBadge);
                row.Add(label);
                _interactActions.Add(row);
            }
        }

        public void UpdateInteractStatus(InteractStatusDisplay status)
        {
            if (_interactStatusDot != null)
            {
                _interactStatusDot.EnableInClassList("hidden", !status.showDot);
                _interactStatusDot.EnableInClassList("on", status.showDot && status.isOn);
                _interactStatusDot.EnableInClassList("off", status.showDot && !status.isOn);
            }
            if (_interactStatus != null)
            {
                bool hasText = !string.IsNullOrEmpty(status.text);
                _interactStatus.text = status.text ?? string.Empty;
                _interactStatus.EnableInClassList("hidden", !hasText);
            }
        }

        public void HideInteractCard()
        {
            _interactCard?.AddToClassList("hidden");
        }

        public bool IsStateHudVisible => _stateHud != null && !_stateHud.ClassListContains("hidden");

        public void ToggleStateHud(ApartmentState state)
        {
            if (_stateHud == null) return;
            bool show = _stateHud.ClassListContains("hidden");
            _stateHud.EnableInClassList("hidden", !show);
            if (show) RefreshStateHud(state);
        }

        public void SetStateHudVisible(bool visible, ApartmentState state = null)
        {
            if (_stateHud == null) return;
            _stateHud.EnableInClassList("hidden", !visible);
            if (visible && state != null) RefreshStateHud(state);
        }

        public void RefreshStateHud(ApartmentState s)
        {
            if (_stateHudBody == null || _stateHud == null || _stateHud.ClassListContains("hidden") || s == null)
                return;

            string winModeLabel = s.windowMode switch
            {
                WindowMode.Micro => "Микро",
                WindowMode.Open => "Открыто",
                _ => string.Empty
            };

            string mwTime = ApartmentGame.FormatTime(s.microwave.timeSeconds);

            _stateHudBody.Clear();
            AddStateRow("Комната", s.playerRoom, "");
            AddStateDotsRow("Питание 220В", s.powerOn);
            AddStateDotsRow("Свет (Пр/Км/Кх/Вн/Тл)",
                s.powerOn && s.lights.hallway,
                s.powerOn && s.lights.room,
                s.powerOn && s.lights.kitchen,
                s.powerOn && s.lights.bathroom,
                s.powerOn && s.lights.toilet);
            AddStateDotsRow("Настольная лампа", s.powerOn && s.lights.desk);
            AddStateDotTextRow("Окно", s.windowMode != WindowMode.Closed, winModeLabel);
            AddStateDotsRow("Задвижка двери", s.doorLocked);
            AddStateDotsRow("Двери (Шк/Ван/Туал)", s.wardrobeOpen, s.bathroomDoorOpen, s.toiletDoorOpen);
            AddStateDotTextRow("СВЧ", s.powerOn && s.microwave.running, mwTime);
            AddStateDotsRow("Вода (Кх/Вн/РВ/РТ)", s.FaucetOn, s.BathFaucetOn, s.BathSinkOn, s.ToiletSinkOn);
            AddStateRow("Уровни (%)",
                $"{Pct(s.kitchenSink.level)}/{Pct(s.bath.level)}/{Pct(s.bathSink.level)}/{Pct(s.toiletSink.level)}", "");
            AddStateDotsRow("Холодильник", s.fridgeOpen);
        }

        private void AddStateRow(string key, string val, string valClass)
        {
            var row = new VisualElement();
            row.AddToClassList("state-row");

            var kLbl = new Label(key);
            kLbl.AddToClassList("state-key");

            var vLbl = new Label(val);
            vLbl.AddToClassList("state-val");
            if (!string.IsNullOrEmpty(valClass)) vLbl.AddToClassList(valClass);

            row.Add(kLbl);
            row.Add(vLbl);
            _stateHudBody.Add(row);
        }

        private void AddStateDotsRow(string key, params bool[] states)
        {
            var row = new VisualElement();
            row.AddToClassList("state-row");

            var kLbl = new Label(key);
            kLbl.AddToClassList("state-key");

            var dots = new VisualElement();
            dots.AddToClassList("state-dots-row");
            for (int i = 0; i < states.Length; i++)
            {
                dots.Add(CreateToggleDot(states[i]));
            }

            row.Add(kLbl);
            row.Add(dots);
            _stateHudBody.Add(row);
        }

        private void AddStateDotTextRow(string key, bool isOn, string val)
        {
            var row = new VisualElement();
            row.AddToClassList("state-row");

            var kLbl = new Label(key);
            kLbl.AddToClassList("state-key");

            var right = new VisualElement();
            right.AddToClassList("state-dots-row");
            right.Add(CreateToggleDot(isOn));

            if (!string.IsNullOrEmpty(val))
            {
                var vLbl = new Label(val);
                vLbl.AddToClassList("state-val");
                vLbl.AddToClassList("state-dot-item");
                right.Add(vLbl);
            }

            row.Add(kLbl);
            row.Add(right);
            _stateHudBody.Add(row);
        }

        private static VisualElement CreateToggleDot(bool isOn)
        {
            var dot = new VisualElement();
            dot.AddToClassList("toggle-dot");
            dot.AddToClassList("state-dot-item");
            dot.AddToClassList(isOn ? "on" : "off");
            return dot;
        }

        private static int Pct(float lvl) => Mathf.RoundToInt(lvl * 100f);
    }
}
