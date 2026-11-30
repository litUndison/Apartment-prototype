using System;
using System.Collections.Generic;
using UnityEngine;

namespace ApartmentSim.Core
{
    public enum WindowMode
    {
        Closed,
        Micro,
        Open
    }

    [Serializable]
    public class LightStates
    {
        public bool hallway = true;
        public bool room = true;
        public bool kitchen = false;
        public bool bathroom = false;
        public bool toilet = false;
        public bool desk = true;

        public bool Get(string key)
        {
            return key switch
            {
                "hallway" => hallway,
                "room" => room,
                "kitchen" => kitchen,
                "bathroom" => bathroom,
                "toilet" => toilet,
                "desk" => desk,
                _ => false
            };
        }

        public void Set(string key, bool value)
        {
            switch (key)
            {
                case "hallway": hallway = value; break;
                case "room": room = value; break;
                case "kitchen": kitchen = value; break;
                case "bathroom": bathroom = value; break;
                case "toilet": toilet = value; break;
                case "desk": desk = value; break;
            }
        }
    }

    [Serializable]
    public class MicrowaveState
    {
        public bool doorOpen = false;
        public int timeSeconds = 0;
        public bool running = false;
        public bool doneFlash = false;
    }

    [Serializable]
    public class KitchenCabinetStates
    {
        public bool upperLeft = false;
        public bool upperRight = false;
        public bool underSink = false;
    }

    [Serializable]
    public class WaterBasinState
    {
        public string key;
        public bool faucetOn = false;
        public bool plugged = false;
        [Range(0f, 1f)] public float level = 0f;
    }

    /// <summary>
    /// Centralized apartment state and event bus mirroring js/state.js.
    /// Designed cleanly for Stage 1 and future Stages 2-6 extensions.
    /// </summary>
    public class ApartmentState : MonoBehaviour
    {
        private readonly Dictionary<string, List<Action<object>>> _listeners = new();

        [Header("Power & Breaker")]
        public bool powerOn = true;
        public bool breakerDoorOpen = false;

        [Header("Lighting")]
        public LightStates lights = new();

        [Header("Window & Front Door")]
        public WindowMode windowMode = WindowMode.Closed;
        public bool doorLocked = true;
        public bool doorCracked = false;
        public bool inPeephole = false;
        public int doorbellCount = 0;

        [Header("Microwave")]
        public MicrowaveState microwave = new();

        [Header("Kitchen")]
        public bool fridgeOpen = false;
        public KitchenCabinetStates kitchenCabinets = new();
        public bool[] kitchenDrawers = new bool[3];

        [Header("Main Room")]
        public bool wardrobeOpen = false;

        [Header("Sanitary")]
        public bool bathroomDoorOpen = false;
        public bool toiletDoorOpen = false;
        public bool toiletLidOpen = false;
        public bool toiletFlushing = false;

        [Header("Water Basins")]
        public WaterBasinState kitchenSink = new() { key = "kitchenSink" };
        public WaterBasinState bath = new() { key = "bath" };
        public WaterBasinState bathSink = new() { key = "bathSink" };
        public WaterBasinState toiletSink = new() { key = "toiletSink" };
        public bool bathShowerMode = false;

        [Header("Player & Game Clock")]
        public string playerRoom = "Прихожая";
        public float gameMinutes = 23f * 60f + 42f; // 23:42

        public bool FaucetOn
        {
            get => kitchenSink.faucetOn;
            set => kitchenSink.faucetOn = value;
        }

        public bool BathFaucetOn
        {
            get => bath.faucetOn;
            set => bath.faucetOn = value;
        }

        public float BathWaterLevel
        {
            get => bath.level;
            set => bath.level = Mathf.Clamp01(value);
        }

        public bool BathSinkOn
        {
            get => bathSink.faucetOn;
            set => bathSink.faucetOn = value;
        }

        public bool ToiletSinkOn
        {
            get => toiletSink.faucetOn;
            set => toiletSink.faucetOn = value;
        }

        public WaterBasinState GetBasin(string key)
        {
            return key switch
            {
                "kitchenSink" => kitchenSink,
                "bath" => bath,
                "bathSink" => bathSink,
                "toiletSink" => toiletSink,
                _ => null
            };
        }

        public IEnumerable<WaterBasinState> AllBasins()
        {
            yield return kitchenSink;
            yield return bath;
            yield return bathSink;
            yield return toiletSink;
        }

        public Action On(string eventName, Action<object> callback)
        {
            if (!_listeners.TryGetValue(eventName, out var list))
            {
                list = new List<Action<object>>();
                _listeners[eventName] = list;
            }
            list.Add(callback);
            return () => Off(eventName, callback);
        }

        public void Off(string eventName, Action<object> callback)
        {
            if (_listeners.TryGetValue(eventName, out var list))
            {
                list.Remove(callback);
            }
        }

        public void Emit(string eventName, object payload = null)
        {
            if (_listeners.TryGetValue(eventName, out var list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    list[i]?.Invoke(payload);
                }
            }

            if (_listeners.TryGetValue("*", out var anyList))
            {
                var wildcardPayload = new KeyValuePair<string, object>(eventName, payload);
                for (int i = 0; i < anyList.Count; i++)
                {
                    anyList[i]?.Invoke(wildcardPayload);
                }
            }
        }

        public string GetFormattedClock()
        {
            int total = Mathf.FloorToInt(gameMinutes) % (24 * 60);
            int h = total / 60;
            int m = total % 60;
            return $"{h:00}:{m:00}";
        }

        public string GetWindowModeSlug()
        {
            return windowMode switch
            {
                WindowMode.Closed => "closed",
                WindowMode.Micro => "micro",
                WindowMode.Open => "open",
                _ => "closed"
            };
        }
    }
}
