using System;
using System.Collections.Generic;
using UnityEngine;

namespace ApartmentSim.Core
{
    /// <summary>
    /// Debug API mirroring window.__debug from js/main.js for automated verification and camera presets.
    /// </summary>
    public static class DebugAPI
    {
        private struct PresetEntry
        {
            public float x, y, threeZ, threeYawRad, threePitchRad;
        }

        private static readonly Dictionary<string, PresetEntry> Presets = new()
        {
            ["corridor"]        = new PresetEntry { x = -2.55f, y = 1.32f, threeZ =  1.32f, threeYawRad = Mathf.PI / 2f - 0.05f, threePitchRad = -0.32f },
            ["kitchen"]         = new PresetEntry { x = -2.73f, y = 1.56f, threeZ =  0.28f, threeYawRad = 0f,                    threePitchRad = -0.02f },
            ["kitchen_drawers"] = new PresetEntry { x = -2.72f, y = 0.56f, threeZ = -1.95f, threeYawRad = 0f,                    threePitchRad = -0.14f },
            ["bathroom"]        = new PresetEntry { x = -4.58f, y = 1.54f, threeZ =  0.25f, threeYawRad = 0.62f,                 threePitchRad = -0.32f },
            ["toilet"]          = new PresetEntry { x = -4.72f, y = 1.52f, threeZ =  2.15f, threeYawRad = 2.18f,                 threePitchRad = -0.34f },
            ["window"]          = new PresetEntry { x =  1.20f, y = 1.62f, threeZ = -2.55f, threeYawRad = 0f,                    threePitchRad = -0.08f },
            ["outside"]         = new PresetEntry { x =  1.20f, y = 1.95f, threeZ = -4.35f, threeYawRad = 0f,                    threePitchRad = -0.26f },
            ["desk"]            = new PresetEntry { x =  2.00f, y = 1.48f, threeZ = -1.55f, threeYawRad = -Mathf.PI / 2f,        threePitchRad = -0.26f }
        };

        public static void SetView(float unityX, float unityY, float unityZ, float unityYawDeg = 0f, float unityPitchDeg = 0f)
        {
            ApartmentGame game = ApartmentGame.Instance;
            if (game == null) return;

            if (game.state.inPeephole) game.ExitPeephole();
            game.UnlockPointer();
            game.hud?.SetMenuVisible(false, true);
            game.hud?.SetHudTopVisible(true);
            game.hud?.SetCrosshairVisible(false);

            game.playerController?.SetDebugCamera(new Vector3(unityX, unityY, unityZ), unityYawDeg, unityPitchDeg);
        }

        public static void SetViewThreeJS(float x, float y, float threeZ, float threeYawRad = 0f, float threePitchRad = 0f)
        {
            SetView(x, y, -threeZ, -threeYawRad * Mathf.Rad2Deg, -threePitchRad * Mathf.Rad2Deg);
        }

        public static bool Preset(string name)
        {
            ApartmentGame game = ApartmentGame.Instance;
            if (game == null) return false;

            if (name == "peephole")
            {
                game.playerController?.ClearDebugCamera();
                game.UnlockPointer();
                game.hud?.SetMenuVisible(false, true);
                game.hud?.SetHudTopVisible(true);
                game.EnterPeephole();
                game.playerController?.UpdateCameraTransform();
                return true;
            }

            if (!Presets.TryGetValue(name, out PresetEntry p))
            {
                throw new ArgumentException($"Unknown camera preset: {name}");
            }

            SetViewThreeJS(p.x, p.y, p.threeZ, p.threeYawRad, p.threePitchRad);
            return true;
        }

        public static void SetLight(string room, bool on)
        {
            ApartmentGame game = ApartmentGame.Instance;
            if (game == null) return;

            if (room == "all")
            {
                game.state.lights.hallway = on;
                game.state.lights.room = on;
                game.state.lights.kitchen = on;
                game.state.lights.bathroom = on;
                game.state.lights.toilet = on;
                game.state.lights.desk = on;
            }
            else
            {
                game.state.lights.Set(room, on);
            }

            game.UpdateAllLights();
            game.hud?.RefreshStateHud(game.state);
        }

        public static string GetStateJson()
        {
            ApartmentGame game = ApartmentGame.Instance;
            if (game == null || game.state == null) return "{}";
            return JsonUtility.ToJson(game.state, true);
        }

        /// <summary>
        /// Returns Unity world camera pos and euler for a preset even in Edit Mode.
        /// </summary>
        public static bool TryGetPresetTransform(string name, out Vector3 pos, out Vector3 eulerDeg, out float fov)
        {
            if (name == "peephole")
            {
                pos = new Vector3(-2.70f, 1.56f, -3.31f);
                eulerDeg = new Vector3(0f, 180f, 0f);
                fov = 114f;
                return true;
            }
            if (Presets.TryGetValue(name, out PresetEntry p))
            {
                pos = new Vector3(p.x, p.y, -p.threeZ);
                eulerDeg = new Vector3(-p.threePitchRad * Mathf.Rad2Deg, -p.threeYawRad * Mathf.Rad2Deg, 0f);
                fov = 68f;
                return true;
            }
            pos = Vector3.zero;
            eulerDeg = Vector3.zero;
            fov = 68f;
            return false;
        }
    }
}
