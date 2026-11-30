using System.IO;
using ApartmentSim.Core;
using UnityEditor;
using UnityEngine;

namespace ApartmentSim.EditorTools
{
    public static class ApartmentScreenshotVerifier
    {
        public static void CaptureHighResPreset(string presetName, string fileName, int width = 1280, int height = 720, bool turnOnAllRoomLights = false)
        {
            if (!DebugAPI.TryGetPresetTransform(presetName, out Vector3 pos, out Vector3 euler, out float fov))
            {
                Debug.LogError($"Unknown preset: {presetName}");
                return;
            }

            var game = Object.FindAnyObjectByType<ApartmentGame>();
            if (turnOnAllRoomLights && game != null && game.state != null && game.lightingController != null)
            {
                game.state.lights.hallway = true;
                game.state.lights.room = true;
                game.state.lights.kitchen = true;
                game.state.lights.bathroom = true;
                game.state.lights.toilet = true;
                game.state.lights.desk = true;
                game.lightingController.UpdateAllLights(game.state);
            }

            if (presetName == "peephole" && game != null && game.state != null && game.lightingController != null)
            {
                game.state.inPeephole = true;
                game.lightingController.UpdateStairwellFlicker(game.state, 0f, 0.5f);
            }

            CaptureAt(pos, euler, fov, fileName, width, height);

            if (presetName == "peephole" && game != null && game.state != null && game.lightingController != null)
            {
                game.state.inPeephole = false;
                game.lightingController.UpdateStairwellFlicker(game.state, 0f, 0.5f);
            }
        }

        public static void CaptureAt(Vector3 pos, Vector3 eulerDeg, float fov, string fileName, int width = 1280, int height = 720)
        {
            var cam = Camera.main;
            if (cam == null) cam = Object.FindAnyObjectByType<Camera>();
            if (cam == null)
            {
                Debug.LogError("No camera found for screenshot.");
                return;
            }

            Vector3 prevPos = cam.transform.position;
            Quaternion prevRot = cam.transform.rotation;
            float prevFov = cam.fieldOfView;
            RenderTexture prevRt = cam.targetTexture;

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 4
            };
            rt.Create();

            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.Euler(eulerDeg);
                cam.fieldOfView = fov;
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                string dir = Path.GetFullPath("Captures");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, fileName), tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = prevRt;
                cam.transform.position = prevPos;
                cam.transform.rotation = prevRot;
                cam.fieldOfView = prevFov;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
        }
    }
}
