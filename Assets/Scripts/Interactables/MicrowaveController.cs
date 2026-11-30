using ApartmentSim.Core;
using TMPro;
using UnityEngine;

namespace ApartmentSim.Interactables
{
    /// <summary>
    /// Controls the kitchen microwave door animation, turntable rotation, countdown timer,
    /// and crisp 3D LED display.
    /// </summary>
    public class MicrowaveController : MonoBehaviour
    {
        [Header("Scene References")]
        public Transform doorPivot;
        public Transform turntable;
        public MeshRenderer screenBackdropRenderer;
        public TextMeshPro mainReadoutText;
        public TextMeshPro statusSubText;

        private Material _screenMat;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (screenBackdropRenderer != null)
            {
                _screenMat = screenBackdropRenderer.material;
            }
        }

        public void UpdateDisplay(ApartmentState state)
        {
            bool p = state.powerOn;

            if (_screenMat != null)
            {
                Color bg = p ? new Color(0.031f, 0.078f, 0.063f, 1f) : new Color(0.02f, 0.027f, 0.031f, 1f);
                if (_screenMat.HasProperty(BaseColorId)) _screenMat.SetColor(BaseColorId, bg);
                if (_screenMat.HasProperty(EmissionColorId))
                {
                    if (p)
                    {
                        _screenMat.EnableKeyword("_EMISSION");
                        _screenMat.SetColor(EmissionColorId, bg * 1.4f);
                    }
                    else
                    {
                        _screenMat.SetColor(EmissionColorId, Color.black);
                    }
                }
            }

            if (mainReadoutText == null || statusSubText == null) return;

            if (!p)
            {
                mainReadoutText.text = "--:--";
                mainReadoutText.color = new Color(0.078f, 0.125f, 0.102f, 1f);
                statusSubText.text = string.Empty;
                return;
            }

            MicrowaveState mw = state.microwave;
            string mainStr = mw.doneFlash
                ? "ГОТОВО"
                : (mw.doorOpen ? "OPEN" : ApartmentGame.FormatTime(mw.timeSeconds));

            Color mainCol = mw.doneFlash
                ? new Color(0.984f, 0.749f, 0.141f, 1f)
                : (mw.running ? new Color(0.271f, 0.910f, 0.518f, 1f) : new Color(0.490f, 0.827f, 0.988f, 1f));

            mainReadoutText.text = mainStr;
            mainReadoutText.color = mainCol;
            mainReadoutText.fontSize = mw.doneFlash ? 0.24f : 0.30f;

            statusSubText.text = mw.doorOpen
                ? "ДВЕРЦА ОТКРЫТА"
                : (mw.running ? "НАГРЕВ..." : "ОЖИДАНИЕ");
            statusSubText.color = new Color(0.525f, 0.784f, 0.690f, 1f);
        }
    }
}
