using System;
using System.Collections.Generic;
using ApartmentSim.Core;
using UnityEngine;

namespace ApartmentSim.Interactables
{
    public struct InteractAction
    {
        public string label;
        public bool disabled;
        public Action execute;
    }

    public struct InteractStatusDisplay
    {
        public bool showDot;
        public bool isOn;
        public string text;
    }

    public enum InteractKind
    {
        LightSwitch,
        BreakerDoor,
        BreakerSwitch,
        FrontDoorHandle,
        FrontDoorDeadbolt,
        FrontDoorPeephole,
        Doorbell,
        WindowHandle,
        DeskLamp,
        WardrobeDoor,
        BasinPlug,
        KitchenFaucet,
        KitchenUnderSink,
        KitchenDrawer,
        KitchenUpperCabinet,
        KitchenFridge,
        MicrowaveDoor,
        MicrowaveButton,
        BathroomDoor,
        BathFaucet,
        BathSinkFaucet,
        ToiletDoor,
        ToiletLid,
        ToiletFlush,
        ToiletSinkFaucet
    }

    /// <summary>
    /// Serialized multi-action interactable target supporting hover highlight and dynamic actions.
    /// </summary>
    public class InteractableTarget : MonoBehaviour
    {
        public string interactId;
        public string title;
        public InteractKind kind;
        public string stringParam;
        public int intParam;
        public Transform buttonVisualTransform;
        public float buttonRestLocalZ;
        public Renderer[] highlightRenderers;

        private struct SavedMatState
        {
            public Material mat;
            public bool hadEmissionKeyword;
            public Color savedEmission;
        }

        private readonly List<SavedMatState> _clonedMats = new();
        private bool _matsPrepared;
        private bool _highlighted;

        private void Awake()
        {
            PrepareHighlightMaterials();
        }

        private void PrepareHighlightMaterials()
        {
            if (_matsPrepared || highlightRenderers == null) return;
            _matsPrepared = true;

            var seen = new HashSet<Material>();
            foreach (Renderer r in highlightRenderers)
            {
                if (r == null) continue;
                Material[] mats = r.materials; // Clones materials per renderer like Three.js _uniqueHighlightMat
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null || !seen.Add(m)) continue;
                    bool hadEm = m.IsKeywordEnabled("_EMISSION");
                    Color em = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
                    _clonedMats.Add(new SavedMatState
                    {
                        mat = m,
                        hadEmissionKeyword = hadEm,
                        savedEmission = em
                    });
                }
            }
        }

        public void SetHighlighted(bool on)
        {
            if (!_matsPrepared) PrepareHighlightMaterials();
            if (_highlighted == on) return;
            _highlighted = on;

            Color highlightColor = new Color(0.431f, 0.278f, 0.078f, 1f) * 1.15f;
            for (int i = 0; i < _clonedMats.Count; i++)
            {
                SavedMatState s = _clonedMats[i];
                if (s.mat == null || !s.mat.HasProperty("_EmissionColor")) continue;

                if (on)
                {
                    s.hadEmissionKeyword = s.mat.IsKeywordEnabled("_EMISSION");
                    s.savedEmission = s.mat.GetColor("_EmissionColor");
                    _clonedMats[i] = s;
                    s.mat.EnableKeyword("_EMISSION");
                    s.mat.SetColor("_EmissionColor", s.savedEmission + highlightColor);
                }
                else
                {
                    s.mat.SetColor("_EmissionColor", s.savedEmission);
                    if (!s.hadEmissionKeyword) s.mat.DisableKeyword("_EMISSION");
                }
            }
        }

        public InteractStatusDisplay GetStatusDisplay(ApartmentGame game)
        {
            ApartmentState s = game.State;
            switch (kind)
            {
                case InteractKind.LightSwitch:
                    return DotOnly(s.powerOn && s.lights.Get(stringParam));
                case InteractKind.BreakerDoor:
                    return DotOnly(s.breakerDoorOpen);
                case InteractKind.BreakerSwitch:
                    return DotOnly(s.powerOn);
                case InteractKind.FrontDoorHandle:
                    return DotOnly(s.doorCracked);
                case InteractKind.FrontDoorDeadbolt:
                    return DotOnly(s.doorLocked);
                case InteractKind.FrontDoorPeephole:
                    return new InteractStatusDisplay { showDot = false, text = "Подъезд" };
                case InteractKind.Doorbell:
                    return DotOnly(s.powerOn);
                case InteractKind.WindowHandle:
                {
                    string modeText = s.windowMode switch
                    {
                        WindowMode.Micro => "Микро",
                        WindowMode.Open => "Открыто",
                        _ => string.Empty
                    };
                    return new InteractStatusDisplay
                    {
                        showDot = true,
                        isOn = s.windowMode != WindowMode.Closed,
                        text = modeText
                    };
                }
                case InteractKind.DeskLamp:
                    return DotOnly(s.powerOn && s.lights.desk);
                case InteractKind.WardrobeDoor:
                    return DotOnly(s.wardrobeOpen);
                case InteractKind.BasinPlug:
                {
                    WaterBasinState b = s.GetBasin(stringParam);
                    int pct = b != null ? Mathf.RoundToInt(b.level * 100f) : 0;
                    return new InteractStatusDisplay
                    {
                        showDot = true,
                        isOn = b != null && b.plugged,
                        text = pct > 0 ? $"{pct}%" : string.Empty
                    };
                }
                case InteractKind.KitchenFaucet:
                    return DotOnly(s.FaucetOn);
                case InteractKind.KitchenUnderSink:
                    return DotOnly(s.kitchenCabinets.underSink);
                case InteractKind.KitchenDrawer:
                    return DotOnly(s.kitchenDrawers[intParam]);
                case InteractKind.KitchenUpperCabinet:
                    return DotOnly(GetUpperCabOpen(s, stringParam));
                case InteractKind.KitchenFridge:
                    return DotOnly(s.fridgeOpen);
                case InteractKind.MicrowaveDoor:
                    return DotOnly(s.microwave.doorOpen);
                case InteractKind.MicrowaveButton:
                    return new InteractStatusDisplay
                    {
                        showDot = true,
                        isOn = s.powerOn && s.microwave.running,
                        text = s.powerOn ? ApartmentGame.FormatTime(s.microwave.timeSeconds) : string.Empty
                    };
                case InteractKind.BathroomDoor:
                    return DotOnly(s.bathroomDoorOpen);
                case InteractKind.BathFaucet:
                    return DotOnly(s.BathFaucetOn);
                case InteractKind.BathSinkFaucet:
                    return DotOnly(s.BathSinkOn);
                case InteractKind.ToiletDoor:
                    return DotOnly(s.toiletDoorOpen);
                case InteractKind.ToiletLid:
                    return DotOnly(s.toiletLidOpen);
                case InteractKind.ToiletFlush:
                    return DotOnly(!s.toiletFlushing);
                case InteractKind.ToiletSinkFaucet:
                    return DotOnly(s.ToiletSinkOn);
                default:
                    return new InteractStatusDisplay { showDot = false, text = string.Empty };
            }
        }

        private static InteractStatusDisplay DotOnly(bool isOn) => new()
        {
            showDot = true,
            isOn = isOn,
            text = string.Empty
        };

        public string GetStatus(ApartmentGame game)
        {
            ApartmentState s = game.State;
            return kind switch
            {
                InteractKind.LightSwitch => !s.powerOn ? "Нет сети" : (s.lights.Get(stringParam) ? "Свет ВКЛ" : "Свет ВЫКЛ"),
                InteractKind.BreakerDoor => s.breakerDoorOpen ? "Открыт" : "Закрыт",
                InteractKind.BreakerSwitch => s.powerOn ? "ВКЛ (220В)" : "ОБЕСТОЧЕНО",
                InteractKind.FrontDoorHandle => s.doorLocked ? "Заперта" : (s.doorCracked ? "Приоткрыта" : "Разблокирована"),
                InteractKind.FrontDoorDeadbolt => s.doorLocked ? "Заперто" : "Открыто",
                InteractKind.FrontDoorPeephole => "Подъезд",
                InteractKind.Doorbell => s.powerOn ? "Активен" : "Нет сети",
                InteractKind.WindowHandle => s.windowMode switch
                {
                    WindowMode.Closed => "Закрыто",
                    WindowMode.Micro => "Микропроветривание",
                    WindowMode.Open => "Открыто вбок",
                    _ => "Закрыто"
                },
                InteractKind.DeskLamp => !s.powerOn ? "Нет сети" : (s.lights.desk ? "Включена" : "Выключена"),
                InteractKind.WardrobeDoor => s.wardrobeOpen ? "Открыт" : "Закрыт",
                InteractKind.BasinPlug => GetBasinPlugStatus(s.GetBasin(stringParam)),
                InteractKind.KitchenFaucet => s.FaucetOn ? "Вода течёт" : "Закрыт",
                InteractKind.KitchenUnderSink => s.kitchenCabinets.underSink ? "Открыта" : "Закрыта",
                InteractKind.KitchenDrawer => s.kitchenDrawers[intParam] ? "Выдвинут" : "Закрыт",
                InteractKind.KitchenUpperCabinet => GetUpperCabOpen(s, stringParam) ? "Открыта" : "Закрыта",
                InteractKind.KitchenFridge => s.fridgeOpen ? "Открыт" : "Закрыт",
                InteractKind.MicrowaveDoor => s.microwave.doorOpen ? "Открыта" : "Закрыта",
                InteractKind.MicrowaveButton => !s.powerOn
                    ? "Нет сети"
                    : (s.microwave.running ? $"Работает {ApartmentGame.FormatTime(s.microwave.timeSeconds)}" : ApartmentGame.FormatTime(s.microwave.timeSeconds)),
                InteractKind.BathroomDoor => s.bathroomDoorOpen ? "Открыта" : "Закрыта",
                InteractKind.BathFaucet => s.BathFaucetOn
                    ? (s.bath.plugged ? "Набирается" : "Вода течёт")
                    : (s.BathWaterLevel > 0.02f ? "Есть вода" : "Закрыт"),
                InteractKind.BathSinkFaucet => s.BathSinkOn ? "Вода течёт" : "Выкл",
                InteractKind.ToiletDoor => s.toiletDoorOpen ? "Открыта" : "Закрыта",
                InteractKind.ToiletLid => s.toiletLidOpen ? "Открыта" : "Закрыта",
                InteractKind.ToiletFlush => s.toiletFlushing ? "Смыв..." : "Готов",
                InteractKind.ToiletSinkFaucet => s.ToiletSinkOn ? "Вода течёт" : "Выкл",
                _ => string.Empty
            };
        }

        public List<InteractAction> GetActions(ApartmentGame game)
        {
            ApartmentState s = game.State;
            var list = new List<InteractAction>(3);

            switch (kind)
            {
                case InteractKind.LightSwitch:
                    list.Add(new InteractAction
                    {
                        label = s.lights.Get(stringParam) ? "Выключить свет" : "Включить свет",
                        execute = () => game.ToggleRoomLight(stringParam)
                    });
                    break;

                case InteractKind.BreakerDoor:
                    list.Add(new InteractAction
                    {
                        label = s.breakerDoorOpen ? "Закрыть щиток" : "Открыть щиток",
                        execute = () => game.ToggleBreakerDoor()
                    });
                    break;

                case InteractKind.BreakerSwitch:
                    list.Add(new InteractAction
                    {
                        label = s.powerOn ? "Выключить рубильник" : "Включить рубильник",
                        execute = () => game.ToggleMainBreaker()
                    });
                    break;

                case InteractKind.FrontDoorHandle:
                    list.Add(new InteractAction
                    {
                        label = s.doorCracked ? "Закрыть дверь" : (s.doorLocked ? "Подёргать ручку (заперто)" : "Приоткрыть дверь"),
                        execute = () => game.InteractFrontDoorHandle()
                    });
                    break;

                case InteractKind.FrontDoorDeadbolt:
                    list.Add(new InteractAction
                    {
                        label = s.doorLocked ? "Открыть задвижку" : "Запереть на задвижку",
                        execute = () => game.ToggleDeadbolt()
                    });
                    break;

                case InteractKind.FrontDoorPeephole:
                    list.Add(new InteractAction
                    {
                        label = "Посмотреть в глазок",
                        execute = () => game.TryEnterPeephole()
                    });
                    break;

                case InteractKind.Doorbell:
                    list.Add(new InteractAction
                    {
                        label = "Проверить звонок «Динь-дон»",
                        execute = () => game.RingDoorbell(buttonVisualTransform, buttonRestLocalZ)
                    });
                    break;

                case InteractKind.WindowHandle:
                    list.Add(new InteractAction
                    {
                        label = "Закрыть окно",
                        disabled = s.windowMode == WindowMode.Closed,
                        execute = () => game.SetWindowMode(WindowMode.Closed)
                    });
                    list.Add(new InteractAction
                    {
                        label = "Микропроветривание (откинуть сверху)",
                        disabled = s.windowMode == WindowMode.Micro,
                        execute = () => game.SetWindowMode(WindowMode.Micro)
                    });
                    list.Add(new InteractAction
                    {
                        label = "Открыть полностью вбок",
                        disabled = s.windowMode == WindowMode.Open,
                        execute = () => game.SetWindowMode(WindowMode.Open)
                    });
                    break;

                case InteractKind.DeskLamp:
                    list.Add(new InteractAction
                    {
                        label = s.lights.desk ? "Выключить лампу" : "Включить лампу",
                        execute = () => game.ToggleDeskLamp()
                    });
                    break;

                case InteractKind.WardrobeDoor:
                    list.Add(new InteractAction
                    {
                        label = s.wardrobeOpen ? "Закрыть дверцу шкафа" : "Открыть шкаф",
                        execute = () => game.ToggleWardrobe()
                    });
                    break;

                case InteractKind.BasinPlug:
                {
                    WaterBasinState b = s.GetBasin(stringParam);
                    list.Add(new InteractAction
                    {
                        label = b != null && b.plugged ? "Вынуть пробку" : "Заткнуть слив",
                        execute = () => game.ToggleBasinPlug(stringParam)
                    });
                    break;
                }

                case InteractKind.KitchenFaucet:
                    list.Add(new InteractAction
                    {
                        label = s.FaucetOn ? "Закрыть кран" : "Открыть воду",
                        execute = () => game.ToggleKitchenFaucet()
                    });
                    break;

                case InteractKind.KitchenUnderSink:
                    list.Add(new InteractAction
                    {
                        label = s.kitchenCabinets.underSink ? "Закрыть тумбу" : "Открыть тумбу",
                        execute = () => game.ToggleKitchenCabinet("underSink")
                    });
                    break;

                case InteractKind.KitchenDrawer:
                    list.Add(new InteractAction
                    {
                        label = s.kitchenDrawers[intParam] ? "Задвинуть ящик" : "Выдвинуть ящик",
                        execute = () => game.ToggleKitchenDrawer(intParam)
                    });
                    break;

                case InteractKind.KitchenUpperCabinet:
                    list.Add(new InteractAction
                    {
                        label = GetUpperCabOpen(s, stringParam) ? "Закрыть полку" : "Открыть полку",
                        execute = () => game.ToggleKitchenCabinet(stringParam)
                    });
                    break;

                case InteractKind.KitchenFridge:
                    list.Add(new InteractAction
                    {
                        label = s.fridgeOpen ? "Закрыть холодильник" : "Открыть холодильник",
                        execute = () => game.ToggleFridge()
                    });
                    break;

                case InteractKind.MicrowaveDoor:
                    list.Add(new InteractAction
                    {
                        label = s.microwave.doorOpen ? "Закрыть дверцу" : "Открыть дверцу",
                        execute = () => game.ToggleMicrowaveDoor()
                    });
                    break;

                case InteractKind.MicrowaveButton:
                    list.Add(new InteractAction
                    {
                        label = $"Нажать «{stringParam}»",
                        execute = () => game.PressMicrowaveButton(stringParam, buttonVisualTransform, buttonRestLocalZ)
                    });
                    break;

                case InteractKind.BathroomDoor:
                    list.Add(new InteractAction
                    {
                        label = s.bathroomDoorOpen ? "Закрыть дверь" : "Открыть дверь",
                        execute = () => game.ToggleBathroomDoor()
                    });
                    break;

                case InteractKind.BathFaucet:
                    list.Add(new InteractAction
                    {
                        label = s.BathFaucetOn ? "Выключить воду" : "Включить воду в ванне",
                        execute = () => game.ToggleBathFaucet()
                    });
                    list.Add(new InteractAction
                    {
                        label = s.bathShowerMode ? "Выход: Лейка → Кран" : "Выход: Кран → Лейка",
                        execute = () => game.ToggleBathShowerMode()
                    });
                    break;

                case InteractKind.BathSinkFaucet:
                    list.Add(new InteractAction
                    {
                        label = s.BathSinkOn ? "Закрыть кран" : "Открыть кран",
                        execute = () => game.ToggleBathSinkFaucet()
                    });
                    break;

                case InteractKind.ToiletDoor:
                    list.Add(new InteractAction
                    {
                        label = s.toiletDoorOpen ? "Закрыть дверь" : "Открыть дверь",
                        execute = () => game.ToggleToiletDoor()
                    });
                    break;

                case InteractKind.ToiletLid:
                    list.Add(new InteractAction
                    {
                        label = s.toiletLidOpen ? "Закрыть крышку" : "Открыть крышку",
                        execute = () => game.ToggleToiletLid()
                    });
                    break;

                case InteractKind.ToiletFlush:
                    list.Add(new InteractAction
                    {
                        label = "Смыть воду",
                        disabled = s.toiletFlushing,
                        execute = () => game.TriggerToiletFlush()
                    });
                    break;

                case InteractKind.ToiletSinkFaucet:
                    list.Add(new InteractAction
                    {
                        label = s.ToiletSinkOn ? "Закрыть кран" : "Открыть кран",
                        execute = () => game.ToggleToiletSinkFaucet()
                    });
                    break;
            }

            return list;
        }

        private static string GetBasinPlugStatus(WaterBasinState b)
        {
            if (b == null) return "Открыт";
            int pct = Mathf.RoundToInt(b.level * 100f);
            string plugText = b.plugged ? "Заткнут" : "Открыт";
            return pct > 0 ? $"{plugText} ({pct}%)" : plugText;
        }

        private static bool GetUpperCabOpen(ApartmentState s, string key)
        {
            return key == "upperLeft" ? s.kitchenCabinets.upperLeft : s.kitchenCabinets.upperRight;
        }
    }
}
