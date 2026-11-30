using System;
using System.Collections.Generic;
using System.IO;
using ApartmentSim.Audio;
using ApartmentSim.Core;
using ApartmentSim.Interactables;
using ApartmentSim.UI;
using ApartmentSim.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace ApartmentSim.EditorTools
{
    /// <summary>
    /// Builds the entire Stage 1 Apartment scene in Edit Mode (textures, materials, meshes,
    /// architecture, street, stairwell, URP lighting, interactables, water basins, player, UI)
    /// and saves Assets/Scenes/SampleScene.unity.
    /// </summary>
    public static class ApartmentSceneSetup
    {
        private const float CeilingH = 2.75f;
        private const string TexDir = "Assets/Textures";
        private const string MatDir = "Assets/Materials";
        private const string MeshDir = "Assets/Meshes";
        private const string FontDir = "Assets/Fonts";

        [MenuItem("Apartment/Rebuild Full Scene (Stage 1)")]
        public static void RebuildFullScene()
        {
            EnsureDir(TexDir);
            EnsureDir(MatDir);
            EnsureDir(MeshDir);

            // Reset to a clean scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Ensure TMP FontAssets exist
            TMP_FontAsset interTmp = EnsureTmpFontAsset("Inter", "Assets/Fonts/Inter.ttf");
            TMP_FontAsset monoTmp = EnsureTmpFontAsset("JetBrainsMono", "Assets/Fonts/JetBrainsMono.ttf");

            // 2. Generate & import procedural textures + meshes
            var textures = GenerateAllTextures();
            var meshes = GenerateAllMeshes();
            var mats = CreateAllMaterials(textures);

            // 3. Create root hierarchy containers
            var rootGame = new GameObject("ApartmentGame");
            var state = rootGame.AddComponent<ApartmentState>();
            var audioEngine = rootGame.AddComponent<ProceduralAudioEngine>();
            var lightingCtrl = rootGame.AddComponent<LightingController>();
            var colliderReg = rootGame.AddComponent<ColliderRegistry>();
            var playerCtrl = rootGame.AddComponent<FirstPersonController>();
            var game = rootGame.AddComponent<ApartmentGame>();

            game.state = state;
            game.audioEngine = audioEngine;
            game.lightingController = lightingCtrl;
            game.colliderRegistry = colliderReg;
            game.playerController = playerCtrl;

            var archRoot = new GameObject("Architecture");
            var furnitureRoot = new GameObject("StaticFurniture");
            var outsideRoot = new GameObject("OutsideAndStairwell");
            var lightsRoot = new GameObject("Lighting");
            var interactRoot = new GameObject("Interactables");

            // 4. Camera & Player Rig
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            cam.fieldOfView = 68f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None; // URP MSAA 4x is enabled on PC_RPAsset
            camData.renderShadows = true;
            playerCtrl.playerCamera = cam;
            camGo.transform.position = new Vector3(-2.72f, 1.66f, -2.35f);
            camGo.transform.rotation = Quaternion.Euler(2.865f, 14.324f, 0f);

            // 5. Global Volume & Environment Lighting
            SetupEnvironmentAndPostProcessing(lightsRoot.transform, mats);

            // 6. Build Architecture, Static Furniture, Street, Stairwell, Ceiling Lamps
            var ceilingRigs = new List<CeilingLightRig>();
            BuildApartmentGeometry(archRoot.transform, furnitureRoot.transform, lightsRoot.transform, colliderReg, mats, meshes, ceilingRigs, lightingCtrl);
            BuildOutsideAndStairwell(outsideRoot.transform, lightsRoot.transform, mats, meshes, lightingCtrl);

            // 7. Build All Interactables & Water Basins
            var waterBasins = new List<WaterBasin>();
            BuildHallAndRoomInteractables(interactRoot.transform, lightsRoot.transform, colliderReg, game, lightingCtrl, ceilingRigs, mats, meshes);
            BuildKitchenInteractables(interactRoot.transform, lightsRoot.transform, colliderReg, game, lightingCtrl, mats, meshes, waterBasins, monoTmp, interTmp);
            BuildSanitaryInteractables(interactRoot.transform, colliderReg, game, mats, meshes, waterBasins);

            lightingCtrl.ceilingRigs = ceilingRigs.ToArray();
            game.waterBasins = waterBasins.ToArray();

            // 8. Setup UI Toolkit HUD
            var uiGo = new GameObject("ApartmentHUD");
            var uiDoc = uiGo.AddComponent<UIDocument>();
            uiDoc.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/ApartmentPanelSettings.asset");
            uiDoc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ApartmentHUD.uxml");
            var hud = uiGo.AddComponent<ApartmentHUD>();
            hud.uiDocument = uiDoc;
            game.hud = hud;

            // 9. Initial sync in Edit Mode so Scene View / Game View preview matches runtime start
            lightingCtrl.UpdateAllLights(state);
            game.microwaveController?.UpdateDisplay(state);

            // 10. Save scene
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/SampleScene.unity");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ApartmentSceneSetup] Full Stage 1 scene rebuilt and saved to Assets/Scenes/SampleScene.unity");
        }

        private static void EnsureDir(string dir)
        {
            if (!AssetDatabase.IsValidFolder(dir))
            {
                string parent = Path.GetDirectoryName(dir)?.Replace("\\", "/");
                string name = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(parent))
                {
                    AssetDatabase.CreateFolder(parent, name);
                }
            }
        }

        private static TMP_FontAsset EnsureTmpFontAsset(string name, string ttfPath)
        {
            string assetPath = $"{FontDir}/{name}_TMP.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;

            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null) return null;

            var tmp = TMP_FontAsset.CreateFontAsset(font, 48, 5, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
            tmp.name = $"{name}_TMP";
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyzАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя0123456789:+-.,!?()[]/% ";
            tmp.TryAddCharacters(chars, out _);

            AssetDatabase.CreateAsset(tmp, assetPath);
            if (tmp.material != null)
            {
                tmp.material.name = $"{name}_TMP_Mat";
                AssetDatabase.AddObjectToAsset(tmp.material, tmp);
            }
            if (tmp.atlasTextures != null)
            {
                for (int i = 0; i < tmp.atlasTextures.Length; i++)
                {
                    if (tmp.atlasTextures[i] != null)
                    {
                        tmp.atlasTextures[i].name = $"{name}_TMP_Atlas_{i}";
                        AssetDatabase.AddObjectToAsset(tmp.atlasTextures[i], tmp);
                    }
                }
            }
            AssetDatabase.SaveAssets();
            return tmp;
        }

        /* =========================================================================
         * TEXTURES, MATERIALS & PROCEDURAL MESHES
         * ========================================================================= */

        private class TexSet
        {
            public Texture2D woodFloor, kitchenTiles, bathTiles, toiletTiles;
            public Texture2D wallpaperRoom, wallpaperHall, stairwellWall, rug, waterSurface, breakerWarning;
            public Texture2D softRadialGlow, softConeGlow;
        }

        private static TexSet GenerateAllTextures()
        {
            return new TexSet
            {
                woodFloor = SaveTex("WoodFloor", TextureFactory.WoodFloor(), true, false),
                kitchenTiles = SaveTex("KitchenTiles", TextureFactory.KitchenTiles(), true, false),
                bathTiles = SaveTex("BathTiles", TextureFactory.BathTiles(), true, false),
                toiletTiles = SaveTex("ToiletTiles", TextureFactory.ToiletTiles(), true, false),
                wallpaperRoom = SaveTex("WallpaperRoom", TextureFactory.Wallpaper("#7b7466", "#6b6457"), true, false),
                wallpaperHall = SaveTex("WallpaperHall", TextureFactory.Wallpaper("#6f746d", "#626861"), true, false),
                stairwellWall = SaveTex("StairwellWall", TextureFactory.StairwellWall(), true, false),
                rug = SaveTex("Rug", TextureFactory.Rug(), false, false),
                waterSurface = SaveTex("WaterSurface", TextureFactory.WaterSurface(), true, false),
                breakerWarning = SaveTex("BreakerWarning", TextureFactory.BreakerWarning(), false, true),
                softRadialGlow = SaveTex("SoftRadialGlow", TextureFactory.SoftRadialGlow(), false, true),
                softConeGlow = SaveTex("SoftConeGlow", TextureFactory.SoftConeGlow(), false, true)
            };
        }

        private static Texture2D SaveTex(string name, Texture2D tex, bool repeat, bool alphaTransparent)
        {
            string path = $"{TexDir}/{name}.png";
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            if (File.Exists(path))
            {
                byte[] existingBytes = File.ReadAllBytes(path);
                if (existingBytes.Length == png.Length)
                {
                    bool same = true;
                    for (int i = 0; i < png.Length; i++)
                    {
                        if (existingBytes[i] != png[i]) { same = false; break; }
                    }
                    if (same)
                    {
                        var cached = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                        if (cached != null) return cached;
                    }
                }
            }

            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.alphaIsTransparency = alphaTransparent;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private class MeshSet
        {
            public Mesh hemiShade, torusRim, torusPlugRing, coneOpen, lightCone, splashRing, treeCrown;
        }

        private static MeshSet GenerateAllMeshes()
        {
            return new MeshSet
            {
                hemiShade = SaveMesh("HemiShade", BuildHemisphereMesh(1f, 18, 10, 0.65f)),
                torusRim = SaveMesh("TorusRim", BuildTorusMesh(0.17f, 0.032f, 20, 10)),
                torusPlugRing = SaveMesh("TorusPlugRing", BuildTorusMesh(0.011f, 0.0025f, 14, 8)),
                coneOpen = SaveMesh("ConeOpen", BuildConeMesh(1f, 1f, 16, openEnded: true)),
                lightCone = SaveMesh("LightCone", BuildConeMesh(2.3f, 4.45f, 18, openEnded: true)),
                splashRing = SaveMesh("SplashRing", BuildFlatRingMesh(0.014f, 0.022f, 22)),
                treeCrown = SaveMesh("TreeCrown", BuildIcoSphereMesh(1f, 1))
            };
        }

        private static Mesh SaveMesh(string name, Mesh m)
        {
            string path = $"{MeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(m, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(m);
                return existing;
            }
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private class MatSet
        {
            public Material woodFloor, kitchenTiles, bathTiles, bathFloor, toiletTiles, toiletFloor, hallwayFloor;
            public Material roomWall, hallWall, kitchenWall, ceiling, trim, threshold;
            public Material darkWood, lightWood, fabric, blanket, pillow, rug, mousepad, radiator;
            public Material nightBg, moon, star, ownFacade, yardGround, asphalt, sidewalk, curb, stripe;
            public Material pole, lampBulb, lightCone, lightPool, trunk, foliage;
            public Material block, roofCap, warmWin, coolWin, dimWin, stairWall, stairFloor, stairCeil, neighborDoor, metal, stairBulb;
            public Material switchPlate, switchRocker, switchLed;
            public Material metalBox, breakerInner, breakerLever, breakerBody, breakerLed, warnSign, darkKnob;
            public Material doorWood, metalFrame, brass, peepLens, doorbellBody, doorbellGrille, doorbellBtn;
            public Material pvc, windowGlass, winHandle, lampMetal, lampShade, lampBulbDesk;
            public Material wardWood, wardInnerWood, chrome, boxCardboard;
            public Material cabBody, cabInner, cabFront, counter, steel, pipe, bottleBlue, bucketSlate, plateWhite, potSteel, foilRed;
            public Material ceramic, teaBox, cerealBox, spiceBox, fridgeBody, fridgeInner, fridgeGlass, milkWhite, jarGreen, innerLamp;
            public Material mwBody, mwCavity, mwGlass, mugRed, mwScreenBg;
            public Material enamel, woodDoor, vanity, mirror, tpPaper, toiletWater;
            public Material rubber, drainDark, waterStream, waterSurface, splashRing, splashFoam;
            public Material skyboxNight;
        }

        private static MatSet CreateAllMaterials(TexSet t)
        {
            var m = new MatSet
            {
                woodFloor = MakeLit("WoodFloor", Hex("#ffffff"), t.woodFloor, new Vector2(3, 4), 0.14f, 0f),
                kitchenTiles = MakeLit("KitchenTiles", Hex("#ffffff"), t.kitchenTiles, new Vector2(3, 4), 0.22f, 0f),
                bathTiles = MakeLit("BathTiles", Hex("#ffffff"), t.bathTiles, new Vector2(3, 3), 0.35f, 0.04f),
                bathFloor = MakeLit("BathFloor", Hex("#9ab0b8"), t.bathTiles, new Vector2(3, 3), 0.28f, 0f),
                toiletTiles = MakeLit("ToiletTiles", Hex("#ffffff"), t.toiletTiles, new Vector2(3, 2), 0.32f, 0.04f),
                toiletFloor = MakeLit("ToiletFloor", Hex("#a6a39a"), t.toiletTiles, new Vector2(3, 2), 0.24f, 0f),
                hallwayFloor = MakeLit("HallwayFloor", Hex("#b9aa96"), t.woodFloor, new Vector2(3, 4), 0.12f, 0f),

                roomWall = MakeLit("RoomWall", Hex("#ffffff"), t.wallpaperRoom, new Vector2(4, 2), 0.04f, 0f),
                hallWall = MakeLit("HallWall", Hex("#ffffff"), t.wallpaperHall, new Vector2(4, 2), 0.04f, 0f),
                kitchenWall = MakeLit("KitchenWall", Hex("#82887d"), null, Vector2.one, 0.08f, 0f),
                ceiling = MakeLit("Ceiling", Hex("#aba89f"), null, Vector2.one, 0.02f, 0f),
                trim = MakeLit("Trim", Hex("#453224"), null, Vector2.one, 0.18f, 0f),
                threshold = MakeLit("Threshold", Hex("#5c4635"), null, Vector2.one, 0.25f, 0.05f),

                darkWood = MakeLit("DarkWood", Hex("#4b3526"), null, Vector2.one, 0.18f, 0f),
                lightWood = MakeLit("LightWood", Hex("#7b5c42"), null, Vector2.one, 0.22f, 0f),
                fabric = MakeLit("Fabric", Hex("#394557"), null, Vector2.one, 0.05f, 0f),
                blanket = MakeLit("Blanket", Hex("#5c3636"), null, Vector2.one, 0.06f, 0f),
                pillow = MakeLit("Pillow", Hex("#c5bfb3"), null, Vector2.one, 0.08f, 0f),
                rug = MakeLit("Rug", Hex("#ffffff"), t.rug, Vector2.one, 0.02f, 0f),
                mousepad = MakeLit("Mousepad", Hex("#9b9384"), null, Vector2.one, 0.06f, 0f),
                radiator = MakeLit("Radiator", Hex("#bcbab2"), null, Vector2.one, 0.38f, 0.2f),

                nightBg = MakeUnlit("NightBg", Hex("#050912")),
                moon = MakeUnlit("Moon", Hex("#dbe8ff") * 1.35f),
                star = MakeUnlit("Star", Hex("#9ab3d6") * 1.15f),
                ownFacade = MakeLit("OwnFacade", Hex("#1b2029"), null, Vector2.one, 0.05f, 0f),
                yardGround = MakeLit("YardGround", Hex("#11151d"), null, Vector2.one, 0.04f, 0f),
                asphalt = MakeLit("Asphalt", Hex("#222733"), null, Vector2.one, 0.14f, 0f),
                sidewalk = MakeLit("Sidewalk", Hex("#323844"), null, Vector2.one, 0.10f, 0f),
                curb = MakeLit("Curb", Hex("#424856"), null, Vector2.one, 0.16f, 0f),
                stripe = MakeUnlit("Stripe", Hex("#9aa4b2")),

                pole = MakeLit("StreetPole", Hex("#262c34"), null, Vector2.one, 0.50f, 0.6f),
                lampBulb = MakeUnlit("StreetLampBulb", Hex("#ffd58f") * 2.4f),
                lightCone = MakeUnlitTransparent("LightCone", new Color(1f, 0.812f, 0.478f, 0.14f), t.softConeGlow, doubleSided: true, additive: true),
                lightPool = MakeUnlitTransparent("LightPool", new Color(1f, 0.792f, 0.459f, 0.22f), t.softRadialGlow, doubleSided: false, additive: true),
                trunk = MakeLit("TreeTrunk", Hex("#16120f"), null, Vector2.one, 0.05f, 0f),
                foliage = MakeLit("TreeFoliage", Hex("#0b1510"), null, Vector2.one, 0.05f, 0f),

                block = MakeLit("BuildingBlock", Hex("#0c111b"), null, Vector2.one, 0.05f, 0f),
                roofCap = MakeLit("BuildingRoofCap", Hex("#131a27"), null, Vector2.one, 0.10f, 0f),
                warmWin = MakeUnlit("WarmWindow", Hex("#ffd27d") * 1.45f),
                coolWin = MakeUnlit("CoolWindow", Hex("#8cc2f2") * 1.35f),
                dimWin = MakeUnlit("DimWindow", Hex("#182334")),

                stairWall = MakeLit("StairWall", Hex("#ffffff"), t.stairwellWall, new Vector2(2, 1), 0.06f, 0f),
                stairFloor = MakeLit("StairFloor", Hex("#3b3f42"), null, Vector2.one, 0.04f, 0f),
                stairCeil = MakeLit("StairCeil", Hex("#45494a"), null, Vector2.one, 0.04f, 0f),
                neighborDoor = MakeLit("NeighborDoor", Hex("#473329"), null, Vector2.one, 0.15f, 0f),
                metal = MakeLit("Metal", Hex("#565c63"), null, Vector2.one, 0.50f, 0.6f),
                stairBulb = MakeLit("StairBulb", Hex("#ffe0a8"), null, Vector2.one, 0.4f, 0f, Hex("#ffe0a8") * 2.0f),

                switchPlate = MakeLit("SwitchPlate", Hex("#d9d5ca"), null, Vector2.one, 0.45f, 0f),
                switchRocker = MakeLit("SwitchRocker", Hex("#e8e4da"), null, Vector2.one, 0.50f, 0f),
                switchLed = MakeUnlit("SwitchLed", Hex("#ff7324") * 3.0f),

                metalBox = MakeLit("BreakerBoxMetal", Hex("#676f78"), null, Vector2.one, 0.45f, 0.4f),
                breakerInner = MakeLit("BreakerInner", Hex("#2a2f36"), null, Vector2.one, 0.20f, 0f),
                breakerLever = MakeLit("BreakerLever", Hex("#ef4444"), null, Vector2.one, 0.60f, 0f),
                breakerBody = MakeLit("BreakerBody", Hex("#d4d8de"), null, Vector2.one, 0.50f, 0f),
                breakerLed = MakeLit("BreakerLed", Hex("#45e884"), null, Vector2.one, 0.4f, 0f, Hex("#45e884") * 2.2f),
                warnSign = MakeLitTransparent("BreakerWarnSign", Color.white, t.breakerWarning, 0.5f, 0f),
                darkKnob = MakeLit("DarkKnob", Hex("#1e2228"), null, Vector2.one, 0.40f, 0f),

                doorWood = MakeLit("FrontDoorWood", Hex("#3b2c23"), null, Vector2.one, 0.22f, 0f),
                metalFrame = MakeLit("FrontDoorFrame", Hex("#23262b"), null, Vector2.one, 0.40f, 0.4f),
                brass = MakeLit("Brass", Hex("#b69557"), null, Vector2.one, 0.65f, 0.72f),
                peepLens = MakeLit("PeepLens", Hex("#0b1017"), null, Vector2.one, 0.90f, 0.85f),
                doorbellBody = MakeLit("DoorbellBody", Hex("#e2e4e8"), null, Vector2.one, 0.55f, 0f),
                doorbellGrille = MakeLit("DoorbellGrille", Hex("#2b313a"), null, Vector2.one, 0.30f, 0f),
                doorbellBtn = MakeLit("DoorbellBtn", Hex("#38bdf8"), null, Vector2.one, 0.65f, 0.2f),

                pvc = MakeLit("WindowPVC", Hex("#e6e7e4"), null, Vector2.one, 0.58f, 0f),
                windowGlass = MakeLitTransparent("WindowGlass", new Color(0.537f, 0.702f, 0.851f, 0.14f), null, 0.65f, 0.05f, doubleSided: true),
                winHandle = MakeLit("WindowHandle", Hex("#f1f3f5"), null, Vector2.one, 0.65f, 0.15f),
                lampMetal = MakeLit("LampMetal", Hex("#262c34"), null, Vector2.one, 0.55f, 0.6f),
                lampShade = MakeLit("LampShade", Hex("#2c4b44"), null, Vector2.one, 0.50f, 0f, doubleSided: true),
                lampBulbDesk = MakeLit("DeskLampBulb", Hex("#fff3d4"), null, Vector2.one, 0.70f, 0f, Hex("#ffb347") * 2.4f),

                wardWood = MakeLit("WardrobeWood", Hex("#4f3828"), null, Vector2.one, 0.20f, 0f),
                wardInnerWood = MakeLit("WardrobeInnerWood", Hex("#3c2b1f"), null, Vector2.one, 0.10f, 0f),
                chrome = MakeLit("Chrome", Hex("#c8d0d8"), null, Vector2.one, 0.76f, 0.80f),
                boxCardboard = MakeLit("CardboardBox", Hex("#7a6552"), null, Vector2.one, 0.10f, 0f),

                cabBody = MakeLit("CabinetBody", Hex("#c9c3b8"), null, Vector2.one, 0.28f, 0f),
                cabInner = MakeLit("CabinetInner", Hex("#9c968b"), null, Vector2.one, 0.15f, 0f),
                cabFront = MakeLit("CabinetFront", Hex("#6f7d76"), null, Vector2.one, 0.42f, 0f),
                counter = MakeLit("Countertop", Hex("#454340"), null, Vector2.one, 0.48f, 0f),
                steel = MakeLit("Steel", Hex("#b7c0c8"), null, Vector2.one, 0.75f, 0.78f),
                pipe = MakeLit("PipePVC", Hex("#d6dadd"), null, Vector2.one, 0.50f, 0f),
                bottleBlue = MakeLit("BottleBlue", Hex("#3b82f6"), null, Vector2.one, 0.60f, 0f),
                bucketSlate = MakeLit("BucketSlate", Hex("#475569"), null, Vector2.one, 0.30f, 0f),
                plateWhite = MakeLit("PlateWhite", Hex("#ebeae4"), null, Vector2.one, 0.70f, 0f),
                potSteel = MakeLit("PotSteel", Hex("#8d99ae"), null, Vector2.one, 0.70f, 0.7f),
                foilRed = MakeLit("FoilRed", Hex("#b94a48"), null, Vector2.one, 0.30f, 0f),

                ceramic = MakeLit("Ceramic", Hex("#e6e4dc"), null, Vector2.one, 0.65f, 0f),
                teaBox = MakeLit("TeaBox", Hex("#3f7d58"), null, Vector2.one, 0.25f, 0f),
                cerealBox = MakeLit("CerealBox", Hex("#c27d38"), null, Vector2.one, 0.22f, 0f),
                spiceBox = MakeLit("SpiceBox", Hex("#8f4c42"), null, Vector2.one, 0.20f, 0f),
                fridgeBody = MakeLit("FridgeBody", Hex("#e3e7ea"), null, Vector2.one, 0.66f, 0.08f),
                fridgeInner = MakeLit("FridgeInner", Hex("#d9e4ec"), null, Vector2.one, 0.58f, 0f),
                fridgeGlass = MakeLitTransparent("FridgeGlass", new Color(0.667f, 0.816f, 0.902f, 0.55f), null, 0.85f, 0f, doubleSided: true),
                milkWhite = MakeLit("MilkCarton", Hex("#f1f5f9"), null, Vector2.one, 0.50f, 0f),
                jarGreen = MakeLit("JarGreen", Hex("#7cb342"), null, Vector2.one, 0.70f, 0f),
                innerLamp = MakeLit("FridgeInnerLamp", Hex("#e6f4ff"), null, Vector2.one, 0.5f, 0f, Hex("#99d6ff") * 0.8f),

                mwBody = MakeLit("MicrowaveBody", Hex("#262a31"), null, Vector2.one, 0.58f, 0.35f),
                mwCavity = MakeLit("MicrowaveCavity", Hex("#cbd0d6"), null, Vector2.one, 0.45f, 0f),
                mwGlass = MakeLitTransparent("MicrowaveGlass", new Color(0.055f, 0.075f, 0.094f, 0.55f), null, 0.88f, 0.3f, doubleSided: true),
                mugRed = MakeLit("MugRed", Hex("#b54b3c"), null, Vector2.one, 0.55f, 0f),
                mwScreenBg = MakeLit("MicrowaveScreenBg", Hex("#081410"), null, Vector2.one, 0.70f, 0f, Hex("#081410") * 1.4f),

                enamel = MakeLit("Enamel", Hex("#e6ecee"), null, Vector2.one, 0.66f, 0f),
                woodDoor = MakeLit("SanitaryDoor", Hex("#cbc7bd"), null, Vector2.one, 0.28f, 0f),
                vanity = MakeLit("Vanity", Hex("#dfe4e6"), null, Vector2.one, 0.45f, 0f),
                mirror = MakeLit("Mirror", Hex("#52646e"), null, Vector2.one, 0.78f, 0.68f),
                tpPaper = MakeLit("ToiletPaper", Hex("#f0eee8"), null, Vector2.one, 0.08f, 0f),
                toiletWater = MakeLitTransparent("ToiletWater", new Color(0.486f, 0.710f, 0.839f, 0.78f), null, 0.80f, 0.1f),

                rubber = MakeLit("Rubber", Hex("#262b33"), null, Vector2.one, 0.15f, 0f),
                drainDark = MakeLit("DrainDark", Hex("#1e2328"), null, Vector2.one, 0.30f, 0f),
                waterStream = MakeLitTransparent("WaterStream", new Color(0.667f, 0.847f, 1f, 0.65f), null, 0.85f, 0f),
                waterSurface = MakeLitTransparent("WaterSurface", new Color(0.384f, 0.663f, 0.820f, 0.72f), t.waterSurface, 0.88f, 0.18f, doubleSided: true, tiling: new Vector2(2, 2)),
                splashRing = MakeUnlitTransparent("SplashRing", new Color(0.875f, 0.957f, 1f, 0.7f), null, doubleSided: true),
                splashFoam = MakeUnlitTransparent("SplashFoam", new Color(0.918f, 0.973f, 1f, 0.65f), null, doubleSided: true),

                skyboxNight = MakeNightSkybox()
            };

            return m;
        }

        private static Material MakeNightSkybox()
        {
            string path = $"{MatDir}/NightSkybox.mat";
            var mat = new Material(Shader.Find("Skybox/Procedural"));
            mat.SetFloat("_SunDisk", 0f);
            mat.SetColor("_SkyTint", Hex("#040812"));
            mat.SetColor("_GroundColor", Hex("#020306"));
            mat.SetFloat("_AtmosphereThickness", 0.06f);
            mat.SetFloat("_Exposure", 0.07f);
            return SaveMatAsset(mat, path);
        }

        private static Material MakeLit(string name, Color color, Texture2D tex, Vector2 tiling, float smoothness, float metallic, Color? emission = null, bool doubleSided = false)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", color);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            if (doubleSided) mat.SetFloat("_Cull", 0f);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return SaveMatAsset(mat, path);
        }

        private static Material MakeLitTransparent(string name, Color color, Texture2D tex = null, float smoothness = 0.8f, float metallic = 0f, bool doubleSided = false, Vector2? tiling = null)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (doubleSided) mat.SetFloat("_Cull", 0f);
            mat.SetColor("_BaseColor", color);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                if (tiling.HasValue) mat.SetTextureScale("_BaseMap", tiling.Value);
            }
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_ReceiveShadows", 0f);
            mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            return SaveMatAsset(mat, path);
        }

        private static Material MakeUnlit(string name, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", color);
            return SaveMatAsset(mat, path);
        }

        private static Material MakeUnlitTransparent(string name, Color color, Texture2D tex = null, bool doubleSided = false, bool additive = false)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            mat.SetInt("_DstBlendAlpha", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (doubleSided) mat.SetFloat("_Cull", 0f);
            mat.SetColor("_BaseColor", color);
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            return SaveMatAsset(mat, path);
        }

        private static Material SaveMatAsset(Material mat, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                string rt = mat.GetTag("RenderType", false, "");
                existing.shader = mat.shader;
                existing.CopyPropertiesFromMaterial(mat);
                existing.shaderKeywords = mat.shaderKeywords;
                existing.renderQueue = mat.renderQueue;
                if (!string.IsNullOrEmpty(rt)) existing.SetOverrideTag("RenderType", rt);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mat);
                return existing;
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /* =========================================================================
         * ENVIRONMENT, POST-PROCESSING & REFLECTION PROBE
         * ========================================================================= */

        private static void SetupEnvironmentAndPostProcessing(Transform lightsRoot, MatSet mats)
        {
            RenderSettings.skybox = mats.skyboxNight;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.145f, 0.175f, 0.235f);
            RenderSettings.ambientEquatorColor = new Color(0.110f, 0.135f, 0.185f);
            RenderSettings.ambientGroundColor = new Color(0.070f, 0.075f, 0.090f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.020f, 0.028f, 0.050f);
            RenderSettings.fogDensity = 0.018f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

            // Global Post-Processing Volume (ACES Tonemapping, soft Bloom, Vignette)
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile != null)
            {
                if (profile.TryGet<Tonemapping>(out var tm))
                {
                    tm.active = true;
                    tm.mode.Override(TonemappingMode.ACES);
                }
                if (profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.active = true;
                    bloom.threshold.Override(0.95f);
                    bloom.intensity.Override(0.45f);
                    bloom.scatter.Override(0.62f);
                    bloom.highQualityFiltering.Override(true);
                }
                if (profile.TryGet<Vignette>(out var vig))
                {
                    vig.active = true;
                    vig.intensity.Override(0.22f);
                }
                profile.components.RemoveAll(c => c == null);
                if (!profile.TryGet<LensDistortion>(out var lens))
                {
                    lens = profile.Add<LensDistortion>(false);
                    AssetDatabase.AddObjectToAsset(lens, profile);
                }
                lens.active = false;
                lens.intensity.Override(0f);
                lens.scale.Override(1f);

                if (!profile.TryGet<ChromaticAberration>(out var chrom))
                {
                    chrom = profile.Add<ChromaticAberration>(false);
                    AssetDatabase.AddObjectToAsset(chrom, profile);
                }
                chrom.active = false;
                chrom.intensity.Override(0f);

                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }

            var volGo = new GameObject("Global Volume");
            volGo.transform.SetParent(lightsRoot, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;

            // Interior Reflection Probe so chrome, mirrors, steel sink, and glass look rich
            var probeGo = new GameObject("InteriorReflectionProbe");
            probeGo.transform.SetParent(lightsRoot, false);
            probeGo.transform.position = new Vector3(-1.5f, 1.4f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.boxProjection = true;
            probe.size = new Vector3(12f, 3.2f, 8.2f);
            probe.intensity = 0.55f;
            probe.resolution = 256;
        }

        /* =========================================================================
         * GEOMETRY BUILDERS (Three.js -> Unity Z = -threeZ)
         * ========================================================================= */

        private static GameObject AddBox(
            string name, float w, float h, float d,
            float x, float y, float threeZ,
            Material mat, Transform parent,
            ColliderRegistry reg = null, bool collide = false, bool blockRay = false,
            bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, -threeZ);
            go.transform.localScale = new Vector3(w, h, d);

            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;

            if (!blockRay)
            {
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            }

            if (collide && reg != null)
            {
                reg.AddUnityBounds(name, x - w * 0.5f, x + w * 0.5f, -(threeZ + d * 0.5f), -(threeZ - d * 0.5f));
            }
            return go;
        }

        private static GameObject AddWallBounds(
            string name, float x1, float x2, float y1, float y2, float threeZ1, float threeZ2,
            Material mat, Transform parent, ColliderRegistry reg = null, bool collide = true, bool blockRay = true)
        {
            return AddBox(name, x2 - x1, y2 - y1, threeZ2 - threeZ1,
                (x1 + x2) * 0.5f, (y1 + y2) * 0.5f, (threeZ1 + threeZ2) * 0.5f,
                mat, parent, reg, collide, blockRay);
        }

        private static void AddSplitWallX(
            string name, float x1, float x2, float y1, float y2, float threeZ1, float threeZ2,
            Material westMat, Material eastMat, Transform parent, ColliderRegistry reg, bool collide = true, bool blockRay = true)
        {
            float xMid = (x1 + x2) * 0.5f;
            AddWallBounds($"{name}_W", x1, xMid, y1, y2, threeZ1, threeZ2, westMat, parent, null, false, blockRay);
            AddWallBounds($"{name}_E", xMid, x2, y1, y2, threeZ1, threeZ2, eastMat, parent, null, false, blockRay);
            if (collide && reg != null)
            {
                reg.AddUnityBounds(name, x1, x2, -threeZ2, -threeZ1);
            }
        }

        private static void AddSplitWallZ(
            string name, float x1, float x2, float y1, float y2, float threeZ1, float threeZ2,
            Material northMat, Material southMat, Transform parent, ColliderRegistry reg, bool collide = true, bool blockRay = true)
        {
            float zMid = (threeZ1 + threeZ2) * 0.5f;
            AddWallBounds($"{name}_N", x1, x2, y1, y2, threeZ1, zMid, northMat, parent, null, false, blockRay);
            AddWallBounds($"{name}_S", x1, x2, y1, y2, zMid, threeZ2, southMat, parent, null, false, blockRay);
            if (collide && reg != null)
            {
                reg.AddUnityBounds(name, x1, x2, -threeZ2, -threeZ1);
            }
        }

        private static void AddThreshold(string name, float x1, float x2, float threeZ1, float threeZ2, Material mat, Transform parent)
        {
            AddBox(name, x2 - x1, 0.010f, threeZ2 - threeZ1, (x1 + x2) * 0.5f, 0.008f, (threeZ1 + threeZ2) * 0.5f, mat, parent, null, false, false, false);
        }

        private static GameObject AddCylinder(string name, float radius, float height, float x, float y, float threeZ, Material mat, Transform parent, bool blockRay = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, -threeZ);
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!blockRay) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddLocalCylinder(string name, float rTop, float rBot, float height, Vector3 localThreePos, Material mat, Transform parent)
        {
            GameObject go;
            if (Mathf.Approximately(rTop, rBot))
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.transform.localScale = new Vector3(rTop * 2f, height * 0.5f, rTop * 2f);
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            else
            {
                go = new GameObject(name);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = BuildTaperedCylinderMesh(rTop, rBot, height, 16);
                go.AddComponent<MeshRenderer>();
            }
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localThreePos.x, localThreePos.y, -localThreePos.z);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject AddTaperedCylinder(string name, float rTop, float rBot, float height, float x, float y, float threeZ, Material mat, Transform parent, bool openEnded = false)
        {
            string meshKey = $"Cyl_{rTop:F3}_{rBot:F3}_{height:F3}_{(openEnded ? "O" : "C")}";
            string path = $"{MeshDir}/{meshKey}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = SaveMesh(meshKey, BuildTaperedCylinderMesh(rTop, rBot, height, 16, openEnded));
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, -threeZ);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject AddQuad(string name, float w, float h, Vector3 posUnity, Vector3 eulerDeg, Material mat, Transform parent, bool castShadows = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = posUnity;
            go.transform.rotation = Quaternion.Euler(eulerDeg);
            go.transform.localScale = new Vector3(w, h, 1f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddLocalBox(string name, float w, float h, float d, Vector3 localThreePos, Material mat, Transform parent, bool blockRay = false, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localThreePos.x, localThreePos.y, -localThreePos.z);
            go.transform.localScale = new Vector3(w, h, d);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (!blockRay) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddHitboxBox(string name, Vector3 size, Vector3 localThreePos, Transform parent, InteractableTarget target)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localThreePos.x, localThreePos.y, -localThreePos.z);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            var hb = go.AddComponent<InteractableHitbox>();
            hb.target = target;
            return go;
        }

        private static void BindHitbox(GameObject go, InteractableTarget target)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) col = go.AddComponent<BoxCollider>();
            var hb = go.GetComponent<InteractableHitbox>();
            if (hb == null) hb = go.AddComponent<InteractableHitbox>();
            hb.target = target;
        }

        /* =========================================================================
         * 1. ARCHITECTURE, CEILING LIGHTS & STATIC FURNITURE
         * ========================================================================= */

        private static void BuildApartmentGeometry(
            Transform arch, Transform furn, Transform lightsRoot, ColliderRegistry reg,
            MatSet m, MeshSet meshes, List<CeilingLightRig> ceilingRigs, LightingController lc)
        {
            float H = CeilingH;

            // 1. Floors (strictly flush, top at Y = 0.0, zero overlap)
            AddWallBounds("Floor_Room",     -1.20f,  3.67f, -0.10f, 0.0f, -3.87f,  3.27f, m.woodFloor,    arch, null, false, true);
            AddWallBounds("Floor_Kitchen",  -4.27f, -1.20f, -0.10f, 0.0f, -3.87f,  0.50f, m.kitchenTiles, arch, null, false, true);
            AddWallBounds("Floor_Hallway",  -4.27f, -1.20f, -0.10f, 0.0f,  0.50f,  3.27f, m.hallwayFloor, arch, null, false, true);
            AddWallBounds("Floor_Corridor", -6.17f, -4.27f, -0.10f, 0.0f,  0.62f,  1.92f, m.hallwayFloor, arch, null, false, true);
            AddWallBounds("Floor_Bathroom", -6.77f, -4.27f, -0.10f, 0.0f, -1.87f,  0.62f, m.bathFloor,    arch, null, false, true);
            AddWallBounds("Floor_Toilet",   -6.37f, -4.27f, -0.10f, 0.0f,  1.92f,  3.27f, m.toiletFloor,  arch, null, false, true);

            // Thresholds (Y = 0.008 -> top 0.013, bottom 0.003, zero Z-fighting)
            AddThreshold("Thresh_HallRoom",    -1.27f, -1.13f, 1.05f, 2.05f, m.threshold, arch);
            AddThreshold("Thresh_HallKitchen", -3.15f, -2.05f, 0.43f, 0.57f, m.threshold, arch);
            AddThreshold("Thresh_HallCorr",    -4.34f, -4.20f, 0.78f, 1.78f, m.threshold, arch);
            AddThreshold("Thresh_CorrBath",    -5.25f, -4.45f, 0.55f, 0.69f, m.threshold, arch);
            AddThreshold("Thresh_CorrToilet",  -5.18f, -4.46f, 1.85f, 1.99f, m.threshold, arch);

            // 2. Ceilings (2 non-overlapping slabs)
            AddWallBounds("Ceiling_East", -4.27f,  3.74f, H, H + 0.12f, -3.94f, 3.34f, m.ceiling, arch, null, false, true);
            AddWallBounds("Ceiling_West", -6.84f, -4.27f, H, H + 0.12f, -1.94f, 3.34f, m.ceiling, arch, null, false, true);

            // 3. Exterior Walls
            AddWallBounds("Wall_East", 3.60f, 3.74f, 0f, H, -3.94f, 3.34f, m.roomWall, arch, reg, true, true);

            // North wall (Room window opening X [0.38..2.02], Y [0.85..2.40])
            AddWallBounds("Wall_North_Kitchen",     -4.34f, -1.20f, 0f,    H,     -3.94f, -3.80f, m.kitchenWall, arch, reg, true, true);
            AddWallBounds("Wall_North_RoomL",       -1.20f,  0.38f, 0f,    H,     -3.94f, -3.80f, m.roomWall,    arch, reg, true, true);
            AddWallBounds("Wall_North_WinBot",       0.38f,  2.02f, 0f,    0.85f, -3.94f, -3.80f, m.roomWall,    arch, reg, true, true);
            AddWallBounds("Wall_North_WinTop",       0.38f,  2.02f, 2.40f, H,     -3.94f, -3.80f, m.roomWall,    arch, reg, false, true);
            AddWallBounds("Wall_North_RoomR",        2.02f,  3.60f, 0f,    H,     -3.94f, -3.80f, m.roomWall,    arch, reg, true, true);

            // South wall (Front door opening X [-3.175..-2.225], Y [0..2.10])
            AddWallBounds("Wall_South_Room",       -1.20f,   3.60f,  0f,    H, 3.20f, 3.34f, m.roomWall,   arch, reg, true, true);
            AddWallBounds("Wall_South_HallR",      -2.225f, -1.20f,  0f,    H, 3.20f, 3.34f, m.hallWall,   arch, reg, true, true);
            AddWallBounds("Wall_South_DoorHeader", -3.175f, -2.225f, 2.10f, H, 3.20f, 3.34f, m.hallWall,   arch, reg, false, true);
            AddWallBounds("Wall_South_HallL",      -4.27f,  -3.175f, 0f,    H, 3.20f, 3.34f, m.hallWall,   arch, reg, true, true);
            AddWallBounds("Wall_South_Toilet",     -6.44f,  -4.27f,  0f,    H, 3.20f, 3.34f, m.toiletTiles, arch, reg, true, true);

            // Permanent front door collider so player cannot walk into stairwell
            reg.AddUnityBounds("FrontDoorBlocker", -3.25f, -2.15f, -3.45f, -3.12f);

            // 4. Interior Partitions (split cleanly along thickness for accurate room finishes & zero Z-fighting)
            AddSplitWallX("Part_KitRoom",       -1.27f, -1.13f, 0f,    H, -3.80f, 0.50f, m.kitchenWall, m.roomWall, arch, reg, true, true);
            AddSplitWallX("Part_HallRoom_N",    -1.27f, -1.13f, 0f,    H,  0.50f, 1.05f, m.hallWall,    m.roomWall, arch, reg, true, true);
            AddSplitWallX("Part_HallRoom_Top",  -1.27f, -1.13f, 2.15f, H,  1.05f, 2.05f, m.hallWall,    m.roomWall, arch, reg, false, true);
            AddSplitWallX("Part_HallRoom_S",    -1.27f, -1.13f, 0f,    H,  2.05f, 3.20f, m.hallWall,    m.roomWall, arch, reg, true, true);

            AddBox("Trim_HallRoom_N",   0.16f, 2.105f, 0.03f, -1.20f, 1.066f, 1.065f, m.trim, arch);
            AddBox("Trim_HallRoom_S",   0.16f, 2.105f, 0.03f, -1.20f, 1.066f, 2.035f, m.trim, arch);
            AddBox("Trim_HallRoom_Top", 0.16f, 0.03f,  1.00f, -1.20f, 2.135f, 1.55f,  m.trim, arch);

            // Kitchen <-> Hallway partition (Z [0.43..0.57], arch X [-3.15..-2.05])
            AddSplitWallZ("Part_KitHall_W",   -4.20f, -3.15f, 0f,    H, 0.43f, 0.57f, m.kitchenWall, m.hallWall, arch, reg, true, true);
            AddSplitWallZ("Part_KitHall_Top", -3.15f, -2.05f, 2.20f, H, 0.43f, 0.57f, m.kitchenWall, m.hallWall, arch, reg, false, true);
            AddSplitWallZ("Part_KitHall_E",   -2.05f, -1.27f, 0f,    H, 0.43f, 0.57f, m.kitchenWall, m.hallWall, arch, reg, true, true);

            // Sanitary partition X [-4.34..-4.20]
            AddSplitWallX("Part_KitBath",     -4.34f, -4.20f, 0f,    H, -3.80f, 0.50f, m.bathTiles,   m.kitchenWall, arch, reg, true, true);
            AddSplitWallX("Part_HallBath",    -4.34f, -4.20f, 0f,    H,  0.50f, 0.78f, m.bathTiles,   m.hallWall,    arch, reg, true, true);
            AddSplitWallX("Part_HallCorrTop", -4.34f, -4.20f, 2.15f, H,  0.78f, 1.78f, m.hallWall,    m.hallWall,    arch, reg, false, true);
            AddSplitWallX("Part_HallToilet",  -4.34f, -4.20f, 0f,    H,  1.78f, 3.20f, m.toiletTiles, m.hallWall,    arch, reg, true, true);

            AddBox("Trim_HallCorr_N",   0.16f, 2.105f, 0.03f, -4.27f, 1.066f, 0.795f, m.trim, arch);
            AddBox("Trim_HallCorr_S",   0.16f, 2.105f, 0.03f, -4.27f, 1.066f, 1.765f, m.trim, arch);
            AddBox("Trim_HallCorr_Top", 0.16f, 0.03f,  1.00f, -4.27f, 2.135f, 1.28f,  m.trim, arch);

            // Bathroom walls
            AddWallBounds("Wall_Bath_North", -6.84f, -4.34f, 0f, H, -1.94f, -1.80f, m.bathTiles, arch, reg, true, true);
            AddWallBounds("Wall_Bath_West",  -6.84f, -6.70f, 0f, H, -1.80f,  0.69f, m.bathTiles, arch, reg, true, true);
            AddSplitWallZ("Part_BathCorr_W",   -6.70f, -5.25f, 0f,    H, 0.55f, 0.69f, m.bathTiles, m.hallWall, arch, reg, true, true);
            AddSplitWallZ("Part_BathCorr_Top", -5.25f, -4.45f, 2.10f, H, 0.55f, 0.69f, m.bathTiles, m.hallWall, arch, reg, false, true);
            AddSplitWallZ("Part_BathCorr_E",   -4.45f, -4.34f, 0f,    H, 0.55f, 0.69f, m.bathTiles, m.hallWall, arch, reg, true, true);

            AddBox("Frame_Bath_W",   0.025f, 2.062f,  0.16f, -5.2375f, 1.044f,  0.62f, m.trim, arch, null, false, true);
            AddBox("Frame_Bath_E",   0.025f, 2.062f,  0.16f, -4.4625f, 1.044f,  0.62f, m.trim, arch, null, false, true);
            AddBox("Frame_Bath_Top", 0.80f,  0.025f,  0.16f, -4.85f,   2.0875f, 0.62f, m.trim, arch, null, false, true);

            // Corridor West wall
            AddWallBounds("Wall_Corr_West", -6.24f, -6.10f, 0f, H, 0.69f, 1.85f, m.hallWall, arch, reg, true, true);

            // Corridor <-> Toilet partition
            AddSplitWallZ("Part_CorrToilet_W",   -6.30f, -5.18f, 0f,    H, 1.85f, 1.99f, m.hallWall, m.toiletTiles, arch, reg, true, true);
            AddSplitWallZ("Part_CorrToilet_Top", -5.18f, -4.46f, 2.10f, H, 1.85f, 1.99f, m.hallWall, m.toiletTiles, arch, reg, false, true);
            AddSplitWallZ("Part_CorrToilet_E",   -4.46f, -4.34f, 0f,    H, 1.85f, 1.99f, m.hallWall, m.toiletTiles, arch, reg, true, true);

            AddWallBounds("Wall_Toilet_West", -6.44f, -6.30f, 0f, H, 1.85f, 3.20f, m.toiletTiles, arch, reg, true, true);

            AddBox("Frame_Toilet_W",   0.022f, 2.062f,  0.075f, -5.169f, 1.044f,  1.8875f, m.trim, arch, null, false, true);
            AddBox("Frame_Toilet_E",   0.022f, 2.062f,  0.075f, -4.471f, 1.044f,  1.8875f, m.trim, arch, null, false, true);
            AddBox("Frame_Toilet_Top", 0.72f,  0.025f,  0.16f,  -4.82f,  2.0875f, 1.92f,   m.trim, arch, null, false, true);

            // 5. Ceiling Lamps (148-deg shadow-casting SpotLights + fixture-centered fill < wall distance: 1 shadow map per room, WebGL-safe)
            CreateCeilingLampZone("hallway",  null,      -2.73f,  1.88f, 1.00f, Hex("#ffcf8b"), 13.5f, 10.0f, 148f, 115f, 1.45f, 2.40f, Vector3.zero,  0f,    arch, lightsRoot, m, meshes, ceilingRigs);
            CreateCeilingLampZone("corridor", "hallway", -5.22f,  1.27f, 0.75f, Hex("#ffd294"), 10.5f,  8.5f, 146f, 112f, 0f,    0f,    Vector3.zero,  0f,    arch, lightsRoot, m, meshes, ceilingRigs);
            CreateCeilingLampZone("room",     null,       1.20f, -0.35f, 1.05f, Hex("#ffd79e"), 17.5f,  8.5f, 156f, 124f, 2.25f, 3.00f, Vector3.zero,  0f,    arch, lightsRoot, m, meshes, ceilingRigs);
            CreateCeilingLampZone("kitchen",  null,      -2.73f, -1.70f, 0.95f, Hex("#ffe6bd"), 16.0f, 12.0f, 148f, 115f, 1.45f, 2.60f, Vector3.zero, -0.35f, arch, lightsRoot, m, meshes, ceilingRigs);
            CreateCeilingLampZone("bathroom", null,      -5.52f, -0.62f, 0.90f, Hex("#e2f2ff"), 16.0f,  9.0f, 146f, 112f, 0f,    0f,    Vector3.zero,  0f,    arch, lightsRoot, m, meshes, ceilingRigs);
            CreateCeilingLampZone("toilet",   null,      -5.32f,  2.59f, 0.78f, Hex("#fff0d4"), 14.0f,  8.0f, 144f, 110f, 0f,    0f,    Vector3.zero,  0f,    arch, lightsRoot, m, meshes, ceilingRigs);

            // Moonlight SpotLight shining strictly through the room window
            var moonGo = new GameObject("MoonLight");
            moonGo.transform.SetParent(lightsRoot, false);
            moonGo.transform.position = new Vector3(1.2f, 3.6f, 7.8f);
            moonGo.transform.LookAt(new Vector3(1.2f, 0.4f, 0f));
            var moonL = moonGo.AddComponent<Light>();
            moonL.type = LightType.Spot;
            moonL.color = Hex("#7aa2e6");
            moonL.intensity = 9.0f;
            moonL.range = 16.5f;
            moonL.spotAngle = 58f;
            moonL.innerSpotAngle = 28f;
            moonL.shadows = LightShadows.Soft;
            moonL.shadowNearPlane = 1.5f;
            moonL.shadowBias = 0.02f;
            moonL.shadowNormalBias = 0.3f;
            var moonU = moonGo.AddComponent<UniversalAdditionalLightData>();
            moonU.usePipelineSettings = true;
            lc.moonLight = moonL;

            // 6. Static Furniture
            // Rug (raised 8mm to avoid Z-fighting)
            AddQuad("Rug", 2.3f, 3.0f, new Vector3(0.95f, 0.008f, 0.30f), new Vector3(90f, 0f, 0f), m.rug, furn);

            // Bed in SE corner
            AddBox("Bed_Frame",    1.55f, 0.32f, 2.05f, 2.75f, 0.16f, 1.95f, m.darkWood, furn, reg, true, true);
            AddBox("Bed_Mattress", 1.48f, 0.18f, 1.96f, 2.75f, 0.40f, 1.95f, m.fabric,   furn);
            AddBox("Bed_Blanket",  1.50f, 0.08f, 1.38f, 2.75f, 0.50f, 1.68f, m.blanket,  furn);
            AddBox("Bed_PillowL",  0.62f, 0.12f, 0.36f, 2.45f, 0.54f, 2.70f, m.pillow,   furn);
            AddBox("Bed_PillowR",  0.62f, 0.12f, 0.36f, 3.05f, 0.54f, 2.70f, m.pillow,   furn);
            AddBox("Bed_Head",     1.55f, 0.88f, 0.08f, 2.75f, 0.44f, 2.98f, m.darkWood, furn);

            // Desk at East wall
            AddBox("Desk_Top",      0.72f, 0.05f, 1.38f, 3.18f, 0.74f, -1.60f, m.lightWood, furn, reg, true, true);
            AddBox("Desk_LegNorth", 0.68f, 0.72f, 0.05f, 3.18f, 0.36f, -2.24f, m.darkWood,  furn);
            AddBox("Desk_Pedestal", 0.68f, 0.72f, 0.38f, 3.18f, 0.36f, -1.12f, m.darkWood,  furn);
            AddBox("Desk_Mousepad", 0.24f, 0.02f, 0.32f, 3.12f, 0.775f,-1.92f, m.mousepad,  furn);

            // Full Chair (seat, 4 legs, 2 rungs, backrest)
            float cx = 2.55f, cz = -1.65f;
            AddBox("Chair_Seat",   0.42f, 0.045f, 0.42f, cx, 0.45f, cz, m.darkWood, furn, reg, true);
            AddBox("Chair_LegFL",  0.04f, 0.45f,  0.04f, cx - 0.18f, 0.225f, cz - 0.18f, m.darkWood, furn);
            AddBox("Chair_LegFR",  0.04f, 0.45f,  0.04f, cx + 0.18f, 0.225f, cz - 0.18f, m.darkWood, furn);
            AddBox("Chair_LegBL",  0.04f, 0.45f,  0.04f, cx - 0.18f, 0.225f, cz + 0.18f, m.darkWood, furn);
            AddBox("Chair_LegBR",  0.04f, 0.45f,  0.04f, cx + 0.18f, 0.225f, cz + 0.18f, m.darkWood, furn);
            AddBox("Chair_RungF",  0.36f, 0.025f, 0.025f,cx, 0.14f, cz - 0.18f, m.darkWood, furn);
            AddBox("Chair_RungB",  0.36f, 0.025f, 0.025f,cx, 0.14f, cz + 0.18f, m.darkWood, furn);
            AddBox("Chair_PostN",  0.04f, 0.46f,  0.04f, cx - 0.18f, 0.68f, cz - 0.18f, m.darkWood, furn);
            AddBox("Chair_PostS",  0.04f, 0.46f,  0.04f, cx - 0.18f, 0.68f, cz + 0.18f, m.darkWood, furn);
            AddBox("Chair_Back1",  0.035f,0.12f,  0.40f, cx - 0.18f, 0.84f, cz, m.darkWood, furn);
            AddBox("Chair_Back2",  0.035f,0.09f,  0.36f, cx - 0.18f, 0.66f, cz, m.darkWood, furn);

            // Radiator (9 fins) & windowsill
            for (int i = 0; i < 9; i++)
            {
                AddBox($"RadiatorFin_{i}", 0.08f, 0.52f, 0.11f, 0.72f + i * 0.12f, 0.42f, -3.72f, m.radiator, furn);
            }
            AddBox("Windowsill", 1.80f, 0.05f, 0.28f, 1.20f, 0.85f, -3.72f, m.pvc, furn);

            // Shoe rack & corridor shelf
            AddBox("ShoeRack",      0.30f, 0.40f, 0.84f, -4.03f, 0.20f, 2.58f, m.darkWood, furn, reg, true);
            AddBox("CorridorShelf", 0.18f, 0.03f, 0.78f, -6.00f, 1.72f, 1.27f, m.darkWood, furn);

            // Kitchen table & stool
            AddBox("KitchenTable_Top", 0.68f, 0.04f, 1.05f, -3.82f, 0.74f, -1.45f, m.lightWood, furn, reg, true);
            AddBox("KitchenTable_L1",  0.05f, 0.72f, 0.05f, -3.52f, 0.36f, -1.92f, m.darkWood,  furn);
            AddBox("KitchenTable_L2",  0.05f, 0.72f, 0.05f, -3.52f, 0.36f, -0.98f, m.darkWood,  furn);
            AddBox("KitchenTable_L3",  0.05f, 0.72f, 0.05f, -4.12f, 0.36f, -1.92f, m.darkWood,  furn);
            AddBox("KitchenTable_L4",  0.05f, 0.72f, 0.05f, -4.12f, 0.36f, -0.98f, m.darkWood,  furn);

            AddBox("KitchenStool_Top", 0.34f, 0.04f, 0.34f, -3.28f, 0.46f, -1.45f, m.darkWood, furn, reg, true);
            AddBox("KitchenStool_L1",  0.04f, 0.44f, 0.04f, -3.40f, 0.22f, -1.57f, m.darkWood, furn);
            AddBox("KitchenStool_L2",  0.04f, 0.44f, 0.04f, -3.16f, 0.22f, -1.57f, m.darkWood, furn);
            AddBox("KitchenStool_L3",  0.04f, 0.44f, 0.04f, -3.40f, 0.22f, -1.33f, m.darkWood, furn);
            AddBox("KitchenStool_L4",  0.04f, 0.44f, 0.04f, -3.16f, 0.22f, -1.33f, m.darkWood, furn);
        }

        private static void CreateCeilingLampZone(
            string key, string stateKey, float x, float threeZ, float scale,
            Color color, float spotIntensity, float range, float spotAngle, float innerAngle,
            float fillRadius, float fillIntensity, Vector3 fillThreeOffset, float targetThreeOffsetZ,
            Transform arch, Transform lightsRoot, MatSet m, MeshSet meshes, List<CeilingLightRig> rigs)
        {
            // Fixture
            var fixGo = new GameObject($"LampFixture_{key}");
            fixGo.transform.SetParent(arch, false);
            fixGo.transform.position = new Vector3(x, CeilingH, -threeZ);

            var baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseCyl.name = "Base";
            baseCyl.transform.SetParent(fixGo.transform, false);
            baseCyl.transform.localPosition = new Vector3(0f, -0.022f, 0f);
            baseCyl.transform.localScale = new Vector3(0.24f * scale, 0.0225f, 0.24f * scale);
            var baseMr = baseCyl.GetComponent<MeshRenderer>();
            baseMr.sharedMaterial = m.lampMetal;
            baseMr.shadowCastingMode = ShadowCastingMode.Off;
            UnityEngine.Object.DestroyImmediate(baseCyl.GetComponent<Collider>());

            var shadeGo = new GameObject("Shade");
            shadeGo.transform.SetParent(fixGo.transform, false);
            shadeGo.transform.localPosition = new Vector3(0f, -0.036f, 0f);
            shadeGo.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
            shadeGo.transform.localScale = Vector3.one * (0.15f * scale);
            shadeGo.AddComponent<MeshFilter>().sharedMesh = meshes.hemiShade;
            var shadeMr = shadeGo.AddComponent<MeshRenderer>();
            var shadeMat = new Material(m.ceiling);
            shadeMat.SetColor("_BaseColor", Hex("#f4ead4"));
            shadeMat.SetFloat("_Smoothness", 0.55f);
            shadeMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            shadeMat.EnableKeyword("_EMISSION");
            shadeMat.SetColor("_EmissionColor", new Color(1f, 0.788f, 0.471f) * 1.85f);
            var savedShadeMat = SaveMatAsset(shadeMat, $"{MatDir}/Shade_{key}.mat");
            savedShadeMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            savedShadeMat.EnableKeyword("_EMISSION");
            savedShadeMat.SetColor("_EmissionColor", new Color(1f, 0.788f, 0.471f) * 1.85f);
            EditorUtility.SetDirty(savedShadeMat);
            shadeMr.sharedMaterial = savedShadeMat;
            shadeMr.shadowCastingMode = ShadowCastingMode.Off;

            // Shadow-casting SpotLight (1 shadow map per zone, safe for WebGL shadow atlas)
            var spotGo = new GameObject($"SpotLight_{key}");
            spotGo.transform.SetParent(lightsRoot, false);
            spotGo.transform.position = new Vector3(x, 2.65f, -threeZ);
            spotGo.transform.LookAt(new Vector3(x, 0f, -(threeZ + targetThreeOffsetZ)));
            var spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = color;
            spot.intensity = spotIntensity;
            spot.range = range;
            spot.spotAngle = spotAngle;
            spot.innerSpotAngle = innerAngle;
            spot.shadows = LightShadows.Soft;
            spot.shadowNearPlane = 0.25f;
            var uLight = spotGo.AddComponent<UniversalAdditionalLightData>();
            uLight.usePipelineSettings = true;

            Light fill = null;
            if (fillRadius > 0f)
            {
                var fillGo = new GameObject($"FillLight_{key}");
                fillGo.transform.SetParent(lightsRoot, false);
                float fy = fillThreeOffset == Vector3.zero ? 2.42f : fillThreeOffset.y;
                fillGo.transform.position = new Vector3(x + fillThreeOffset.x, fy, -(threeZ + fillThreeOffset.z));
                fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Point;
                fill.color = color;
                fill.intensity = fillIntensity;
                fill.range = fillRadius;
                fill.shadows = LightShadows.None;
            }

            rigs.Add(new CeilingLightRig
            {
                key = key,
                stateKey = stateKey,
                spotLight = spot,
                spotMaxIntensity = spotIntensity,
                fillLight = fill,
                fillMaxIntensity = fillIntensity,
                shadeRenderer = shadeMr
            });
        }

        /* =========================================================================
         * 2. NIGHT STREET & STAIRWELL
         * ========================================================================= */

        private static void BuildOutsideAndStairwell(Transform outside, Transform lightsRoot, MatSet m, MeshSet meshes, LightingController lc)
        {
            // Sky backdrop, moon & stars
            AddQuad("NightBackdrop", 68f, 34f, new Vector3(1.2f, 5.0f, 26.0f), Vector3.zero, m.nightBg, outside);
            var moonGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            moonGo.name = "Moon";
            moonGo.transform.SetParent(outside, false);
            moonGo.transform.position = new Vector3(5.4f, 8.8f, 25.4f);
            moonGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            moonGo.transform.localScale = new Vector3(2.1f, 0.01f, 2.1f);
            moonGo.GetComponent<MeshRenderer>().sharedMaterial = m.moon;
            UnityEngine.Object.DestroyImmediate(moonGo.GetComponent<Collider>());

            for (int i = 0; i < 28; i++)
            {
                float sx = -18f + ((i * 53) % 40);
                float sy = 5.5f + ((i * 29) % 11);
                AddQuad($"Star_{i}", 0.09f, 0.09f, new Vector3(sx, sy, 25.5f), Vector3.zero, m.star, outside);
            }

            // Own facade under window
            AddBox("OwnFacade", 10.6f, 4.1f, 0.20f, -1.55f, -2.05f, -4.04f, m.ownFacade, outside, null, false, false, false);

            float groundY = -4.0f;
            AddQuad("YardGround", 56f, 26f, new Vector3(1.2f, groundY - 0.02f, 16.0f), new Vector3(90f, 0f, 0f), m.yardGround, outside);

            AddBox("NearSidewalk", 46f, 0.09f, 2.8f,  1.2f, groundY + 0.045f, -5.4f,   m.sidewalk, outside, null, false, false, false);
            AddBox("NearCurb",     46f, 0.11f, 0.16f, 1.2f, groundY + 0.055f, -6.82f,  m.curb,     outside, null, false, false, false);
            AddBox("RoadAsphalt",  48f, 0.04f, 5.7f,  1.2f, groundY + 0.02f,  -9.75f,  m.asphalt,  outside, null, false, false, false);

            for (float dx = -18f; dx <= 20f; dx += 3.2f)
            {
                AddQuad($"RoadDash_{dx:F1}", 1.5f, 0.13f, new Vector3(dx, groundY + 0.048f, 9.75f), new Vector3(90f, 0f, 0f), m.stripe, outside);
            }

            AddBox("FarCurb",     46f, 0.11f, 0.16f, 1.2f, groundY + 0.055f, -12.68f, m.curb,     outside, null, false, false, false);
            AddBox("FarSidewalk", 46f, 0.09f, 2.6f,  1.2f, groundY + 0.045f, -13.98f, m.sidewalk, outside, null, false, false, false);

            // 3 Streetlamps
            float[] lampXs = { -4.2f, 2.4f, 8.8f };
            for (int i = 0; i < lampXs.Length; i++)
            {
                float lx = lampXs[i];
                float lz = -12.85f;
                float poleH = 4.6f;

                AddTaperedCylinder($"StreetLamp_Pole_{i}", 0.065f, 0.09f, poleH, lx, groundY + poleH * 0.5f, lz, m.pole, outside);
                AddBox($"StreetLamp_Arm_{i}", 0.10f, 0.08f, 1.05f, lx, groundY + poleH - 0.05f, lz + 0.48f, m.pole, outside);

                float headY = groundY + poleH - 0.10f;
                float headThreeZ = lz + 0.96f;
                AddBox($"StreetLamp_Head_{i}", 0.24f, 0.08f, 0.40f, lx, headY + 0.03f, headThreeZ, m.pole, outside);

                var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = $"StreetLamp_Bulb_{i}";
                bulb.transform.SetParent(outside, false);
                bulb.transform.position = new Vector3(lx, headY - 0.02f, -headThreeZ);
                bulb.transform.localScale = Vector3.one * 0.17f;
                bulb.GetComponent<MeshRenderer>().sharedMaterial = m.lampBulb;
                UnityEngine.Object.DestroyImmediate(bulb.GetComponent<Collider>());

                var cone = new GameObject($"StreetLamp_Cone_{i}") { layer = 2 };
                cone.transform.SetParent(outside, false);
                cone.transform.position = new Vector3(lx, groundY + 2.25f, -headThreeZ);
                cone.AddComponent<MeshFilter>().sharedMesh = meshes.lightCone;
                var coneMr = cone.AddComponent<MeshRenderer>();
                coneMr.sharedMaterial = m.lightCone;
                coneMr.shadowCastingMode = ShadowCastingMode.Off;

                var pool = AddQuad($"StreetLamp_Pool_{i}", 4.5f, 4.5f, new Vector3(lx, groundY + 0.052f, -headThreeZ), new Vector3(90f, 0f, 0f), m.lightPool, outside);
                pool.layer = 2;

                var slGo = new GameObject($"StreetLamp_Point_{i}");
                slGo.transform.SetParent(lightsRoot, false);
                slGo.transform.position = new Vector3(lx, headY - 0.25f, -headThreeZ);
                var sl = slGo.AddComponent<Light>();
                sl.type = LightType.Point;
                sl.color = Hex("#ffcb78");
                sl.intensity = 12.0f;
                sl.range = 8.0f;
                sl.shadows = LightShadows.None;
            }

            // Trees
            (float x, float z, float s)[] trees =
            {
                (-6.8f, -13.8f, 1.05f), (-1.1f, -14.2f, 1.20f), (5.5f, -13.9f, 1.12f),
                (11.4f, -14.1f, 0.95f), (-4.6f, -5.6f, 0.88f), (6.4f, -5.8f, 0.96f)
            };
            for (int i = 0; i < trees.Length; i++)
            {
                var tr = trees[i];
                var tg = new GameObject($"Tree_{i}");
                tg.transform.SetParent(outside, false);
                tg.transform.position = new Vector3(tr.x, groundY, -tr.z);

                AddLocalCylinder("Trunk", 0.11f * tr.s, 0.16f * tr.s, 2.2f * tr.s, new Vector3(0f, 1.1f * tr.s, 0f), m.trunk, tg.transform);
                AddCrown("Crown1", Vector3.zero, 1.05f * tr.s, new Vector3(0f, 2.65f * tr.s, 0f), tg.transform, m.foliage, meshes.treeCrown);
                AddCrown("Crown2", Vector3.zero, 0.78f * tr.s, new Vector3(0.42f * tr.s, 2.25f * tr.s, 0.22f * tr.s), tg.transform, m.foliage, meshes.treeCrown);
                AddCrown("Crown3", Vector3.zero, 0.72f * tr.s, new Vector3(-0.45f * tr.s, 2.35f * tr.s, -0.18f * tr.s), tg.transform, m.foliage, meshes.treeCrown);
            }

            // 6 Distant Apartment Blocks
            (float x, float w, float h, float z, int floors)[] buildings =
            {
                (-14.5f, 6.2f, 13.5f, -18.5f, 5), (-7.6f, 6.4f, 16.5f, -19.2f, 6), (-0.6f, 6.8f, 19.5f, -20.5f, 7),
                (  6.4f, 6.2f, 14.5f, -18.4f, 5), (13.0f, 6.5f, 17.5f, -19.8f, 6), (19.8f, 6.0f, 12.5f, -18.0f, 4)
            };
            for (int bIdx = 0; bIdx < buildings.Length; bIdx++)
            {
                var b = buildings[bIdx];
                AddBox($"Building_{bIdx}", b.w, b.h, 3.4f, b.x, groundY + b.h * 0.5f, b.z, m.block, outside, null, false, false, false);
                AddBox($"Building_Roof_{bIdx}", b.w * 0.36f, 1.1f, 1.4f, b.x + (bIdx % 2 == 0 ? 0.6f : -0.6f), groundY + b.h + 0.55f, b.z, m.roofCap, outside, null, false, false, false);

                int cols = Mathf.FloorToInt((b.w - 0.8f) / 1.25f);
                for (int r = 0; r < b.floors; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        int hash = (bIdx * 37 + r * 19 + c * 13 + 7) % 23;
                        Material winMat = m.dimWin;
                        if (hash == 1 || hash == 8 || hash == 15) winMat = m.warmWin;
                        else if (hash == 4 || hash == 19) winMat = m.coolWin;
                        else if (hash % 3 != 0) continue;

                        float wx = b.x - ((cols - 1) * 1.25f) * 0.5f + c * 1.25f;
                        float wy = groundY + 2.2f + r * 2.35f;
                        float wz = -(b.z + 1.71f);
                        AddQuad($"Win_{bIdx}_{r}_{c}", 0.56f, 0.78f, new Vector3(wx, wy, wz), Vector3.zero, winMat, outside);
                    }
                }
            }

            // Stairwell landing behind front door (Three.js Z [3.27..6.89])
            AddWallBounds("Stair_Floor",   -5.45f,  0.05f, -0.10f, 0.0f,  3.27f, 6.89f, m.stairFloor, outside, null, false, false);
            AddWallBounds("Stair_Ceiling", -5.52f,  0.12f,  2.75f, 2.87f, 3.34f, 6.96f, m.stairCeil,  outside, null, false, false);
            AddWallBounds("Stair_Wall_S",  -5.52f,  0.12f,  0f,    2.75f, 6.75f, 6.89f, m.stairWall,  outside, null, false, false);
            AddWallBounds("Stair_Wall_W",  -5.52f, -5.38f,  0f,    2.75f, 3.34f, 6.75f, m.stairWall,  outside, null, false, false);
            AddWallBounds("Stair_Wall_E",  -0.02f,  0.12f,  0f,    2.75f, 3.34f, 6.75f, m.stairWall,  outside, null, false, false);

            AddBox("Neighbor_Door",   0.98f, 2.08f, 0.08f, -2.70f, 1.04f, 6.72f, m.neighborDoor, outside);
            AddBox("Neighbor_Plate",  0.14f, 0.09f, 0.02f, -2.70f, 1.72f, 6.67f, m.metal,        outside);
            AddBox("Neighbor_Handle", 0.04f, 0.14f, 0.05f, -2.34f, 1.02f, 6.66f, m.metal,        outside);

            AddBox("Stair_Post1", 0.06f, 1.05f, 0.06f, -0.95f, 0.525f, 5.20f, m.metal, outside);
            AddBox("Stair_Post2", 0.06f, 1.05f, 0.06f, -0.95f, 0.525f, 6.35f, m.metal, outside);
            AddBox("Stair_Rail",  0.05f, 0.05f, 1.45f, -0.95f, 1.05f,  5.75f, m.metal, outside);

            AddCylinder("Stair_Cord", 0.008f, 0.16f, -2.70f, 2.67f, 5.05f, m.darkKnob, outside);
            var stairBulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            stairBulb.name = "Stair_Bulb";
            stairBulb.transform.SetParent(outside, false);
            stairBulb.transform.position = new Vector3(-2.70f, 2.57f, -5.05f);
            stairBulb.transform.localScale = Vector3.one * 0.11f;
            var stairBulbMr = stairBulb.GetComponent<MeshRenderer>();
            stairBulbMr.sharedMaterial = m.stairBulb;
            UnityEngine.Object.DestroyImmediate(stairBulb.GetComponent<Collider>());
            lc.stairBulbRenderer = stairBulbMr;

            var visitorAnchor = new GameObject("StairwellVisitorAnchor");
            visitorAnchor.transform.SetParent(outside, false);
            visitorAnchor.transform.position = new Vector3(-2.70f, 0f, -4.75f);

            var stairSpotGo = new GameObject("SpotLight_Stairwell");
            stairSpotGo.transform.SetParent(lightsRoot, false);
            stairSpotGo.transform.position = new Vector3(-2.70f, 2.62f, -5.05f);
            stairSpotGo.transform.LookAt(new Vector3(-2.70f, 0f, -5.25f));
            var stairLight = stairSpotGo.AddComponent<Light>();
            stairLight.type = LightType.Spot;
            stairLight.color = Hex("#d9b36c");
            stairLight.intensity = 0f;
            stairLight.range = 7.5f;
            stairLight.spotAngle = 148f;
            stairLight.innerSpotAngle = 68f;
            stairLight.shadows = LightShadows.Soft;
            stairLight.shadowNearPlane = 0.25f;
            stairLight.shadowBias = 0.02f;
            stairLight.shadowNormalBias = 0.30f;
            var su = stairSpotGo.AddComponent<UniversalAdditionalLightData>();
            su.usePipelineSettings = true;
            lc.stairwellLight = stairLight;

            var stairFillGo = new GameObject("PointLight_StairwellFill");
            stairFillGo.transform.SetParent(lightsRoot, false);
            stairFillGo.transform.position = new Vector3(-2.70f, 2.35f, -5.05f);
            var stairFill = stairFillGo.AddComponent<Light>();
            stairFill.type = LightType.Point;
            stairFill.color = Hex("#d9b36c");
            stairFill.intensity = 0f;
            stairFill.range = 5.5f;
            stairFill.shadows = LightShadows.None;
            lc.stairwellFillLight = stairFill;
        }

        private static void AddCrown(string name, Vector3 _, float radius, Vector3 localThreePos, Transform parent, Material mat, Mesh crownMesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localThreePos.x, localThreePos.y, -localThreePos.z);
            go.transform.localScale = Vector3.one * radius;
            go.AddComponent<MeshFilter>().sharedMesh = crownMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /* =========================================================================
         * 3. HALL & ROOM INTERACTABLES
         * ========================================================================= */

        private static void BuildHallAndRoomInteractables(
            Transform root, Transform lightsRoot, ColliderRegistry reg, ApartmentGame game,
            LightingController lc, List<CeilingLightRig> ceilingRigs, MatSet m, MeshSet meshes)
        {
            // 1. Light Switches (placed flush on interior wall face with +Z pointing outward into the room)
            void MakeSwitch(string id, string title, string roomKey, float x, float y, float threeZ, float unityYawDeg)
            {
                var g = new GameObject($"Switch_{roomKey}");
                g.transform.SetParent(root, false);
                g.transform.position = new Vector3(x, y, -threeZ);
                g.transform.rotation = Quaternion.Euler(0f, unityYawDeg, 0f);

                var target = g.AddComponent<InteractableTarget>();
                target.interactId = id;
                target.title = title;
                target.kind = InteractKind.LightSwitch;
                target.stringParam = roomKey;

                // Note: AddLocalBox/AddHitboxBox convert Three.js Z -> Unity -Z, so pass negative Three.js Z for +Z_local outward offset
                var plate = AddLocalBox("Plate", 0.085f, 0.085f, 0.014f, new Vector3(0f, 0f, -0.007f), m.switchPlate, g.transform, false);
                var rocker = AddLocalBox("Rocker", 0.044f, 0.054f, 0.016f, new Vector3(0f, 0f, -0.015f), m.switchRocker, g.transform, false, false);
                var led = AddLocalBox("LED", 0.022f, 0.006f, 0.004f, new Vector3(0f, 0.016f, -0.0275f), m.switchLed, g.transform, false, false);
                led.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

                AddHitboxBox("Hitbox", new Vector3(0.14f, 0.14f, 0.06f), new Vector3(0f, 0f, -0.022f), g.transform, target);
                target.highlightRenderers = new Renderer[] { rocker.GetComponent<Renderer>(), plate.GetComponent<Renderer>() };

                var rig = ceilingRigs.Find(r => r.key == roomKey);
                if (rig != null)
                {
                    rig.switchRocker = rocker.transform;
                    rig.switchLed = led;
                }
            }

            MakeSwitch("sw_hallway",  "Выключатель (Прихожая и коридор)", "hallway",  -1.272f, 1.28f, 2.38f, -90f);
            MakeSwitch("sw_room",     "Выключатель (Комната)",            "room",     -1.128f, 1.28f, 2.38f,  90f);
            MakeSwitch("sw_kitchen",  "Выключатель (Кухня)",              "kitchen",  -1.62f,  1.28f, 0.428f,  0f);
            MakeSwitch("sw_bathroom", "Выключатель (Ванная)",             "bathroom", -5.48f,  1.28f, 0.692f, 180f);
            MakeSwitch("sw_toilet",   "Выключатель (Туалет)",             "toilet",   -5.42f,  1.28f, 1.848f,  0f);

            // 2. Breaker Box
            var bb = new GameObject("BreakerBox");
            bb.transform.SetParent(root, false);
            bb.transform.position = new Vector3(-3.66f, 1.54f, -3.19f);
            bb.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            AddLocalBox("Back", 0.34f, 0.42f, 0.02f, new Vector3(0f, 0f, 0.01f), m.breakerInner, bb.transform, true);
            AddLocalBox("SideL", 0.02f, 0.42f, 0.11f, new Vector3(-0.16f, 0f, 0.055f), m.metalBox, bb.transform, true);
            AddLocalBox("SideR", 0.02f, 0.42f, 0.11f, new Vector3(0.16f, 0f, 0.055f), m.metalBox, bb.transform, true);
            AddLocalBox("Top", 0.34f, 0.02f, 0.11f, new Vector3(0f, 0.20f, 0.055f), m.metalBox, bb.transform, true);
            AddLocalBox("Bot", 0.34f, 0.02f, 0.11f, new Vector3(0f, -0.20f, 0.055f), m.metalBox, bb.transform, true);

            var brkSwitchGo = new GameObject("BreakerSwitchTarget");
            brkSwitchGo.transform.SetParent(bb.transform, false);
            var brkSwitchTgt = brkSwitchGo.AddComponent<InteractableTarget>();
            brkSwitchTgt.interactId = "breaker_switch";
            brkSwitchTgt.title = "Главный автомат 220В";
            brkSwitchTgt.kind = InteractKind.BreakerSwitch;

            var brkBody = AddLocalBox("BreakerBody", 0.14f, 0.13f, 0.05f, new Vector3(0f, 0.02f, 0.045f), m.breakerBody, brkSwitchGo.transform, true);
            var brkLever = AddLocalBox("BreakerLever", 0.09f, 0.026f, 0.04f, new Vector3(0f, 0.042f, 0.075f), m.breakerLever, brkSwitchGo.transform, true);
            BindHitbox(brkBody, brkSwitchTgt);
            BindHitbox(brkLever, brkSwitchTgt);
            brkSwitchTgt.highlightRenderers = new Renderer[] { brkLever.GetComponent<Renderer>() };
            lc.breakerLeverTransform = brkLever.transform;

            var brkLed = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            brkLed.name = "BreakerLED";
            brkLed.transform.SetParent(bb.transform, false);
            brkLed.transform.localPosition = new Vector3(0f, 0.125f, -0.032f);
            brkLed.transform.localScale = Vector3.one * 0.018f;
            UnityEngine.Object.DestroyImmediate(brkLed.GetComponent<Collider>());
            var brkLedMr = brkLed.GetComponent<MeshRenderer>();
            brkLedMr.sharedMaterial = m.breakerLed;
            lc.breakerLedRenderer = brkLedMr;

            var brkDoorPivot = new GameObject("BreakerDoorPivot");
            brkDoorPivot.transform.SetParent(bb.transform, false);
            brkDoorPivot.transform.localPosition = new Vector3(-0.16f, 0f, -0.11f);
            var brkDoorTgt = brkDoorPivot.AddComponent<InteractableTarget>();
            brkDoorTgt.interactId = "breaker_door";
            brkDoorTgt.title = "Электрощиток (Дверца)";
            brkDoorTgt.kind = InteractKind.BreakerDoor;

            var brkPanel = AddLocalBox("DoorPanel", 0.34f, 0.42f, 0.016f, new Vector3(0.16f, 0f, 0.008f), m.metalBox, brkDoorPivot.transform, true);
            var brkKnob = AddLocalBox("DoorKnob", 0.016f, 0.05f, 0.02f, new Vector3(0.29f, 0f, 0.024f), m.darkKnob, brkDoorPivot.transform, true);
            var warnGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            warnGo.name = "WarnSign";
            warnGo.transform.SetParent(brkDoorPivot.transform, false);
            warnGo.transform.localPosition = new Vector3(0.16f, 0.04f, -0.017f);
            warnGo.transform.localScale = new Vector3(0.12f, 0.12f, 1f);
            warnGo.GetComponent<MeshRenderer>().sharedMaterial = m.warnSign;
            UnityEngine.Object.DestroyImmediate(warnGo.GetComponent<Collider>());

            BindHitbox(brkPanel, brkDoorTgt);
            BindHitbox(brkKnob, brkDoorTgt);
            brkDoorTgt.highlightRenderers = new Renderer[] { brkKnob.GetComponent<Renderer>(), brkPanel.GetComponent<Renderer>() };
            game.breakerDoorPivot = brkDoorPivot.transform;

            // 3. Front Door (Strict separate hitboxes for handle, deadbolt, peephole; panel blocks rays!)
            var fdRoot = new GameObject("FrontDoorAssembly");
            fdRoot.transform.SetParent(root, false);
            AddBox("Frame_L",   0.05f, 2.12f, 0.16f, -3.175f, 1.06f, 3.27f, m.metalFrame, fdRoot.transform, null, false, true);
            AddBox("Frame_R",   0.05f, 2.12f, 0.16f, -2.225f, 1.06f, 3.27f, m.metalFrame, fdRoot.transform, null, false, true);
            AddBox("Frame_Top", 1.00f, 0.05f, 0.16f, -2.70f,  2.10f, 3.27f, m.metalFrame, fdRoot.transform, null, false, true);

            var fdPivot = new GameObject("FrontDoorPivot");
            fdPivot.transform.SetParent(fdRoot.transform, false);
            fdPivot.transform.position = new Vector3(-2.225f, 0f, -3.22f);
            game.frontDoorPivot = fdPivot.transform;

            // Door slab blocks raycasts so aiming at door wood doesn't trigger handle/peephole
            AddLocalBox("DoorPanel", 0.92f, 2.06f, 0.075f, new Vector3(-0.475f, 1.03f, 0.04f), m.doorWood, fdPivot.transform, blockRay: true);

            // Handle
            var handleGrp = new GameObject("FrontDoorHandle");
            handleGrp.transform.SetParent(fdPivot.transform, false);
            handleGrp.transform.localPosition = new Vector3(-0.84f, 1.00f, 0.008f);
            var handleTgt = handleGrp.AddComponent<InteractableTarget>();
            handleTgt.interactId = "front_door_handle";
            handleTgt.title = "Ручка входной двери";
            handleTgt.kind = InteractKind.FrontDoorHandle;

            var hPlate = AddLocalBox("HandlePlate", 0.045f, 0.16f, 0.012f, Vector3.zero, m.brass, handleGrp.transform, false);
            var hLever = AddLocalBox("HandleLever", 0.115f, 0.022f, 0.026f, new Vector3(0.04f, 0.02f, -0.032f), m.brass, handleGrp.transform, false);
            AddHitboxBox("HandleHit", new Vector3(0.16f, 0.20f, 0.08f), new Vector3(0.03f, 0f, -0.02f), handleGrp.transform, handleTgt);
            handleTgt.highlightRenderers = new Renderer[] { hLever.GetComponent<Renderer>(), hPlate.GetComponent<Renderer>() };

            // Deadbolt
            var boltGrp = new GameObject("FrontDoorDeadbolt");
            boltGrp.transform.SetParent(fdPivot.transform, false);
            var boltTgt = boltGrp.AddComponent<InteractableTarget>();
            boltTgt.interactId = "front_door_deadbolt";
            boltTgt.title = "Ночная задвижка";
            boltTgt.kind = InteractKind.FrontDoorDeadbolt;

            var lockBase = AddLocalCylinder("LockBase", 0.028f, 0.030f, 0.018f, new Vector3(-0.84f, 1.18f, -0.008f), m.brass, boltGrp.transform);
            lockBase.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var boltKnob = AddLocalBox("DeadboltKnob", 0.052f, 0.016f, 0.026f, new Vector3(-0.84f, 1.18f, -0.024f), m.brass, boltGrp.transform, false);
            AddHitboxBox("BoltHit", new Vector3(0.11f, 0.11f, 0.07f), new Vector3(-0.84f, 1.18f, -0.02f), boltGrp.transform, boltTgt);
            boltTgt.highlightRenderers = new Renderer[] { boltKnob.GetComponent<Renderer>(), lockBase.GetComponent<Renderer>() };
            game.deadboltKnob = boltKnob.transform;

            // Peephole
            var peepGrp = new GameObject("FrontDoorPeephole");
            peepGrp.transform.SetParent(fdPivot.transform, false);
            var peepTgt = peepGrp.AddComponent<InteractableTarget>();
            peepTgt.interactId = "front_door_peephole";
            peepTgt.title = "Дверной глазок";
            peepTgt.kind = InteractKind.FrontDoorPeephole;

            var peepRim = AddLocalCylinder("PeepRim", 0.022f, 0.026f, 0.02f, new Vector3(-0.475f, 1.56f, -0.004f), m.brass, peepGrp.transform);
            peepRim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var peepLens = AddLocalCylinder("PeepLens", 0.013f, 0.013f, 0.022f, new Vector3(-0.475f, 1.56f, -0.006f), m.peepLens, peepGrp.transform);
            peepLens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            AddHitboxBox("PeepHit", new Vector3(0.13f, 0.13f, 0.07f), new Vector3(-0.475f, 1.56f, -0.02f), peepGrp.transform, peepTgt);
            peepTgt.highlightRenderers = new Renderer[] { peepRim.GetComponent<Renderer>() };

            // 4. Electronic Doorbell
            var dbGrp = new GameObject("Doorbell");
            dbGrp.transform.SetParent(root, false);
            dbGrp.transform.position = new Vector3(-1.82f, 1.54f, -3.19f);
            dbGrp.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var dbTgt = dbGrp.AddComponent<InteractableTarget>();
            dbTgt.interactId = "doorbell_electronic";
            dbTgt.title = "Дверной звонок (Динь-дон)";
            dbTgt.kind = InteractKind.Doorbell;

            var dbCase = AddLocalBox("Casing", 0.14f, 0.19f, 0.036f, new Vector3(0f, 0f, 0.018f), m.doorbellBody, dbGrp.transform, false);
            for (int i = 0; i < 4; i++)
            {
                AddLocalBox($"Slot_{i}", 0.095f, 0.008f, 0.006f, new Vector3(0f, 0.055f - i * 0.018f, 0.037f), m.doorbellGrille, dbGrp.transform, false, false);
            }
            var dbBtn = AddLocalBox("TestButton", 0.068f, 0.034f, 0.016f, new Vector3(0f, -0.052f, 0.042f), m.doorbellBtn, dbGrp.transform, false, false);
            AddHitboxBox("DoorbellHit", new Vector3(0.18f, 0.22f, 0.07f), new Vector3(0f, 0f, 0.03f), dbGrp.transform, dbTgt);
            dbTgt.buttonVisualTransform = dbBtn.transform;
            dbTgt.buttonRestLocalZ = -0.042f;
            dbTgt.highlightRenderers = new Renderer[] { dbBtn.GetComponent<Renderer>(), dbCase.GetComponent<Renderer>() };

            // 5. Plastic Window (3-mode handle + dual pivot)
            var winRoot = new GameObject("PlasticWindow");
            winRoot.transform.SetParent(root, false);
            winRoot.transform.position = new Vector3(1.20f, 1.625f, 3.86f);

            AddLocalBox("FrameTop", 1.64f, 0.07f, 0.11f, new Vector3(0f, 0.74f, 0f), m.pvc, winRoot.transform, true);
            AddLocalBox("FrameBot", 1.64f, 0.07f, 0.11f, new Vector3(0f, -0.74f, 0f), m.pvc, winRoot.transform, true);
            AddLocalBox("FrameL",   0.07f, 1.48f, 0.11f, new Vector3(-0.785f, 0f, 0f), m.pvc, winRoot.transform, true);
            AddLocalBox("FrameR",   0.07f, 1.48f, 0.11f, new Vector3(0.785f, 0f, 0f), m.pvc, winRoot.transform, true);
            AddLocalBox("Mullion",  0.065f, 1.44f, 0.09f, Vector3.zero, m.pvc, winRoot.transform, true);
            var leftGlass = AddQuad("LeftGlass", 0.72f, 1.40f, winRoot.transform.TransformPoint(new Vector3(-0.39f, 0f, 0f)), Vector3.zero, m.windowGlass, winRoot.transform);
            leftGlass.GetComponent<MeshRenderer>().receiveShadows = false;

            var sidePivot = new GameObject("WindowSidePivot");
            sidePivot.transform.SetParent(winRoot.transform, false);
            sidePivot.transform.localPosition = new Vector3(0.75f, -0.70f, -0.04f);
            game.windowSidePivot = sidePivot.transform;

            var tiltPivot = new GameObject("WindowTiltPivot");
            tiltPivot.transform.SetParent(sidePivot.transform, false);
            game.windowTiltPivot = tiltPivot.transform;

            float sw = 0.75f, sh = 1.40f, sb = 0.055f;
            AddLocalBox("SashTop",   sw, sb, 0.065f, new Vector3(-sw * 0.5f, sh - sb * 0.5f, -0.02f), m.pvc, tiltPivot.transform, false);
            AddLocalBox("SashBot",   sw, sb, 0.065f, new Vector3(-sw * 0.5f, sb * 0.5f, -0.02f),      m.pvc, tiltPivot.transform, false);
            AddLocalBox("SashLeft",  sb, sh, 0.065f, new Vector3(-sw + sb * 0.5f, sh * 0.5f, -0.02f), m.pvc, tiltPivot.transform, false);
            AddLocalBox("SashRight", sb, sh, 0.065f, new Vector3(-sb * 0.5f, sh * 0.5f, -0.02f),      m.pvc, tiltPivot.transform, false);
            var rightGlass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            rightGlass.name = "RightGlass";
            rightGlass.transform.SetParent(tiltPivot.transform, false);
            rightGlass.transform.localPosition = new Vector3(-sw * 0.5f, sh * 0.5f, 0.02f);
            rightGlass.transform.localScale = new Vector3(sw - sb * 2f, sh - sb * 2f, 1f);
            var rgMr = rightGlass.GetComponent<MeshRenderer>();
            rgMr.sharedMaterial = m.windowGlass;
            rgMr.shadowCastingMode = ShadowCastingMode.Off;
            rgMr.receiveShadows = false;
            UnityEngine.Object.DestroyImmediate(rightGlass.GetComponent<Collider>());

            var winTgtGo = new GameObject("WindowHandleTarget");
            winTgtGo.transform.SetParent(tiltPivot.transform, false);
            var winTgt = winTgtGo.AddComponent<InteractableTarget>();
            winTgt.interactId = "window_handle";
            winTgt.title = "Ручка пластикового окна";
            winTgt.kind = InteractKind.WindowHandle;

            var wBase = AddLocalBox("HandleBase", 0.032f, 0.075f, 0.018f, new Vector3(-sw + 0.028f, sh * 0.5f, 0.022f), m.winHandle, winTgtGo.transform, false);
            var wHandlePivot = new GameObject("WindowHandlePivot");
            wHandlePivot.transform.SetParent(winTgtGo.transform, false);
            wHandlePivot.transform.localPosition = new Vector3(-sw + 0.028f, sh * 0.5f, -0.038f);
            game.windowHandlePivot = wHandlePivot.transform;

            AddLocalBox("HandleStem", 0.018f, 0.018f, 0.028f, Vector3.zero, m.winHandle, wHandlePivot.transform, false);
            var wGrip = AddLocalBox("HandleGrip", 0.022f, 0.125f, 0.018f, new Vector3(0f, -0.052f, 0.018f), m.winHandle, wHandlePivot.transform, false);
            AddHitboxBox("WindowHandleHit", new Vector3(0.16f, 0.24f, 0.12f), new Vector3(-sw + 0.03f, sh * 0.5f - 0.02f, 0.04f), winTgtGo.transform, winTgt);
            winTgt.highlightRenderers = new Renderer[] { wGrip.GetComponent<Renderer>(), wBase.GetComponent<Renderer>() };

            // 6. Desk Lamp
            var dlGrp = new GameObject("DeskLamp");
            dlGrp.transform.SetParent(root, false);
            dlGrp.transform.position = new Vector3(3.26f, 0.765f, 1.25f);
            var dlTgt = dlGrp.AddComponent<InteractableTarget>();
            dlTgt.interactId = "desk_lamp";
            dlTgt.title = "Настольная лампа";
            dlTgt.kind = InteractKind.DeskLamp;

            var dlBase = AddLocalCylinder("Base", 0.085f, 0.095f, 0.026f, new Vector3(0f, 0.013f, 0f), m.lampMetal, dlGrp.transform);
            var dlStem = AddLocalCylinder("Stem", 0.012f, 0.014f, 0.36f, new Vector3(0.02f, 0.19f, 0f), m.lampMetal, dlGrp.transform);
            dlStem.transform.localRotation = Quaternion.Euler(0f, 0f, 0.15f * Mathf.Rad2Deg);
            var dlArm = AddLocalCylinder("Arm", 0.01f, 0.01f, 0.18f, new Vector3(-0.04f, 0.37f, 0f), m.lampMetal, dlGrp.transform);
            dlArm.transform.localRotation = Quaternion.Euler(0f, 0f, (Mathf.PI / 2.6f) * Mathf.Rad2Deg);

            var dlShade = new GameObject("Shade");
            dlShade.transform.SetParent(dlGrp.transform, false);
            dlShade.transform.localPosition = new Vector3(-0.12f, 0.35f, 0f);
            dlShade.transform.localRotation = Quaternion.Euler(0f, 0f, -0.2f * Mathf.Rad2Deg);
            dlShade.transform.localScale = new Vector3(0.11f, 0.14f, 0.11f);
            dlShade.AddComponent<MeshFilter>().sharedMesh = meshes.coneOpen;
            var dlShadeMr = dlShade.AddComponent<MeshRenderer>();
            dlShadeMr.sharedMaterial = m.lampShade;

            var dlBulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dlBulb.name = "DeskBulb";
            dlBulb.transform.SetParent(dlGrp.transform, false);
            dlBulb.transform.localPosition = new Vector3(-0.12f, 0.33f, 0f);
            dlBulb.transform.localScale = Vector3.one * 0.064f;
            UnityEngine.Object.DestroyImmediate(dlBulb.GetComponent<Collider>());
            var dlBulbMr = dlBulb.GetComponent<MeshRenderer>();
            dlBulbMr.sharedMaterial = m.lampBulbDesk;
            lc.deskBulbRenderer = dlBulbMr;

            BindHitbox(dlBase, dlTgt);
            BindHitbox(dlStem, dlTgt);
            BindHitbox(dlShade, dlTgt);
            dlTgt.highlightRenderers = new Renderer[] { dlShadeMr, dlBase.GetComponent<Renderer>() };

            var deskLightGo = new GameObject("PointLight_Desk");
            deskLightGo.transform.SetParent(lightsRoot, false);
            deskLightGo.transform.position = new Vector3(2.92f, 1.18f, 1.60f);
            var deskL = deskLightGo.AddComponent<Light>();
            deskL.type = LightType.Point;
            deskL.color = Hex("#ffb45c");
            deskL.intensity = 1.45f;
            deskL.range = 3.2f;
            deskL.shadows = LightShadows.None;
            lc.deskLight = deskL;

            // 7. Hollow Wardrobe (player can walk inside and close door from inside!)
            float wx = -0.74f, wz = -1.70f, wd = 0.78f, ww = 1.30f, wh = 2.15f, wt = 0.04f;
            var wardRoot = new GameObject("Wardrobe");
            wardRoot.transform.SetParent(root, false);

            AddBox("Wardrobe_Back",  wt, wh, ww, wx - wd * 0.5f + wt * 0.5f, wh * 0.5f, wz, m.wardInnerWood, wardRoot.transform, reg, true, true);
            AddBox("Wardrobe_SideN", wd, wh, wt, wx, wh * 0.5f, wz - ww * 0.5f + wt * 0.5f, m.wardWood, wardRoot.transform, reg, true, true);
            AddBox("Wardrobe_SideS", wd, wh, wt, wx, wh * 0.5f, wz + ww * 0.5f - wt * 0.5f, m.wardWood, wardRoot.transform, reg, true, true);
            AddBox("Wardrobe_Roof",  wd, wt, ww, wx, wh - wt * 0.5f, wz, m.wardWood, wardRoot.transform, null, false, true);
            AddBox("Wardrobe_Floor", wd - 0.04f, 0.025f, ww - 0.08f, wx, 0.0125f, wz, m.wardInnerWood, wardRoot.transform, null, false, true);
            AddBox("Wardrobe_Shelf", wd - 0.08f, 0.03f,  ww - 0.08f, wx - 0.01f, 1.82f, wz, m.wardInnerWood, wardRoot.transform);
            AddBox("Wardrobe_Box",   0.34f, 0.22f, 0.42f, wx - 0.04f, 1.945f, wz - 0.30f, m.boxCardboard, wardRoot.transform);

            var rod = AddCylinder("Wardrobe_Rod", 0.014f, ww - 0.10f, wx - 0.16f, 1.72f, wz, m.chrome, wardRoot.transform);
            rod.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            string[] coatHex = { "#2f3b4c", "#4b3d33", "#3b4d3f" };
            for (int i = 0; i < coatHex.Length; i++)
            {
                var coatMat = MakeLit($"WardrobeCoat_{i}", Hex(coatHex[i]), null, Vector2.one, 0.06f, 0f);
                AddBox($"Wardrobe_Coat_{i}", 0.14f, 0.86f, 0.11f, wx - 0.18f, 1.24f, wz - 0.42f + i * 0.14f, coatMat, wardRoot.transform);
            }

            AddBox("Wardrobe_FrontFixed", wt, wh - 0.08f, 0.53f, wx + wd * 0.5f - wt * 0.5f, wh * 0.5f, -2.045f, m.wardWood, wardRoot.transform, reg, true, true);

            var wardDoorPivot = new GameObject("WardrobeDoorPivot");
            wardDoorPivot.transform.SetParent(wardRoot.transform, false);
            wardDoorPivot.transform.position = new Vector3(wx + wd * 0.5f - wt * 0.5f, 0f, 1.09f);
            game.wardrobeDoorPivot = wardDoorPivot.transform;

            var wardTgt = wardDoorPivot.AddComponent<InteractableTarget>();
            wardTgt.interactId = "wardrobe_door";
            wardTgt.title = "Шкаф";
            wardTgt.kind = InteractKind.WardrobeDoor;

            var wardDoorMesh = AddLocalBox("DoorPanel", 0.036f, wh - 0.08f, 0.69f, new Vector3(0f, wh * 0.5f, -0.345f), m.wardWood, wardDoorPivot.transform, true);
            var hOut = AddLocalBox("HandleOut", 0.025f, 0.15f, 0.02f, new Vector3(0.028f, 1.12f, -0.61f), m.brass, wardDoorPivot.transform, true);
            var hIn  = AddLocalBox("HandleIn",  0.025f, 0.15f, 0.02f, new Vector3(-0.028f, 1.12f, -0.61f), m.brass, wardDoorPivot.transform, true);
            BindHitbox(wardDoorMesh, wardTgt);
            BindHitbox(hOut, wardTgt);
            BindHitbox(hIn, wardTgt);
            wardTgt.highlightRenderers = new Renderer[] { hOut.GetComponent<Renderer>(), hIn.GetComponent<Renderer>() };

            reg.AddUnityBounds("WardrobeDoorBlocker", wx + wd * 0.5f - 0.05f, wx + wd * 0.5f + 0.04f, 1.09f, 1.78f, DynamicDoorGate.Wardrobe);
        }

        /* =========================================================================
         * 4. KITCHEN INTERACTABLES
         * ========================================================================= */

        private static void BuildKitchenInteractables(
            Transform root, Transform lightsRoot, ColliderRegistry reg, ApartmentGame game,
            LightingController lc, MatSet m, MeshSet meshes, List<WaterBasin> basins,
            TMP_FontAsset monoTmp, TMP_FontAsset interTmp)
        {
            var kitRoot = new GameObject("Kitchen");
            kitRoot.transform.SetParent(root, false);

            // Lower cabinets collider
            reg.AddUnityBounds("KitchenLowerRow", -4.18f, -2.08f, 3.12f, 3.80f);

            // Countertop around sink
            AddBox("Counter_L",     0.18f, 0.04f, 0.64f, -4.07f, 0.84f, -3.46f, m.counter, kitRoot.transform, null, false, true);
            AddBox("Counter_Back",  0.54f, 0.04f, 0.10f, -3.71f, 0.84f, -3.73f, m.counter, kitRoot.transform, null, false, true);
            AddBox("Counter_Front", 0.54f, 0.04f, 0.12f, -3.71f, 0.84f, -3.20f, m.counter, kitRoot.transform, null, false, true);
            AddBox("Counter_R",     1.34f, 0.04f, 0.64f, -2.77f, 0.84f, -3.46f, m.counter, kitRoot.transform, null, false, true);

            // Hollow steel sink
            float sx = -3.71f, sz = -3.47f;
            AddBox("Sink_Bot",   0.54f, 0.02f, 0.42f, sx, 0.68f, sz, m.steel, kitRoot.transform, null, false, true);
            AddBox("Sink_L",     0.02f, 0.18f, 0.42f, sx - 0.26f, 0.77f, sz, m.steel, kitRoot.transform, null, false, true);
            AddBox("Sink_R",     0.02f, 0.18f, 0.42f, sx + 0.26f, 0.77f, sz, m.steel, kitRoot.transform, null, false, true);
            AddBox("Sink_Back",  0.54f, 0.18f, 0.02f, sx, 0.77f, sz - 0.20f, m.steel, kitRoot.transform, null, false, true);
            AddBox("Sink_Front", 0.54f, 0.18f, 0.02f, sx, 0.77f, sz + 0.20f, m.steel, kitRoot.transform, null, false, true);

            var kStream = AddTaperedCylinder("Kitchen_Stream", 0.008f, 0.011f, 0.37f, sx, 0.875f, -3.55f, m.waterStream, kitRoot.transform);
            kStream.layer = 2;
            kStream.SetActive(false);

            basins.Add(CreateWaterBasinObject(
                "kitchenSink", "kitchen_plug", "Пробка слива (Кухня)",
                sx, sz, 0.49f, 0.37f, 0.696f, 0.822f,
                sx, 0.693f, sz, 0.15f, -0.10f,
                sx, -3.55f, kStream.transform,
                0.12f, 0.16f, 0.13f, 12, 10,
                kitRoot.transform, m, meshes));

            // Kitchen faucet
            var kfGrp = new GameObject("KitchenFaucet");
            kfGrp.transform.SetParent(kitRoot.transform, false);
            var kfTgt = kfGrp.AddComponent<InteractableTarget>();
            kfTgt.interactId = "kitchen_faucet";
            kfTgt.title = "Кухонный кран";
            kfTgt.kind = InteractKind.KitchenFaucet;

            var kfBase = AddTaperedCylinder("Base", 0.022f, 0.026f, 0.04f, sx, 0.88f, -3.72f, m.steel, kfGrp.transform);
            var kfNeck = AddTaperedCylinder("Neck", 0.012f, 0.014f, 0.22f, sx, 0.99f, -3.72f, m.steel, kfGrp.transform);
            var kfSpout = AddTaperedCylinder("Spout", 0.011f, 0.012f, 0.18f, sx, 1.07f, -3.63f, m.steel, kfGrp.transform);
            kfSpout.transform.rotation = Quaternion.Euler(-(Mathf.PI / 2.2f) * Mathf.Rad2Deg, 0f, 0f);
            var kfLever = AddBox("Lever", 0.016f, 0.016f, 0.08f, sx + 0.03f, 0.91f, -3.69f, m.steel, kfGrp.transform, null, false, true);

            BindHitbox(kfBase, kfTgt);
            BindHitbox(kfNeck, kfTgt);
            BindHitbox(kfSpout, kfTgt);
            BindHitbox(kfLever, kfTgt);
            kfTgt.highlightRenderers = new Renderer[] { kfLever.GetComponent<Renderer>(), kfSpout.GetComponent<Renderer>() };

            // Hollow under-sink cabinet
            AddBox("UnderSink_L",    0.03f, 0.82f, 0.62f, -4.145f, 0.41f, -3.46f, m.cabBody,  kitRoot.transform);
            AddBox("UnderSink_R",    0.03f, 0.82f, 0.62f, -3.335f, 0.41f, -3.46f, m.cabBody,  kitRoot.transform);
            AddBox("UnderSink_Back", 0.84f, 0.82f, 0.03f, -3.74f,  0.41f, -3.765f,m.cabInner, kitRoot.transform);
            AddBox("UnderSink_Bot",  0.84f, 0.10f, 0.62f, -3.74f,  0.05f, -3.46f, m.cabInner, kitRoot.transform);

            AddCylinder("Siphon_Vert", 0.028f, 0.44f, sx, 0.46f, sz, m.pipe, kitRoot.transform);
            var sBack = AddCylinder("Siphon_Back", 0.026f, 0.28f, sx, 0.26f, sz - 0.14f, m.pipe, kitRoot.transform);
            sBack.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            AddTaperedCylinder("CleanerBottle", 0.035f, 0.042f, 0.22f, -3.98f, 0.21f, -3.45f, m.bottleBlue, kitRoot.transform);
            AddTaperedCylinder("Bucket",        0.11f,  0.085f, 0.24f, -3.52f, 0.22f, -3.44f, m.bucketSlate, kitRoot.transform);

            var usPivot = new GameObject("UnderSinkDoorPivot");
            usPivot.transform.SetParent(kitRoot.transform, false);
            usPivot.transform.position = new Vector3(-4.13f, 0.46f, 3.14f);
            game.underSinkDoorPivot = usPivot.transform;
            var usTgt = usPivot.AddComponent<InteractableTarget>();
            usTgt.interactId = "kitchen_under_sink";
            usTgt.title = "Тумба под раковиной";
            usTgt.kind = InteractKind.KitchenUnderSink;

            var usDoor = AddLocalBox("Door", 0.79f, 0.716f, 0.024f, new Vector3(0.395f, 0f, 0.002f), m.cabFront, usPivot.transform, true);
            var usHandle = AddLocalBox("Handle", 0.018f, 0.12f, 0.025f, new Vector3(0.72f, 0.22f, 0.022f), m.chrome, usPivot.transform, true);
            BindHitbox(usDoor, usTgt);
            BindHitbox(usHandle, usTgt);
            usTgt.highlightRenderers = new Renderer[] { usHandle.GetComponent<Renderer>() };

            // 3 Drawers section + solid horizontal dividers (zero light/interior bleed!)
            AddBox("Drawers_WallR", 0.03f, 0.82f, 0.62f, -2.115f, 0.41f, -3.46f, m.cabBody,  kitRoot.transform);
            AddBox("Drawers_Back",  1.22f, 0.82f, 0.03f, -2.72f,  0.41f, -3.765f,m.cabInner, kitRoot.transform);
            AddBox("Drawers_Bot",   1.19f, 0.10f, 0.61f, -2.725f, 0.05f, -3.455f,m.cabInner, kitRoot.transform);
            AddBox("Drawers_Div1",  1.19f, 0.02f, 0.61f, -2.725f, 0.58f, -3.455f,m.cabBody,  kitRoot.transform);
            AddBox("Drawers_Div2",  1.19f, 0.02f, 0.61f, -2.725f, 0.34f, -3.455f,m.cabBody,  kitRoot.transform);

            string[] dLabels = { "Верхний ящик (Приборы)", "Средний ящик (Посуда)", "Нижний ящик (Кастрюли)" };
            float[] dYs = { 0.70f, 0.46f, 0.22f };
            float[] dHs = { 0.17f, 0.17f, 0.18f };
            game.kitchenDrawerTransforms = new Transform[3];
            game.kitchenDrawerRestZ = 3.44f;

            for (int idx = 0; idx < 3; idx++)
            {
                float boxH = dHs[idx];
                var dg = new GameObject($"KitchenDrawer_{idx}");
                dg.transform.SetParent(kitRoot.transform, false);
                dg.transform.position = new Vector3(-2.725f, dYs[idx], 3.44f);
                game.kitchenDrawerTransforms[idx] = dg.transform;

                var dTgt = dg.AddComponent<InteractableTarget>();
                dTgt.interactId = $"kitchen_drawer_{idx}";
                dTgt.title = dLabels[idx];
                dTgt.kind = InteractKind.KitchenDrawer;
                dTgt.intParam = idx;

                var dFront = AddLocalBox("Front", 1.184f, 0.236f, 0.024f, new Vector3(0f, 0f, 0.302f), m.cabFront, dg.transform, true);
                var dHandle = AddLocalBox("Handle", 0.18f, 0.018f, 0.025f, new Vector3(0f, 0.02f, 0.322f), m.chrome, dg.transform, true);
                AddLocalBox("Bot",   1.10f, 0.016f, 0.54f, new Vector3(0f, -boxH * 0.5f, 0.01f), m.cabInner, dg.transform);
                AddLocalBox("WallL", 0.018f, boxH,  0.54f, new Vector3(-0.54f, 0f, 0.01f), m.cabInner, dg.transform);
                AddLocalBox("WallR", 0.018f, boxH,  0.54f, new Vector3( 0.54f, 0f, 0.01f), m.cabInner, dg.transform);
                AddLocalBox("WallB", 1.10f,  boxH, 0.018f, new Vector3(0f, 0f, -0.26f), m.cabInner, dg.transform);

                if (idx == 0)
                {
                    for (int k = 0; k < 5; k++)
                        AddLocalBox($"Utensil_{k}", 0.016f, 0.008f, 0.22f, new Vector3(-0.28f + k * 0.14f, -boxH * 0.5f + 0.016f, 0.06f), m.steel, dg.transform);
                }
                else if (idx == 1)
                {
                    for (int p = 0; p < 3; p++)
                        AddLocalCylinder($"Plate_{p}", 0.11f, 0.09f, 0.014f, new Vector3(-0.22f + p * 0.25f, -boxH * 0.5f + 0.022f, 0.04f), m.plateWhite, dg.transform);
                }
                else
                {
                    AddLocalCylinder("Pot", 0.13f, 0.12f, 0.12f, new Vector3(-0.20f, -boxH * 0.5f + 0.07f, 0.02f), m.steel, dg.transform);
                    AddLocalBox("Foil", 0.32f, 0.05f, 0.06f, new Vector3(0.22f, -boxH * 0.5f + 0.035f, 0.08f), m.foilRed, dg.transform);
                }

                BindHitbox(dFront, dTgt);
                BindHitbox(dHandle, dTgt);
                dTgt.highlightRenderers = new Renderer[] { dHandle.GetComponent<Renderer>() };
            }

            // 2 Upper Hanging Cabinets
            void BuildUpperCab(string key, string title, float cx, bool leftHinge)
            {
                float w = 0.88f, h = 0.66f, d = 0.34f, cy = 1.84f, cz = -3.62f;
                AddBox($"{key}_Bot",   w, 0.025f, d, cx, cy - h * 0.5f, cz, m.cabBody, kitRoot.transform);
                AddBox($"{key}_Top",   w, 0.025f, d, cx, cy + h * 0.5f, cz, m.cabBody, kitRoot.transform);
                AddBox($"{key}_SideL", 0.025f, h, d, cx - w * 0.5f + 0.012f, cy, cz, m.cabBody, kitRoot.transform);
                AddBox($"{key}_SideR", 0.025f, h, d, cx + w * 0.5f - 0.012f, cy, cz, m.cabBody, kitRoot.transform);
                AddBox($"{key}_Back",  w, h, 0.02f, cx, cy, cz - d * 0.5f + 0.01f, m.cabInner, kitRoot.transform);
                AddBox($"{key}_Shelf", w - 0.05f, 0.02f, d - 0.05f, cx, cy, cz, m.cabInner, kitRoot.transform);

                if (key == "upperLeft")
                {
                    for (int i = 0; i < 3; i++)
                        AddTaperedCylinder($"{key}_Cup_{i}", 0.036f, 0.032f, 0.085f, cx - 0.22f + i * 0.14f, cy - h * 0.5f + 0.055f, cz, m.ceramic, kitRoot.transform);
                    AddTaperedCylinder($"{key}_PlateStack", 0.11f, 0.10f, 0.07f, cx + 0.18f, cy + 0.045f, cz, m.ceramic, kitRoot.transform);
                }
                else
                {
                    AddBox($"{key}_Tea",    0.12f, 0.19f, 0.09f, cx - 0.20f, cy - h * 0.5f + 0.11f, cz, m.teaBox,    kitRoot.transform);
                    AddBox($"{key}_Cereal", 0.16f, 0.24f, 0.10f, cx + 0.06f, cy - h * 0.5f + 0.13f, cz, m.cerealBox, kitRoot.transform);
                    AddBox($"{key}_Spice",  0.13f, 0.15f, 0.11f, cx - 0.05f, cy + 0.085f,           cz, m.spiceBox,  kitRoot.transform);
                }

                var pivot = new GameObject($"UpperCab_{key}_Pivot");
                pivot.transform.SetParent(kitRoot.transform, false);
                float px = leftHinge ? cx - w * 0.5f + 0.01f : cx + w * 0.5f - 0.01f;
                pivot.transform.position = new Vector3(px, cy, -(cz + d * 0.5f));
                if (leftHinge) game.upperLeftDoorPivot = pivot.transform;
                else game.upperRightDoorPivot = pivot.transform;

                var cTgt = pivot.AddComponent<InteractableTarget>();
                cTgt.interactId = $"kitchen_{key}";
                cTgt.title = title;
                cTgt.kind = InteractKind.KitchenUpperCabinet;
                cTgt.stringParam = key;

                float dir = leftHinge ? 1f : -1f;
                var cDoor = AddLocalBox("Door", w - 0.02f, h - 0.02f, 0.024f, new Vector3(dir * (w * 0.5f - 0.01f), 0f, 0.012f), m.cabFront, pivot.transform, true);
                var cHandle = AddLocalBox("Handle", 0.018f, 0.12f, 0.024f, new Vector3(dir * (w - 0.08f), -0.18f, 0.03f), m.chrome, pivot.transform, true);
                BindHitbox(cDoor, cTgt);
                BindHitbox(cHandle, cTgt);
                cTgt.highlightRenderers = new Renderer[] { cHandle.GetComponent<Renderer>() };
            }

            BuildUpperCab("upperLeft",  "Верхняя полка (Посуда)",   -3.68f, true);
            BuildUpperCab("upperRight", "Верхняя полка (Продукты)", -2.66f, false);

            // Hollow Fridge
            float fx = -1.68f, fz = -3.46f, fw = 0.68f, fh = 1.92f, fd = 0.64f, ft = 0.045f;
            AddBox("Fridge_Back",    fw, fh, ft, fx, fh * 0.5f, fz - fd * 0.5f + ft * 0.5f, m.fridgeBody, kitRoot.transform);
            AddBox("Fridge_L",       ft, fh, fd, fx - fw * 0.5f + ft * 0.5f, fh * 0.5f, fz, m.fridgeBody, kitRoot.transform);
            AddBox("Fridge_R",       ft, fh, fd, fx + fw * 0.5f - ft * 0.5f, fh * 0.5f, fz, m.fridgeBody, kitRoot.transform);
            AddBox("Fridge_Top",     fw, ft, fd, fx, fh - ft * 0.5f, fz, m.fridgeBody, kitRoot.transform);
            AddBox("Fridge_Freezer", fw, 0.54f, fd, fx, 0.27f, fz, m.fridgeBody, kitRoot.transform);
            reg.AddUnityBounds("Fridge", fx - fw * 0.5f, fx + fw * 0.5f, -(fz + fd * 0.5f), -(fz - fd * 0.5f));

            float[] shelfYs = { 0.64f, 0.94f, 1.24f, 1.54f };
            for (int i = 0; i < shelfYs.Length; i++)
                AddBox($"Fridge_Shelf_{i}", fw - ft * 2f - 0.01f, 0.014f, fd - 0.12f, fx, shelfYs[i], fz - 0.02f, m.fridgeGlass, kitRoot.transform, null, false, false, false);

            AddBox("Fridge_Milk", 0.08f, 0.21f, 0.08f, fx - 0.16f, 1.355f, fz - 0.02f, m.milkWhite, kitRoot.transform);
            AddCylinder("Fridge_Jar", 0.055f, 0.14f, fx + 0.10f, 1.32f, fz - 0.05f, m.jarGreen, kitRoot.transform);
            AddTaperedCylinder("Fridge_Pot", 0.11f, 0.10f, 0.11f, fx - 0.04f, 1.005f, fz - 0.04f, m.potSteel, kitRoot.transform);
            AddBox("Fridge_VegBox", 0.46f, 0.14f, 0.36f, fx, 0.72f, fz - 0.02f, m.fridgeGlass, kitRoot.transform, null, false, false, false);
            AddBox("Fridge_InnerLamp", 0.16f, 0.04f, 0.02f, fx, 1.78f, fz - fd * 0.5f + ft + 0.012f, m.innerLamp, kitRoot.transform, null, false, false, false);

            var fridgeLightGo = new GameObject("PointLight_Fridge");
            fridgeLightGo.transform.SetParent(lightsRoot, false);
            fridgeLightGo.transform.position = new Vector3(-1.68f, 1.35f, 3.28f);
            var fridgeL = fridgeLightGo.AddComponent<Light>();
            fridgeL.type = LightType.Point;
            fridgeL.color = Hex("#cbe8ff");
            fridgeL.intensity = 0f;
            fridgeL.range = 1.65f;
            fridgeL.shadows = LightShadows.None;
            lc.fridgeLight = fridgeL;

            var fPivot = new GameObject("FridgeDoorPivot");
            fPivot.transform.SetParent(kitRoot.transform, false);
            fPivot.transform.position = new Vector3(fx - fw * 0.5f, 0.55f, -(fz + fd * 0.5f));
            game.fridgeDoorPivot = fPivot.transform;

            var fTgt = fPivot.AddComponent<InteractableTarget>();
            fTgt.interactId = "kitchen_fridge";
            fTgt.title = "Холодильник";
            fTgt.kind = InteractKind.KitchenFridge;

            var fDoor = AddLocalBox("DoorMain", fw, fh - 0.56f, 0.055f, new Vector3(fw * 0.5f, (fh - 0.56f) * 0.5f, 0.028f), m.fridgeBody, fPivot.transform, true);
            AddLocalBox("DoorPocket", fw - 0.10f, 0.06f, 0.07f, new Vector3(fw * 0.5f, 0.45f, -0.032f), m.fridgeInner, fPivot.transform);
            var fHandle = AddLocalBox("Handle", 0.022f, 0.34f, 0.036f, new Vector3(fw - 0.06f, 0.62f, 0.072f), m.chrome, fPivot.transform, true);
            BindHitbox(fDoor, fTgt);
            BindHitbox(fHandle, fTgt);
            fTgt.highlightRenderers = new Renderer[] { fHandle.GetComponent<Renderer>() };

            // Microwave
            var mw = new GameObject("Microwave");
            mw.transform.SetParent(kitRoot.transform, false);
            mw.transform.position = new Vector3(-2.62f, 0.86f, 3.44f);
            var mwCtrl = mw.AddComponent<MicrowaveController>();
            game.microwaveController = mwCtrl;

            float mwW = 0.54f, mwH = 0.31f, mwD = 0.38f;
            AddLocalBox("Bot",   mwW, 0.025f, mwD, new Vector3(0f, 0.0125f, 0f), m.mwBody, mw.transform, true);
            AddLocalBox("Top",   mwW, 0.025f, mwD, new Vector3(0f, mwH - 0.0125f, 0f), m.mwBody, mw.transform, true);
            AddLocalBox("Back",  mwW, mwH, 0.025f, new Vector3(0f, mwH * 0.5f, -mwD * 0.5f + 0.0125f), m.mwBody, mw.transform, true);
            AddLocalBox("Left",  0.025f, mwH, mwD, new Vector3(-mwW * 0.5f + 0.0125f, mwH * 0.5f, 0f), m.mwBody, mw.transform, true);
            AddLocalBox("Right", 0.15f,  mwH, mwD, new Vector3(mwW * 0.5f - 0.075f, mwH * 0.5f, 0f), m.mwBody, mw.transform, true);
            AddLocalBox("CavityBot",  0.35f, 0.008f, mwD - 0.06f, new Vector3(-0.07f, 0.028f, -0.01f), m.mwCavity, mw.transform);
            AddLocalBox("CavityBack", 0.35f, mwH - 0.05f, 0.008f, new Vector3(-0.07f, mwH * 0.5f, -mwD * 0.5f + 0.03f), m.mwCavity, mw.transform);

            var tt = new GameObject("Turntable");
            tt.transform.SetParent(mw.transform, false);
            tt.transform.localPosition = new Vector3(-0.07f, 0.042f, 0f);
            mwCtrl.turntable = tt.transform;
            AddLocalCylinder("Plate", 0.125f, 0.12f, 0.012f, Vector3.zero, m.fridgeGlass, tt.transform);
            AddLocalCylinder("Mug",   0.038f, 0.034f, 0.095f, new Vector3(0.03f, 0.054f, 0.01f), m.mugRed, tt.transform);

            var mwDoorPivot = new GameObject("DoorPivot");
            mwDoorPivot.transform.SetParent(mw.transform, false);
            mwDoorPivot.transform.localPosition = new Vector3(-mwW * 0.5f + 0.01f, mwH * 0.5f, -mwD * 0.5f);
            mwCtrl.doorPivot = mwDoorPivot.transform;

            var mwDoorTgt = mwDoorPivot.AddComponent<InteractableTarget>();
            mwDoorTgt.interactId = "microwave_door";
            mwDoorTgt.title = "Дверца микроволновки";
            mwDoorTgt.kind = InteractKind.MicrowaveDoor;

            float dw = 0.37f;
            var dfT = AddLocalBox("FrameT", dw, 0.045f, 0.022f, new Vector3(dw * 0.5f, mwH * 0.5f - 0.028f, 0.011f), m.mwBody, mwDoorPivot.transform, true);
            var dfB = AddLocalBox("FrameB", dw, 0.045f, 0.022f, new Vector3(dw * 0.5f, -mwH * 0.5f + 0.028f, 0.011f), m.mwBody, mwDoorPivot.transform, true);
            var dfL = AddLocalBox("FrameL", 0.045f, mwH - 0.02f, 0.022f, new Vector3(0.0225f, 0f, 0.011f), m.mwBody, mwDoorPivot.transform, true);
            var dfR = AddLocalBox("FrameR", 0.045f, mwH - 0.02f, 0.022f, new Vector3(dw - 0.0225f, 0f, 0.011f), m.mwBody, mwDoorPivot.transform, true);
            var dGlass = AddLocalBox("Glass", dw - 0.08f, mwH - 0.09f, 0.006f, new Vector3(dw * 0.5f, 0f, 0.012f), m.mwGlass, mwDoorPivot.transform, true, false);
            var mwHandle = AddLocalBox("Handle", 0.018f, 0.17f, 0.028f, new Vector3(dw - 0.024f, 0f, 0.032f), m.chrome, mwDoorPivot.transform, true);
            BindHitbox(dfT, mwDoorTgt);
            BindHitbox(dfB, mwDoorTgt);
            BindHitbox(dfL, mwDoorTgt);
            BindHitbox(dfR, mwDoorTgt);
            BindHitbox(dGlass, mwDoorTgt);
            BindHitbox(mwHandle, mwDoorTgt);
            mwDoorTgt.highlightRenderers = new Renderer[] { mwHandle.GetComponent<Renderer>() };

            // Microwave Screen (crisp 3D TMP readouts + emissive dark green backing)
            float panelX = mwW * 0.5f - 0.075f;
            float panelLocalThreeZ = mwD * 0.5f + 0.006f;

            var scrBg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            scrBg.name = "ScreenBackdrop";
            scrBg.transform.SetParent(mw.transform, false);
            scrBg.transform.localPosition = new Vector3(panelX, mwH - 0.062f, -(mwD * 0.5f + 0.002f));
            scrBg.transform.localScale = new Vector3(0.115f, 0.044f, 1f);
            var scrBgMr = scrBg.GetComponent<MeshRenderer>();
            scrBgMr.sharedMaterial = m.mwScreenBg;
            UnityEngine.Object.DestroyImmediate(scrBg.GetComponent<Collider>());
            mwCtrl.screenBackdropRenderer = scrBgMr;

            mwCtrl.mainReadoutText = CreateWorldText("MainReadout", mw.transform, new Vector3(panelX, mwH - 0.056f, -(mwD * 0.5f + 0.004f)), 0.11f, 0.03f, monoTmp, 0.30f, FontStyles.Bold, "00:00");
            mwCtrl.statusSubText   = CreateWorldText("StatusSub",   mw.transform, new Vector3(panelX, mwH - 0.076f, -(mwD * 0.5f + 0.004f)), 0.11f, 0.015f, interTmp, 0.10f, FontStyles.Normal, "ОЖИДАНИЕ");

            // 5 Physical 3D Microwave Buttons
            void AddMwBtn(string id, string title, string label, float bx, float by, float bw, float bh, string bgHex, string fgHex, string borderHex)
            {
                Texture2D faceTex = SaveTex($"Btn_{id}", TextureFactory.ButtonFace(bgHex, borderHex), false, false);
                Material faceMat = MakeLit($"BtnMat_{id}", Color.white, faceTex, Vector2.one, 0.55f, 0f);

                var btn = AddLocalBox($"MwBtn_{id}", bw, bh, 0.012f, new Vector3(bx, by, panelLocalThreeZ), faceMat, mw.transform, true, false);
                var bTgt = btn.AddComponent<InteractableTarget>();
                bTgt.interactId = id;
                bTgt.title = title;
                bTgt.kind = InteractKind.MicrowaveButton;
                bTgt.stringParam = label;
                bTgt.buttonVisualTransform = btn.transform;
                bTgt.buttonRestLocalZ = -panelLocalThreeZ;
                bTgt.highlightRenderers = new Renderer[] { btn.GetComponent<Renderer>() };
                BindHitbox(btn, bTgt);

                var lbl = CreateWorldText("Label", btn.transform, Vector3.zero, 1.0f, 1.0f, monoTmp, 2.2f, FontStyles.Bold, label);
                lbl.transform.localPosition = new Vector3(0f, 0f, -0.52f);
                lbl.transform.localScale = new Vector3(1f / bw * 0.09f, 1f / bh * 0.09f, 1f);
                lbl.color = Hex(fgHex);
            }

            AddMwBtn("mw_btn_10s",   "Кнопка СВЧ (+10 сек)",  "+10с",  panelX - 0.032f, 0.195f, 0.055f, 0.032f, "#1f2630", "#e2e8f0", "#475569");
            AddMwBtn("mw_btn_30s",   "Кнопка СВЧ (+30 сек)",  "+30с",  panelX + 0.032f, 0.195f, 0.055f, 0.032f, "#1f2630", "#e2e8f0", "#475569");
            AddMwBtn("mw_btn_1m",    "Кнопка СВЧ (+1 мин)",   "+1м",   panelX,          0.152f, 0.118f, 0.032f, "#1f2630", "#e2e8f0", "#475569");
            AddMwBtn("mw_btn_start", "Кнопка СВЧ (СТАРТ)",    "СТАРТ", panelX,          0.105f, 0.118f, 0.036f, "#14422a", "#86efac", "#22c55e");
            AddMwBtn("mw_btn_stop",  "Кнопка СВЧ (СТОП/СБРОС)","СТОП", panelX,          0.060f, 0.118f, 0.034f, "#471a1a", "#fca5a5", "#ef4444");

            var mwLightGo = new GameObject("SpotLight_Microwave");
            mwLightGo.transform.SetParent(lightsRoot, false);
            mwLightGo.transform.position = new Vector3(-2.69f, 1.12f, 3.55f);
            mwLightGo.transform.LookAt(new Vector3(-2.69f, 0.90f, 3.25f));
            var mwL = mwLightGo.AddComponent<Light>();
            mwL.type = LightType.Spot;
            mwL.color = Hex("#ffba52");
            mwL.intensity = 0f;
            mwL.range = 0.48f;
            mwL.spotAngle = 115f;
            mwL.innerSpotAngle = 70f;
            mwL.shadows = LightShadows.Hard;
            mwL.shadowNearPlane = 0.05f;
            var mwULight = mwLightGo.AddComponent<UniversalAdditionalLightData>();
            mwULight.usePipelineSettings = true;
            lc.microwaveLight = mwL;
        }

        private static TextMeshPro CreateWorldText(string name, Transform parent, Vector3 localPosUnity, float w, float h, TMP_FontAsset font, float size, FontStyles style, string text)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosUnity;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.rectTransform.sizeDelta = new Vector2(w, h);
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.text = text;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        /* =========================================================================
         * 5. SANITARY INTERACTABLES (NO WASHING MACHINE!)
         * ========================================================================= */

        private static void BuildSanitaryInteractables(
            Transform root, ColliderRegistry reg, ApartmentGame game,
            MatSet m, MeshSet meshes, List<WaterBasin> basins)
        {
            var sanRoot = new GameObject("Sanitary");
            sanRoot.transform.SetParent(root, false);

            // 1.1 Bathroom Door
            var bPivot = new GameObject("BathroomDoorPivot");
            bPivot.transform.SetParent(sanRoot.transform, false);
            bPivot.transform.position = new Vector3(-4.475f, 0f, -0.55f);
            game.bathroomDoorPivot = bPivot.transform;

            var bTgt = bPivot.AddComponent<InteractableTarget>();
            bTgt.interactId = "bathroom_door";
            bTgt.title = "Дверь в ванную";
            bTgt.kind = InteractKind.BathroomDoor;

            var bDoor = AddLocalBox("Door", 0.742f, 2.060f, 0.055f, new Vector3(-0.371f, 1.043f, 0.028f), m.woodDoor, bPivot.transform, true);
            var bHOut = AddLocalBox("HandleOut", 0.11f, 0.022f, 0.042f, new Vector3(-0.65f, 1.02f, 0.072f), m.chrome, bPivot.transform, true);
            var bHIn  = AddLocalBox("HandleIn",  0.11f, 0.022f, 0.042f, new Vector3(-0.65f, 1.02f, -0.016f), m.chrome, bPivot.transform, true);
            BindHitbox(bDoor, bTgt);
            BindHitbox(bHOut, bTgt);
            BindHitbox(bHIn, bTgt);
            bTgt.highlightRenderers = new Renderer[] { bHOut.GetComponent<Renderer>(), bHIn.GetComponent<Renderer>() };

            reg.AddUnityBounds("BathroomDoorBlocker", -5.25f, -4.45f, -0.69f, -0.55f, DynamicDoorGate.BathroomDoor);

            // 1.2 Hollow Bathtub
            float tx = -6.32f, tz = -0.93f, tw = 0.76f, tl = 1.74f, th = 0.56f, wt = 0.07f;
            AddBox("Bath_Bot",   tw, 0.10f, tl, tx, 0.05f, tz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("Bath_WallL", wt, th, tl, tx - tw * 0.5f + wt * 0.5f, th * 0.5f, tz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("Bath_WallR", wt, th, tl, tx + tw * 0.5f - wt * 0.5f, th * 0.5f, tz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("Bath_WallN", tw, th, wt, tx, th * 0.5f, tz - tl * 0.5f + wt * 0.5f, m.enamel, sanRoot.transform, null, false, true);
            AddBox("Bath_WallS", tw, th, wt, tx, th * 0.5f, tz + tl * 0.5f - wt * 0.5f, m.enamel, sanRoot.transform, null, false, true);
            reg.AddUnityBounds("Bathtub", tx - tw * 0.5f, tx + tw * 0.5f, -(tz + tl * 0.5f), -(tz - tl * 0.5f));

            var bathGrp = new GameObject("BathFaucet");
            bathGrp.transform.SetParent(sanRoot.transform, false);
            var bathTgt = bathGrp.AddComponent<InteractableTarget>();
            bathTgt.interactId = "bath_faucet";
            bathTgt.title = "Смеситель ванны";
            bathTgt.kind = InteractKind.BathFaucet;

            var bMixer = AddBox("Mixer", 0.18f, 0.05f, 0.06f, tx, 0.76f, -1.75f, m.chrome, bathGrp.transform, null, false, true);
            var bSpout = AddTaperedCylinder("Spout", 0.014f, 0.016f, 0.22f, tx, 0.75f, -1.63f, m.chrome, bathGrp.transform);
            bSpout.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var bDiverter = AddCylinder("DiverterKnob", 0.012f, 0.032f, tx - 0.05f, 0.80f, -1.74f, m.chrome, bathGrp.transform);
            var shLink = AddCylinder("ShowerLink", 0.01f, 0.06f, tx - 0.115f, 0.76f, -1.75f, m.chrome, bathGrp.transform);
            shLink.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            var shPipe = AddCylinder("ShowerPipe", 0.01f, 1.16f, tx - 0.14f, 1.34f, -1.75f, m.chrome, bathGrp.transform);
            var shArm = AddCylinder("ShowerArm", 0.01f, 0.17f, tx - 0.14f, 1.915f, -1.67f, m.chrome, bathGrp.transform);
            shArm.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var shHead = AddTaperedCylinder("ShowerHead", 0.062f, 0.018f, 0.055f, tx - 0.14f, 1.89f, -1.57f, m.chrome, bathGrp.transform);
            shHead.transform.rotation = Quaternion.Euler(28f, 0f, 0f);
            var shFace = AddLocalCylinder("ShowerFace", 0.054f, 0.054f, 0.006f, new Vector3(0f, -0.028f, 0f), m.lampMetal, shHead.transform);

            BindHitbox(bMixer, bathTgt);
            BindHitbox(bSpout, bathTgt);
            BindHitbox(bDiverter, bathTgt);
            BindHitbox(shArm, bathTgt);
            BindHitbox(shHead, bathTgt);
            bathTgt.highlightRenderers = new Renderer[] {
                bMixer.GetComponent<Renderer>(),
                bSpout.GetComponent<Renderer>(),
                bDiverter.GetComponent<Renderer>(),
                shHead.GetComponent<Renderer>()
            };

            var bathStream = AddTaperedCylinder("Bath_Stream", 0.01f, 0.013f, 0.64f, tx, 0.43f, -1.53f, m.waterStream, sanRoot.transform);
            bathStream.layer = 2;
            bathStream.SetActive(false);

            var bathShowerStream = new GameObject("Bath_ShowerStream");
            bathShowerStream.transform.SetParent(sanRoot.transform, false);
            bathShowerStream.transform.position = new Vector3(tx - 0.14f, 1.86f, 1.55f);
            bathShowerStream.transform.rotation = Quaternion.Euler(28f, 0f, 0f);
            bathShowerStream.layer = 2;

            var ps = bathShowerStream.AddComponent<ParticleSystem>();
            var psMain = ps.main;
            psMain.loop = true;
            psMain.playOnAwake = true;
            psMain.duration = 1.0f;
            psMain.startLifetime = 0.58f;
            psMain.startSpeed = 2.6f;
            psMain.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.022f);
            psMain.gravityModifier = 0.65f;
            psMain.maxParticles = 350;
            psMain.simulationSpace = ParticleSystemSimulationSpace.World;
            psMain.startColor = new Color(0.75f, 0.90f, 1.0f, 0.72f);

            var psEmit = ps.emission;
            psEmit.enabled = true;
            psEmit.rateOverTime = 240f;

            var psShape = ps.shape;
            psShape.enabled = true;
            psShape.shapeType = ParticleSystemShapeType.Cone;
            psShape.angle = 11f;
            psShape.radius = 0.042f;
            psShape.rotation = new Vector3(90f, 0f, 0f);

            var psRend = bathShowerStream.GetComponent<ParticleSystemRenderer>();
            psRend.renderMode = ParticleSystemRenderMode.Stretch;
            psRend.velocityScale = 0.035f;
            psRend.lengthScale = 1.8f;
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            var dropMat = new Material(pShader);
            dropMat.SetFloat("_Surface", 1f);
            dropMat.SetFloat("_Blend", 0f);
            dropMat.SetOverrideTag("RenderType", "Transparent");
            dropMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            dropMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            dropMat.SetInt("_ZWrite", 0);
            dropMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            dropMat.renderQueue = (int)RenderQueue.Transparent;
            dropMat.SetTexture("_BaseMap", SaveTex("ShowerDropTex", TextureFactory.SoftRadialGlow(), false, true));
            dropMat.SetColor("_BaseColor", new Color(0.80f, 0.93f, 1f, 0.85f));
            psRend.sharedMaterial = SaveMatAsset(dropMat, $"{MatDir}/ShowerDroplets.mat");
            bathShowerStream.SetActive(false);

            var bathBasin = CreateWaterBasinObject(
                "bath", "bath_plug", "Пробка слива (Ванна)",
                tx, tz, tw - wt * 2f - 0.01f, tl - wt * 2f - 0.01f, 0.112f, 0.455f,
                tx, 0.104f, -1.56f, 0.14f, 0.04f,
                tx, -1.53f, bathStream.transform,
                0.075f, 0.11f, 0.19f, 12, 20,
                sanRoot.transform, m, meshes);
            bathBasin.altStreamTransform = bathShowerStream.transform;
            basins.Add(bathBasin);

            // 1.3 Bathroom Vanity Sink + Mirror + Towel Warmer
            float bsx = -5.42f, bsz = -1.54f;
            AddBox("BathVanity",   0.56f, 0.72f, 0.44f, bsx, 0.36f,  bsz, m.vanity, sanRoot.transform, reg, true, true);
            AddBox("BathSink_Bot", 0.58f, 0.03f, 0.46f, bsx, 0.735f, bsz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("BathSink_N",   0.58f, 0.12f, 0.05f, bsx, 0.80f, bsz - 0.205f, m.enamel, sanRoot.transform, null, false, true);
            AddBox("BathSink_S",   0.58f, 0.12f, 0.04f, bsx, 0.80f, bsz + 0.21f,  m.enamel, sanRoot.transform, null, false, true);
            AddBox("BathSink_W",   0.04f, 0.12f, 0.46f, bsx - 0.27f, 0.80f, bsz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("BathSink_E",   0.04f, 0.12f, 0.46f, bsx + 0.27f, 0.80f, bsz, m.enamel, sanRoot.transform, null, false, true);

            var bsGrp = new GameObject("BathSinkFaucet");
            bsGrp.transform.SetParent(sanRoot.transform, false);
            var bsTgt = bsGrp.AddComponent<InteractableTarget>();
            bsTgt.interactId = "bath_sink_faucet";
            bsTgt.title = "Раковина (Ванная)";
            bsTgt.kind = InteractKind.BathSinkFaucet;

            var bsNeck = AddTaperedCylinder("Neck", 0.014f, 0.018f, 0.16f, bsx, 0.92f, bsz - 0.18f, m.chrome, bsGrp.transform);
            var bsSpout = AddTaperedCylinder("Spout", 0.011f, 0.013f, 0.14f, bsx, 0.98f, bsz - 0.11f, m.chrome, bsGrp.transform);
            bsSpout.transform.rotation = Quaternion.Euler(-(Mathf.PI / 2.2f) * Mathf.Rad2Deg, 0f, 0f);
            BindHitbox(bsNeck, bsTgt);
            BindHitbox(bsSpout, bsTgt);
            bsTgt.highlightRenderers = new Renderer[] { bsNeck.GetComponent<Renderer>(), bsSpout.GetComponent<Renderer>() };

            var bsStream = AddTaperedCylinder("BathSink_Stream", 0.007f, 0.009f, 0.23f, bsx, 0.86f, bsz - 0.05f, m.waterStream, sanRoot.transform);
            bsStream.layer = 2;
            bsStream.SetActive(false);

            basins.Add(CreateWaterBasinObject(
                "bathSink", "bath_sink_plug", "Пробка слива (Раковина в ванной)",
                bsx, bsz + 0.005f, 0.49f, 0.36f, 0.756f, 0.834f,
                bsx, 0.752f, bsz, 0.14f, -0.09f,
                bsx, bsz - 0.05f, bsStream.transform,
                0.13f, 0.17f, 0.12f, 10, 10,
                sanRoot.transform, m, meshes));

            AddBox("BathMirror_Frame", 0.60f, 0.76f, 0.025f, bsx, 1.52f, -1.78f, m.darkKnob, sanRoot.transform);
            AddQuad("BathMirror_Glass", 0.54f, 0.70f, new Vector3(bsx, 1.52f, 1.765f), Vector3.zero, m.mirror, sanRoot.transform);

            for (int i = 0; i < 4; i++)
            {
                var bar = AddCylinder($"TowelBar_{i}", 0.012f, 0.48f, -4.39f, 1.15f + i * 0.16f, -0.58f, m.chrome, sanRoot.transform);
                bar.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }

            // 2.1 Toilet Door (opens inward left toward east wall X = -4.34!)
            var tPivot = new GameObject("ToiletDoorPivot");
            tPivot.transform.SetParent(sanRoot.transform, false);
            tPivot.transform.position = new Vector3(-4.46f, 0f, -1.99f);
            game.toiletDoorPivot = tPivot.transform;

            var tTgt = tPivot.AddComponent<InteractableTarget>();
            tTgt.interactId = "toilet_door";
            tTgt.title = "Дверь в туалет";
            tTgt.kind = InteractKind.ToiletDoor;

            var tDoor = AddLocalBox("Door", 0.708f, 2.060f, 0.055f, new Vector3(-0.356f, 1.043f, -0.028f), m.woodDoor, tPivot.transform, true);
            var tHOut = AddLocalBox("HandleOut", 0.11f, 0.022f, 0.042f, new Vector3(-0.61f, 1.02f, -0.072f), m.chrome, tPivot.transform, true);
            var tHIn  = AddLocalBox("HandleIn",  0.11f, 0.022f, 0.042f, new Vector3(-0.61f, 1.02f,  0.016f), m.chrome, tPivot.transform, true);
            BindHitbox(tDoor, tTgt);
            BindHitbox(tHOut, tTgt);
            BindHitbox(tHIn, tTgt);
            tTgt.highlightRenderers = new Renderer[] { tHOut.GetComponent<Renderer>(), tHIn.GetComponent<Renderer>() };

            reg.AddUnityBounds("ToiletDoorBlocker", -5.18f, -4.46f, -1.99f, -1.85f, DynamicDoorGate.ToiletDoor);

            // 2.2 Toilet
            var tGrp = new GameObject("Toilet");
            tGrp.transform.SetParent(sanRoot.transform, false);
            tGrp.transform.position = new Vector3(-5.96f, 0f, -2.60f);
            tGrp.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

            AddLocalCylinder("Base", 0.14f, 0.12f, 0.36f, new Vector3(0f, 0.18f, 0.08f), m.enamel, tGrp.transform);
            var bowl = new GameObject("Bowl");
            bowl.transform.SetParent(tGrp.transform, false);
            bowl.transform.localPosition = new Vector3(0f, 0.37f, -0.08f);
            bowl.AddComponent<MeshFilter>().sharedMesh = SaveMesh("ToiletBowl", BuildTaperedCylinderMesh(0.20f, 0.14f, 0.14f, 18, true));
            bowl.AddComponent<MeshRenderer>().sharedMaterial = m.enamel;

            var rim = new GameObject("Rim");
            rim.transform.SetParent(tGrp.transform, false);
            rim.transform.localPosition = new Vector3(0f, 0.43f, -0.08f);
            rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rim.AddComponent<MeshFilter>().sharedMesh = meshes.torusRim;
            rim.AddComponent<MeshRenderer>().sharedMaterial = m.enamel;

            var tWater = AddTaperedCylinder("ToiletWater", 0.14f, 0.14f, 0.004f, 0f, 0f, 0f, m.toiletWater, tGrp.transform);
            tWater.transform.localPosition = new Vector3(0f, 0.35f, -0.08f);
            tWater.layer = 2;
            game.toiletWaterTransform = tWater.transform;

            AddLocalBox("Tank", 0.38f, 0.44f, 0.19f, new Vector3(0f, 0.64f, -0.20f), m.enamel, tGrp.transform, true);

            var flushBtn = AddLocalCylinder("FlushButton", 0.026f, 0.026f, 0.026f, new Vector3(0f, 0.87f, -0.20f), m.chrome, tGrp.transform);
            var flushTgt = flushBtn.AddComponent<InteractableTarget>();
            flushTgt.interactId = "toilet_flush";
            flushTgt.title = "Кнопка смыва";
            flushTgt.kind = InteractKind.ToiletFlush;
            BindHitbox(flushBtn, flushTgt);
            flushTgt.highlightRenderers = new Renderer[] { flushBtn.GetComponent<Renderer>() };

            var lidPivot = new GameObject("ToiletLidPivot");
            lidPivot.transform.SetParent(tGrp.transform, false);
            lidPivot.transform.localPosition = new Vector3(0f, 0.455f, 0.08f);
            game.toiletLidPivot = lidPivot.transform;

            var lidTgt = lidPivot.AddComponent<InteractableTarget>();
            lidTgt.interactId = "toilet_lid";
            lidTgt.title = "Крышка унитаза";
            lidTgt.kind = InteractKind.ToiletLid;

            var lidMesh = AddLocalCylinder("Lid", 0.19f, 0.19f, 0.02f, new Vector3(0f, 0f, 0.16f), m.enamel, lidPivot.transform);
            BindHitbox(lidMesh, lidTgt);
            lidTgt.highlightRenderers = new Renderer[] { lidMesh.GetComponent<Renderer>() };

            reg.AddUnityBounds("Toilet", -6.30f, -5.66f, -2.84f, -2.36f);

            AddBox("TP_Holder", 0.14f, 0.02f, 0.08f, -5.74f, 0.72f, 3.15f, m.chrome, sanRoot.transform);
            var tpRoll = AddCylinder("TP_Roll", 0.05f, 0.105f, -5.74f, 0.67f, 3.12f, m.tpPaper, sanRoot.transform);
            tpRoll.transform.rotation = Quaternion.Euler(0f, 0f, 90f);

            // 2.3 Toilet Mini Sink + Mirror
            float msx = -5.06f, msz = 3.01f;
            AddTaperedCylinder("MiniSink_Pedestal", 0.06f, 0.08f, 0.72f, msx, 0.36f, msz, m.enamel, sanRoot.transform);
            AddBox("MiniSink_Bot", 0.44f, 0.03f, 0.32f,  msx, 0.72f, msz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("MiniSink_S",   0.44f, 0.10f, 0.04f,  msx, 0.78f, msz + 0.14f, m.enamel, sanRoot.transform, null, false, true);
            AddBox("MiniSink_N",   0.44f, 0.10f, 0.035f, msx, 0.78f, msz - 0.14f, m.enamel, sanRoot.transform, null, false, true);
            AddBox("MiniSink_W",   0.035f, 0.10f, 0.32f, msx - 0.20f, 0.78f, msz, m.enamel, sanRoot.transform, null, false, true);
            AddBox("MiniSink_E",   0.035f, 0.10f, 0.32f, msx + 0.20f, 0.78f, msz, m.enamel, sanRoot.transform, null, false, true);
            reg.AddUnityBounds("ToiletMiniSink", msx - 0.24f, msx + 0.24f, -3.20f, -(msz - 0.18f));

            var tsGrp = new GameObject("ToiletSinkFaucet");
            tsGrp.transform.SetParent(sanRoot.transform, false);
            var tsTgt = tsGrp.AddComponent<InteractableTarget>();
            tsTgt.interactId = "toilet_sink_faucet";
            tsTgt.title = "Мини-раковина (Туалет)";
            tsTgt.kind = InteractKind.ToiletSinkFaucet;

            var tsNeck = AddTaperedCylinder("Neck", 0.012f, 0.015f, 0.14f, msx, 0.88f, msz + 0.13f, m.chrome, tsGrp.transform);
            var tsSpout = AddTaperedCylinder("Spout", 0.009f, 0.011f, 0.12f, msx, 0.93f, msz + 0.07f, m.chrome, tsGrp.transform);
            tsSpout.transform.rotation = Quaternion.Euler((Mathf.PI / 2.2f) * Mathf.Rad2Deg, 0f, 0f);
            BindHitbox(tsNeck, tsTgt);
            BindHitbox(tsSpout, tsTgt);
            tsTgt.highlightRenderers = new Renderer[] { tsNeck.GetComponent<Renderer>(), tsSpout.GetComponent<Renderer>() };

            var tsStream = AddTaperedCylinder("ToiletSink_Stream", 0.006f, 0.008f, 0.19f, msx, 0.835f, msz + 0.02f, m.waterStream, sanRoot.transform);
            tsStream.layer = 2;
            tsStream.SetActive(false);

            basins.Add(CreateWaterBasinObject(
                "toiletSink", "toilet_sink_plug", "Пробка слива (Раковина в туалете)",
                msx, msz, 0.35f, 0.23f, 0.740f, 0.808f,
                msx, 0.737f, msz, 0.11f, 0.06f,
                msx, msz + 0.02f, tsStream.transform,
                0.15f, 0.19f, 0.085f, 10, 8,
                sanRoot.transform, m, meshes));

            AddBox("ToiletMirror_Frame", 0.46f, 0.62f, 0.025f, msx, 1.48f, 3.185f, m.darkKnob, sanRoot.transform);
            AddQuad("ToiletMirror_Glass", 0.40f, 0.56f, new Vector3(msx, 1.48f, -3.17f), new Vector3(0f, 180f, 0f), m.mirror, sanRoot.transform);
        }

        private static WaterBasin CreateWaterBasinObject(
            string key, string plugId, string plugTitle,
            float centerX, float centerThreeZ, float sizeW, float sizeD, float minY, float maxY,
            float drainX, float drainY, float drainThreeZ, float unpluggedOffX, float unpluggedOffThreeZ,
            float streamX, float streamThreeZ, Transform streamTransform,
            float fillRate, float drainRate, float maxSplashRadius, int segX, int segZ,
            Transform parent, MatSet m, MeshSet meshes)
        {
            var go = new GameObject($"WaterBasin_{key}");
            go.transform.SetParent(parent, false);
            var wb = go.AddComponent<WaterBasin>();

            wb.basinKey = key;
            wb.sizeW = sizeW;
            wb.sizeD = sizeD;
            wb.segX = segX;
            wb.segZ = segZ;
            wb.minY = minY;
            wb.maxY = maxY;
            wb.fillRate = fillRate;
            wb.drainRate = drainRate;
            wb.maxSplashRadius = maxSplashRadius;
            wb.centerWorldX = centerX;
            wb.centerWorldZ = -centerThreeZ;
            wb.streamWorldX = streamX;
            wb.streamWorldZ = -streamThreeZ;
            wb.drainWorldX = drainX;
            wb.drainWorldZ = -drainThreeZ;
            wb.streamTransform = streamTransform;

            // Drain ring + hole
            var dOuter = AddCylinder("DrainOuter", 0.032f, 0.006f, drainX, drainY, drainThreeZ, m.chrome, go.transform);
            var dHole  = AddCylinder("DrainHole",  0.022f, 0.007f, drainX, drainY + 0.001f, drainThreeZ, m.drainDark, go.transform);

            // Plug
            var plugGrp = new GameObject("Plug");
            plugGrp.transform.SetParent(go.transform, false);
            wb.pluggedWorldPos = new Vector3(drainX, drainY + 0.002f, -drainThreeZ);
            wb.unpluggedWorldPos = new Vector3(drainX + unpluggedOffX, drainY + 0.002f, -(drainThreeZ + unpluggedOffThreeZ));
            plugGrp.transform.position = wb.unpluggedWorldPos;
            wb.plugTransform = plugGrp.transform;

            var pBody = AddLocalCylinder("PlugBody", 0.026f, 0.023f, 0.012f, new Vector3(0f, 0.006f, 0f), m.rubber, plugGrp.transform);
            var pRing = new GameObject("PlugRing");
            pRing.transform.SetParent(plugGrp.transform, false);
            pRing.transform.localPosition = new Vector3(0f, 0.017f, 0f);
            pRing.AddComponent<MeshFilter>().sharedMesh = meshes.torusPlugRing;
            var pRingMr = pRing.AddComponent<MeshRenderer>();
            pRingMr.sharedMaterial = m.chrome;

            // Strict plug hitbox inside basin
            var plugTgt = go.AddComponent<InteractableTarget>();
            plugTgt.interactId = plugId;
            plugTgt.title = plugTitle;
            plugTgt.kind = InteractKind.BasinPlug;
            plugTgt.stringParam = key;
            plugTgt.highlightRenderers = new Renderer[] { pBody.GetComponent<Renderer>(), pRingMr, dOuter.GetComponent<Renderer>() };

            var hitGo = new GameObject("PlugHitbox");
            hitGo.transform.SetParent(go.transform, false);
            hitGo.transform.position = new Vector3(drainX, drainY + 0.025f, -drainThreeZ);
            var cylCol = hitGo.AddComponent<CapsuleCollider>();
            cylCol.radius = 0.068f;
            cylCol.height = 0.07f;
            hitGo.AddComponent<InteractableHitbox>().target = plugTgt;

            BindHitbox(pBody, plugTgt);
            BindHitbox(dOuter, plugTgt);
            BindHitbox(dHole, plugTgt);

            // Water surface (Ignore Raycast layer = 2)
            var waterGo = new GameObject("WaterSurface") { layer = 2 };
            waterGo.transform.SetParent(go.transform, false);
            waterGo.transform.position = new Vector3(centerX, minY, -centerThreeZ);
            wb.waterMeshFilter = waterGo.AddComponent<MeshFilter>();
            wb.waterMeshRenderer = waterGo.AddComponent<MeshRenderer>();
            wb.waterMeshRenderer.sharedMaterial = m.waterSurface;
            wb.waterMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            wb.waterMeshRenderer.enabled = false;

            // Splash rings + foam (Ignore Raycast layer = 2)
            var splashGo = new GameObject("SplashGroup") { layer = 2 };
            splashGo.transform.SetParent(go.transform, false);
            splashGo.transform.position = new Vector3(streamX, minY + 0.002f, -streamThreeZ);
            wb.splashGroup = splashGo.transform;

            wb.splashRingTransforms = new Transform[3];
            wb.splashRingRenderers = new MeshRenderer[3];
            for (int r = 0; r < 3; r++)
            {
                var rGo = new GameObject($"SplashRing_{r}") { layer = 2 };
                rGo.transform.SetParent(splashGo.transform, false);
                rGo.AddComponent<MeshFilter>().sharedMesh = meshes.splashRing;
                var rMr = rGo.AddComponent<MeshRenderer>();
                rMr.sharedMaterial = m.splashRing;
                rMr.shadowCastingMode = ShadowCastingMode.Off;
                wb.splashRingTransforms[r] = rGo.transform;
                wb.splashRingRenderers[r] = rMr;
            }

            var foamGo = AddLocalCylinder("FoamDisc", 0.018f, 0.018f, 0.002f, new Vector3(0f, 0.001f, 0f), m.splashFoam, splashGo.transform);
            foamGo.layer = 2;
            wb.foamDiscTransform = foamGo.transform;
            splashGo.SetActive(false);

            return wb;
        }

        /* =========================================================================
         * PROCEDURAL LOW-POLY MESH GENERATORS
         * ========================================================================= */

        private static Mesh BuildHemisphereMesh(float radius, int segs, int rings, float maxPhiFrac)
        {
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float maxPhi = Mathf.PI * maxPhiFrac;

            for (int r = 0; r <= rings; r++)
            {
                float phi = (r / (float)rings) * maxPhi;
                float y = Mathf.Cos(phi) * radius;
                float sinP = Mathf.Sin(phi) * radius;
                for (int s = 0; s <= segs; s++)
                {
                    float theta = (s / (float)segs) * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(theta) * sinP, y, Mathf.Sin(theta) * sinP));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildTorusMesh(float majorR, float minorR, int radialSegs, int tubularSegs)
        {
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            var tris = new List<int>();

            for (int j = 0; j <= radialSegs; j++)
            {
                float u = (j / (float)radialSegs) * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int i = 0; i <= tubularSegs; i++)
                {
                    float v = (i / (float)tubularSegs) * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                    float x = (majorR + minorR * cv) * cu;
                    float y = (majorR + minorR * cv) * su;
                    float z = minorR * sv;
                    verts.Add(new Vector3(x, y, z));
                }
            }

            int stride = tubularSegs + 1;
            for (int j = 0; j < radialSegs; j++)
            {
                for (int i = 0; i < tubularSegs; i++)
                {
                    int a = j * stride + i;
                    int b = (j + 1) * stride + i;
                    int c = (j + 1) * stride + (i + 1);
                    int d = j * stride + (i + 1);
                    tris.Add(a); tris.Add(b); tris.Add(d);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildConeMesh(float radius, float height, int segs, bool openEnded)
        {
            return BuildTaperedCylinderMesh(0.002f, radius, height, segs, openEnded);
        }

        private static Mesh BuildTaperedCylinderMesh(float rTop, float rBot, float height, int segs, bool openEnded = false)
        {
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float halfH = height * 0.5f;

            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float a = u * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                verts.Add(new Vector3(ca * rTop,  halfH, sa * rTop));
                uvs.Add(new Vector2(u, 1f));
                verts.Add(new Vector3(ca * rBot, -halfH, sa * rBot));
                uvs.Add(new Vector2(u, 0f));
            }

            for (int i = 0; i < segs; i++)
            {
                int t0 = i * 2;
                int b0 = t0 + 1;
                int t1 = t0 + 2;
                int b1 = t0 + 3;
                tris.Add(t0); tris.Add(t1); tris.Add(b0);
                tris.Add(t1); tris.Add(b1); tris.Add(b0);
            }

            if (!openEnded)
            {
                int topCenter = verts.Count;
                verts.Add(new Vector3(0f, halfH, 0f));
                uvs.Add(new Vector2(0.5f, 1f));
                int botCenter = verts.Count;
                verts.Add(new Vector3(0f, -halfH, 0f));
                uvs.Add(new Vector2(0.5f, 0f));
                for (int i = 0; i < segs; i++)
                {
                    int t0 = i * 2;
                    int b0 = t0 + 1;
                    int t1 = t0 + 2;
                    int b1 = t0 + 3;
                    tris.Add(topCenter); tris.Add(t1); tris.Add(t0);
                    tris.Add(botCenter); tris.Add(b0); tris.Add(b1);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildFlatRingMesh(float innerR, float outerR, int segs)
        {
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                verts.Add(new Vector3(ca * innerR, 0f, sa * innerR));
                verts.Add(new Vector3(ca * outerR, 0f, sa * outerR));
            }
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2;
                int o0 = i0 + 1;
                int i1 = i0 + 2;
                int o1 = i0 + 3;
                tris.Add(i0); tris.Add(o0); tris.Add(i1);
                tris.Add(i1); tris.Add(o0); tris.Add(o1);
            }
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildIcoSphereMesh(float radius, int subdivisions)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;

            void AddV(float x, float y, float z) => verts.Add(new Vector3(x, y, z).normalized * radius);
            AddV(-1,  t,  0); AddV( 1,  t,  0); AddV(-1, -t,  0); AddV( 1, -t,  0);
            AddV( 0, -1,  t); AddV( 0,  1,  t); AddV( 0, -1, -t); AddV( 0,  1, -t);
            AddV( t,  0, -1); AddV( t,  0,  1); AddV(-t,  0, -1); AddV(-t,  0,  1);

            int[] baseTris =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            tris.AddRange(baseTris);

            for (int s = 0; s < subdivisions; s++)
            {
                var nextTris = new List<int>();
                var midCache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (midCache.TryGetValue(key, out int idx)) return idx;
                    Vector3 m = ((verts[a] + verts[b]) * 0.5f).normalized * radius;
                    idx = verts.Count;
                    verts.Add(m);
                    midCache[key] = idx;
                    return idx;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nextTris.Add(a);  nextTris.Add(ab); nextTris.Add(ca);
                    nextTris.Add(b);  nextTris.Add(bc); nextTris.Add(ab);
                    nextTris.Add(c);  nextTris.Add(ca); nextTris.Add(bc);
                    nextTris.Add(ab); nextTris.Add(bc); nextTris.Add(ca);
                }
                tris = nextTris;
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }
    }
}
