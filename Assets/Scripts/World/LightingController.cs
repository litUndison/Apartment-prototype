using System;
using ApartmentSim.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ApartmentSim.World
{
    [Serializable]
    public class CeilingLightRig
    {
        public string key;
        public string stateKey;
        public Light spotLight;
        public float spotMaxIntensity;
        public Light fillLight;
        public float fillMaxIntensity;
        public MeshRenderer shadeRenderer;
        public Transform switchRocker;
        public GameObject switchLed;
    }

    /// <summary>
    /// Synchronizes all URP apartment lights, emissive shades, switch LEDs, breaker LED, and stairwell flicker.
    /// Per AGENTS.md: shadow-casting SpotLights stay enabled with shadows always active; toggling uses intensity only.
    /// </summary>
    public class LightingController : MonoBehaviour
    {
        [Header("Ceiling Zones")]
        public CeilingLightRig[] ceilingRigs;

        [Header("Local Lights")]
        public Light moonLight;
        public Light deskLight;
        public float deskMaxIntensity = 1.45f;
        public MeshRenderer deskBulbRenderer;

        public Light fridgeLight;
        public float fridgeMaxIntensity = 2.0f;

        public Light microwaveLight;
        public float microwaveMaxIntensity = 1.6f;

        public Light stairwellLight;
        public Light stairwellFillLight;
        public MeshRenderer stairBulbRenderer;

        [Header("Breaker Indicators")]
        public MeshRenderer breakerLedRenderer;
        public Transform breakerLeverTransform;

        [Header("Post-Processing")]
        public Volume globalVolume;

        private LensDistortion _lensDistortion;
        private ChromaticAberration _chromaticAberration;
        private Vignette _vignette;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
            if (globalVolume != null && globalVolume.profile != null)
            {
                globalVolume.profile.TryGet(out _lensDistortion);
                globalVolume.profile.TryGet(out _chromaticAberration);
                globalVolume.profile.TryGet(out _vignette);
                SetPeepholeLensEffect(false);
            }

            // Guarantee shadow-casting lights stay enabled so toggling never triggers shader/shadow allocation hitches
            if (ceilingRigs != null)
            {
                foreach (CeilingLightRig rig in ceilingRigs)
                {
                    if (rig.spotLight != null) rig.spotLight.enabled = true;
                    if (rig.fillLight != null) rig.fillLight.enabled = true;
                }
            }
            if (stairwellLight != null) stairwellLight.enabled = true;
            if (stairwellFillLight != null) stairwellFillLight.enabled = true;
            if (moonLight != null) moonLight.enabled = true;
            if (microwaveLight != null) microwaveLight.enabled = true;
        }

        public void UpdateAllLights(ApartmentState state)
        {
            bool p = state.powerOn;

            if (ceilingRigs != null)
            {
                foreach (CeilingLightRig rig in ceilingRigs)
                {
                    string sKey = string.IsNullOrEmpty(rig.stateKey) ? rig.key : rig.stateKey;
                    bool active = p && state.lights.Get(sKey);

                    if (rig.spotLight != null)
                    {
                        rig.spotLight.intensity = active ? rig.spotMaxIntensity : 0f;
                    }
                    if (rig.fillLight != null)
                    {
                        rig.fillLight.intensity = active ? rig.fillMaxIntensity : 0f;
                    }
                    if (rig.shadeRenderer != null)
                    {
                        SetEmissive(GetMat(rig.shadeRenderer), active ? new Color(1f, 0.788f, 0.471f) * 1.85f : Color.black);
                    }
                    if (rig.switchLed != null)
                    {
                        rig.switchLed.SetActive(p && !state.lights.Get(rig.key));
                    }
                }
            }

            bool deskOn = p && state.lights.desk;
            if (deskLight != null) deskLight.intensity = deskOn ? deskMaxIntensity : 0f;
            if (deskBulbRenderer != null)
            {
                SetEmissive(GetMat(deskBulbRenderer), deskOn ? new Color(1f, 0.702f, 0.278f) * 2.4f : Color.black);
            }

            if (fridgeLight != null)
            {
                fridgeLight.intensity = (p && state.fridgeOpen) ? fridgeMaxIntensity : 0f;
            }

            if (microwaveLight != null)
            {
                bool mwLit = p && (state.microwave.running || state.microwave.doorOpen);
                microwaveLight.intensity = mwLit ? microwaveMaxIntensity : 0f;
            }

            if (breakerLedRenderer != null)
            {
                Material bMat = GetMat(breakerLedRenderer);
                Color ledCol = p ? new Color(0.271f, 0.910f, 0.518f) : new Color(0.165f, 0.078f, 0.078f);
                if (bMat != null && bMat.HasProperty(BaseColorId))
                    bMat.SetColor(BaseColorId, ledCol);
                SetEmissive(bMat, p ? ledCol * 2.2f : Color.black);
            }

            if (breakerLeverTransform != null)
            {
                Vector3 lp = breakerLeverTransform.localPosition;
                lp.y = p ? 0.042f : -0.005f;
                breakerLeverTransform.localPosition = lp;
            }
        }

        private void OnDisable()
        {
            SetPeepholeLensEffect(false);
        }

        public void SetPeepholeLensEffect(bool active)
        {
            if (_lensDistortion != null)
            {
                _lensDistortion.active = active;
                _lensDistortion.intensity.Override(active ? -0.58f : 0f);
                _lensDistortion.scale.Override(active ? 1.08f : 1f);
                _lensDistortion.xMultiplier.Override(1f);
                _lensDistortion.yMultiplier.Override(1f);
            }
            if (_chromaticAberration != null)
            {
                _chromaticAberration.active = active;
                _chromaticAberration.intensity.Override(active ? 0.40f : 0f);
            }
            if (_vignette != null)
            {
                _vignette.active = true;
                _vignette.intensity.Override(active ? 0.16f : 0.22f);
                _vignette.smoothness.Override(active ? 0.30f : 0.20f);
            }
        }

        public void UpdateStairwellFlicker(ApartmentState state, float frontDoorAngleRad, float flickerTimer)
        {
            float n = Mathf.Sin(flickerTimer * 17f) * Mathf.Sin(flickerTimer * 43f);
            float flick = n > 0.86f ? 4.5f : 13.5f;
            float fillFlick = n > 0.86f ? 0.8f : 2.6f;
            bool visible = state.inPeephole || frontDoorAngleRad > 0.015f;

            if (stairwellLight != null)
            {
                stairwellLight.intensity = visible ? flick : 0f;
            }
            if (stairwellFillLight != null)
            {
                stairwellFillLight.intensity = visible ? fillFlick : 0f;
            }
            if (stairBulbRenderer != null)
            {
                Material sMat = GetMat(stairBulbRenderer);
                Color bulbCol = flick < 5.0f ? new Color(0.42f, 0.34f, 0.20f) : new Color(1f, 0.88f, 0.66f);
                if (sMat != null && sMat.HasProperty(BaseColorId))
                    sMat.SetColor(BaseColorId, bulbCol);
                SetEmissive(sMat, visible ? bulbCol * (flick < 5.0f ? 0.6f : 2.0f) : Color.black);
            }
        }

        private static Material GetMat(Renderer r) => Application.isPlaying ? r.material : r.sharedMaterial;

        private static void SetEmissive(Material mat, Color hdrColor)
        {
            if (mat == null || !mat.HasProperty(EmissionColorId)) return;
            if (hdrColor.maxColorComponent > 0.001f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, hdrColor);
            }
            else
            {
                mat.SetColor(EmissionColorId, Color.black);
            }
        }
    }
}
