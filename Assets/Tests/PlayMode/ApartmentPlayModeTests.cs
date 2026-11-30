using System.Collections;
using ApartmentSim.Core;
using ApartmentSim.Interactables;
using ApartmentSim.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ApartmentSim.Tests
{
    public class ApartmentPlayModeTests
    {
        private ApartmentGame _game;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;

            _game = Object.FindAnyObjectByType<ApartmentGame>();
            Assert.IsNotNull(_game, "ApartmentGame must exist in SampleScene");
            Assert.IsNotNull(_game.state, "ApartmentState must be assigned");
        }

        [UnityTest]
        public IEnumerator Stage1_NoWashingMachine_AndAllZonesInitialized()
        {
            yield return null;
            Assert.IsNull(GameObject.Find("Washer"), "Washing machine must not exist");
            Assert.IsNull(GameObject.Find("WashingMachine"), "Washing machine must not exist");
            Assert.AreEqual(4, _game.waterBasins.Length, "Expected 4 water basins");
            Assert.IsNotNull(_game.hud, "ApartmentHUD must be assigned");
            Assert.IsNotNull(_game.lightingController, "LightingController must be assigned");
        }

        [UnityTest]
        public IEnumerator Stage1_WaterBasins_PlugAndFillDrainBehavior()
        {
            // Open kitchen faucet without plugging drain -> level stays 0
            _game.ToggleKitchenFaucet();
            Assert.IsTrue(_game.state.FaucetOn);
            for (int i = 0; i < 15; i++) yield return null;
            Assert.Less(_game.state.kitchenSink.level, 0.01f, "Water must not accumulate while drain is unplugged");

            // Plug drain -> water fills smoothly
            _game.ToggleBasinPlug("kitchenSink");
            Assert.IsTrue(_game.state.kitchenSink.plugged);
            float t = 0f;
            while (t < 0.8f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Assert.Greater(_game.state.kitchenSink.level, 0.04f, "Water level should rise when plugged and faucet ON");

            // Turn off faucet & unplug -> water drains
            _game.ToggleKitchenFaucet();
            float peak = _game.state.kitchenSink.level;
            _game.ToggleBasinPlug("kitchenSink");
            t = 0f;
            while (t < 0.8f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Assert.Less(_game.state.kitchenSink.level, peak, "Water level should drain when unplugged");
        }

        [UnityTest]
        public IEnumerator Stage1_ToiletDoorOpensInwardLeft_AndHollowWardrobeWalkable()
        {
            // Closed toilet door blocks doorway (-4.82, -1.92)
            Assert.IsTrue(_game.colliderRegistry.CollidesAt(-4.82f, -1.92f, 0.22f, _game.state));

            _game.ToggleToiletDoor();
            float t = 0f;
            while (t < 0.8f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(_game.colliderRegistry.CollidesAt(-4.82f, -1.92f, 0.22f, _game.state), "Open toilet door must allow passage");
            // Toilet door opens inward left toward east wall (-1.48 rad -> localEulerAngles.y around 275 deg = -85 deg)
            float yAngle = Mathf.DeltaAngle(0f, _game.toiletDoorPivot.localEulerAngles.y);
            Assert.Less(yAngle, -45f, $"Toilet door should rotate negative (inward left toward east wall), got {yAngle}");

            // Hollow wardrobe: blocked when closed, walkable inside when open
            Assert.IsTrue(_game.colliderRegistry.CollidesAt(-0.37f, 1.43f, 0.22f, _game.state), "Closed wardrobe door must block entry");
            _game.ToggleWardrobe();
            yield return null;
            Assert.IsFalse(_game.colliderRegistry.CollidesAt(-0.37f, 1.43f, 0.22f, _game.state), "Open wardrobe doorway must allow entry");
            Assert.IsFalse(_game.colliderRegistry.CollidesAt(-0.74f, 1.70f, 0.22f, _game.state), "Wardrobe interior must be hollow");
        }

        [UnityTest]
        public IEnumerator Stage1_Lighting_ShadowsAlwaysEnabled_AndBreakerCutsPower()
        {
            yield return null;

            foreach (CeilingLightRig rig in _game.lightingController.ceilingRigs)
            {
                Assert.IsNotNull(rig.spotLight);
                Assert.IsTrue(rig.spotLight.enabled, $"SpotLight {rig.key} must stay enabled");
                Assert.AreNotEqual(LightShadows.None, rig.spotLight.shadows, $"SpotLight {rig.key} must keep shadows enabled");
                if (rig.key == "bathroom" || rig.key == "toilet")
                {
                    Assert.IsNull(rig.fillLight, $"Sanitary room {rig.key} must not have fill PointLight to avoid corridor bleed");
                }
                if (rig.switchLed != null)
                {
                    bool shouldGlow = _game.state.powerOn && !_game.state.lights.Get(rig.key);
                    Assert.AreEqual(shouldGlow, rig.switchLed.activeSelf, $"Switch LED state mismatch for {rig.key}");
                    Vector3 lp = rig.switchLed.transform.position;
                    if (rig.key == "hallway") Assert.Less(lp.x, -1.28f, "Hallway switch LED must face into hallway");
                    else if (rig.key == "room") Assert.Greater(lp.x, -1.12f, "Room switch LED must face into room");
                    else if (rig.key == "kitchen") Assert.Greater(lp.z, -0.42f, "Kitchen switch LED must face into kitchen");
                    else if (rig.key == "bathroom") Assert.Less(lp.z, -0.70f, "Bathroom switch LED must face into corridor");
                    else if (rig.key == "toilet") Assert.Greater(lp.z, -1.84f, "Toilet switch LED must face into corridor");
                }
            }

            // Cannot toggle breaker while door closed
            _game.ToggleMainBreaker();
            Assert.IsTrue(_game.state.powerOn);

            // Open breaker door and turn off 220V
            _game.ToggleBreakerDoor();
            _game.ToggleMainBreaker();
            Assert.IsFalse(_game.state.powerOn);

            foreach (CeilingLightRig rig in _game.lightingController.ceilingRigs)
            {
                Assert.AreEqual(0f, rig.spotLight.intensity, 0.001f);
                Assert.IsTrue(rig.spotLight.enabled, "SpotLight must remain enabled when off (intensity=0)");
            }
        }

        [UnityTest]
        public IEnumerator Stage1_Microwave_DoorBlocksStart_AndButtonsWork()
        {
            _game.ToggleMicrowaveDoor();
            Assert.IsTrue(_game.state.microwave.doorOpen);
            _game.PressMicrowaveButton("СТАРТ", null, 0f);
            Assert.IsFalse(_game.state.microwave.running, "Microwave must not start with door open");

            _game.ToggleMicrowaveDoor();
            _game.PressMicrowaveButton("+10с", null, 0f);
            Assert.AreEqual(10, _game.state.microwave.timeSeconds);
            _game.PressMicrowaveButton("СТАРТ", null, 0f);
            Assert.IsTrue(_game.state.microwave.running);

            // Opening door stops microwave
            _game.ToggleMicrowaveDoor();
            Assert.IsFalse(_game.state.microwave.running);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Stage1_FrontDoor_Deadbolt_AndPeephole()
        {
            // Locked door cannot crack open
            _game.InteractFrontDoorHandle();
            Assert.IsFalse(_game.state.doorCracked);

            // Unlock and crack open -> peephole blocked until closed
            _game.ToggleDeadbolt();
            Assert.IsFalse(_game.state.doorLocked);
            _game.InteractFrontDoorHandle();
            Assert.IsTrue(_game.state.doorCracked);
            _game.TryEnterPeephole();
            Assert.IsFalse(_game.state.inPeephole);

            // Close door -> enter peephole sets FOV 114
            _game.InteractFrontDoorHandle();
            _game.TryEnterPeephole();
            Assert.IsTrue(_game.state.inPeephole);
            Assert.AreEqual(114f, _game.playerController.playerCamera.fieldOfView, 0.1f);

            _game.ExitPeephole();
            Assert.IsFalse(_game.state.inPeephole);
            Assert.AreEqual(68f, _game.playerController.playerCamera.fieldOfView, 0.1f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Stage1_DebugAPI_AllPresetsWork()
        {
            string[] presets = { "corridor", "kitchen", "kitchen_drawers", "bathroom", "toilet", "window", "outside", "desk", "peephole" };
            foreach (string p in presets)
            {
                Assert.IsTrue(DebugAPI.Preset(p), $"Preset {p} failed");
                yield return null;
            }
            DebugAPI.SetLight("all", true);
            Assert.IsTrue(_game.state.lights.kitchen);
            Assert.IsTrue(_game.state.lights.bathroom);
            Assert.IsTrue(_game.state.lights.toilet);
            Assert.IsFalse(string.IsNullOrEmpty(DebugAPI.GetStateJson()));
        }

        [UnityTest]
        public IEnumerator Stage1_Bath_ShowerMode_SwitchesStreamAndFills()
        {
            WaterBasin bath = null;
            foreach (var wb in _game.waterBasins)
            {
                if (wb != null && wb.basinKey == "bath") { bath = wb; break; }
            }
            Assert.IsNotNull(bath, "Bath WaterBasin missing");
            Assert.IsNotNull(bath.streamTransform, "Bath_Stream missing");
            Assert.IsNotNull(bath.altStreamTransform, "Bath_ShowerStream missing");

            // Plug bath & turn water ON in faucet mode
            _game.ToggleBasinPlug("bath");
            _game.ToggleBathFaucet();
            yield return null;
            Assert.IsTrue(bath.streamTransform.gameObject.activeSelf, "Faucet stream should be active in faucet mode");
            Assert.IsFalse(bath.altStreamTransform.gameObject.activeSelf, "Shower stream should be inactive in faucet mode");

            // Switch to shower mode -> stream switches to Bath_ShowerStream and bath still fills
            _game.ToggleBathShowerMode();
            float t = 0f;
            while (t < 0.6f) { t += Time.deltaTime; yield return null; }
            Assert.IsFalse(bath.streamTransform.gameObject.activeSelf, "Faucet stream must deactivate in shower mode");
            Assert.IsTrue(bath.altStreamTransform.gameObject.activeSelf, "Shower stream must activate in shower mode");
            Assert.Greater(_game.state.BathWaterLevel, 0.01f, "Bath should fill in shower mode");
        }
    }
}
