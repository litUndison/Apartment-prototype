using ApartmentSim.Core;
using UnityEngine;

namespace ApartmentSim.Interactables
{
    /// <summary>
    /// Reusable water basin simulation matching js/interactables/waterUtils.js:
    /// physical drain plug, smooth fill/drain rates, dynamic surface vertex waves,
    /// scrolling texture UVs, and expanding splash rings at stream impact.
    /// </summary>
    public class WaterBasin : MonoBehaviour
    {
        [Header("Basin Configuration")]
        public string basinKey;
        public float sizeW = 0.49f;
        public float sizeD = 0.37f;
        public int segX = 12;
        public int segZ = 10;
        public float minY = 0.696f;
        public float maxY = 0.822f;
        public float fillRate = 0.12f;
        public float drainRate = 0.16f;
        public float maxSplashRadius = 0.13f;

        [Header("Local Coordinates Relative to Water Center")]
        public float centerWorldX;
        public float centerWorldZ;
        public float streamWorldX;
        public float streamWorldZ;
        public float drainWorldX;
        public float drainWorldZ;

        [Header("Scene References")]
        public Transform plugTransform;
        public Vector3 pluggedWorldPos;
        public Vector3 unpluggedWorldPos;
        public Transform streamTransform;
        public Transform altStreamTransform;
        [HideInInspector] public bool useAltStream;
        public MeshFilter waterMeshFilter;
        public MeshRenderer waterMeshRenderer;
        public Transform splashGroup;
        public Transform[] splashRingTransforms;
        public MeshRenderer[] splashRingRenderers;
        public Transform foamDiscTransform;

        private Mesh _waterMesh;
        private Vector3[] _baseVertices;
        private Vector3[] _workVertices;
        private Material _waterMat;
        private MaterialPropertyBlock _ringPropBlock;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private float _localStreamX;
        private float _localStreamZ;
        private float _localDrainX;
        private float _localDrainZ;
        private Vector3 _streamBaseScale = Vector3.one;
        private Vector3 _altStreamBaseScale = Vector3.one;
        private ParticleSystem _altParticleSystem;
        private Vector3 _foamBaseScale = Vector3.one;

        private void Awake()
        {
            _localStreamX = streamWorldX - centerWorldX;
            _localStreamZ = streamWorldZ - centerWorldZ;
            _localDrainX = drainWorldX - centerWorldX;
            _localDrainZ = drainWorldZ - centerWorldZ;

            if (streamTransform != null)
            {
                _streamBaseScale = streamTransform.localScale;
            }
            if (altStreamTransform != null)
            {
                _altStreamBaseScale = altStreamTransform.localScale;
                _altParticleSystem = altStreamTransform.GetComponent<ParticleSystem>();
                altStreamTransform.gameObject.SetActive(false);
            }
            if (foamDiscTransform != null)
            {
                _foamBaseScale = foamDiscTransform.localScale;
            }

            _ringPropBlock = new MaterialPropertyBlock();
            BuildDynamicWaterMesh();

            if (waterMeshRenderer != null)
            {
                _waterMat = waterMeshRenderer.material; // Per-basin instance so UV offset doesn't cross-affect
                waterMeshRenderer.enabled = false;
            }

            if (splashGroup != null)
            {
                splashGroup.gameObject.SetActive(false);
            }
        }

        private void BuildDynamicWaterMesh()
        {
            if (waterMeshFilter == null) return;

            int cols = segX + 1;
            int rows = segZ + 1;
            int vertCount = cols * rows;

            _baseVertices = new Vector3[vertCount];
            _workVertices = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var normals = new Vector3[vertCount];
            var tris = new int[segX * segZ * 6];

            for (int z = 0; z < rows; z++)
            {
                float vz = (z / (float)segZ - 0.5f) * sizeD;
                float v = z / (float)segZ;
                for (int x = 0; x < cols; x++)
                {
                    float vx = (x / (float)segX - 0.5f) * sizeW;
                    float u = x / (float)segX;
                    int idx = z * cols + x;
                    _baseVertices[idx] = new Vector3(vx, 0f, vz);
                    _workVertices[idx] = _baseVertices[idx];
                    uvs[idx] = new Vector2(u, v);
                    normals[idx] = Vector3.up;
                }
            }

            int t = 0;
            for (int z = 0; z < segZ; z++)
            {
                for (int x = 0; x < segX; x++)
                {
                    int i0 = z * cols + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + cols;
                    int i3 = i2 + 1;

                    // Upward (+Y) winding in Unity left-handed coords
                    tris[t++] = i0;
                    tris[t++] = i2;
                    tris[t++] = i1;
                    tris[t++] = i1;
                    tris[t++] = i2;
                    tris[t++] = i3;
                }
            }

            _waterMesh = new Mesh
            {
                name = $"{basinKey}_WaterSurface"
            };
            _waterMesh.MarkDynamic();
            _waterMesh.vertices = _baseVertices;
            _waterMesh.uv = uvs;
            _waterMesh.normals = normals;
            _waterMesh.triangles = tris;
            _waterMesh.RecalculateBounds();
            waterMeshFilter.sharedMesh = _waterMesh;
        }

        public void TickBasin(ApartmentState state, float dt, float elapsed, int basinIndex, out bool isDraining, out bool hudBucketChanged)
        {
            isDraining = false;
            hudBucketChanged = false;

            WaterBasinState st = state.GetBasin(basinKey);
            if (st == null) return;

            float prevLevel = st.level;

            // Fill only when plugged & faucet on; drain whenever unplugged & level > 0
            if (st.plugged && st.faucetOn)
            {
                st.level = Mathf.Min(1f, st.level + fillRate * dt);
            }
            else if (!st.plugged && st.level > 0f)
            {
                st.level = Mathf.Max(0f, st.level - drainRate * dt);
            }

            isDraining = !st.plugged && st.level > 0.005f;
            hudBucketChanged = Mathf.FloorToInt(prevLevel * 20f) != Mathf.FloorToInt(st.level * 20f);

            if (plugTransform != null)
            {
                plugTransform.position = st.plugged ? pluggedWorldPos : unpluggedWorldPos;
            }

            bool showMain = st.faucetOn && (!useAltStream || altStreamTransform == null);
            bool showAlt = st.faucetOn && useAltStream && altStreamTransform != null;

            if (streamTransform != null)
            {
                streamTransform.gameObject.SetActive(showMain);
                if (showMain)
                {
                    float pulse = 1f + Mathf.Sin(elapsed * 28f + basinIndex) * 0.14f;
                    streamTransform.localScale = new Vector3(
                        _streamBaseScale.x * pulse,
                        _streamBaseScale.y,
                        _streamBaseScale.z * pulse);
                }
            }

            if (altStreamTransform != null)
            {
                if (altStreamTransform.gameObject.activeSelf != showAlt)
                {
                    altStreamTransform.gameObject.SetActive(showAlt);
                    if (_altParticleSystem != null)
                    {
                        if (showAlt) _altParticleSystem.Play();
                        else _altParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                }
                if (showAlt && _altParticleSystem == null)
                {
                    float pulse = 1f + Mathf.Sin(elapsed * 34f + basinIndex) * 0.08f;
                    altStreamTransform.localScale = new Vector3(
                        _altStreamBaseScale.x * pulse,
                        _altStreamBaseScale.y,
                        _altStreamBaseScale.z * pulse);
                }
            }

            float currentY = minY + st.level * (maxY - minY);
            bool hasWater = st.level > 0.004f;

            if (waterMeshRenderer != null && _waterMesh != null)
            {
                waterMeshRenderer.enabled = hasWater;
                if (hasWater)
                {
                    Vector3 wp = waterMeshRenderer.transform.position;
                    wp.y = currentY;
                    waterMeshRenderer.transform.position = wp;

                    if (_waterMat != null && _waterMat.HasProperty(BaseMapId))
                    {
                        _waterMat.SetTextureOffset(BaseMapId, new Vector2((elapsed * 0.04f) % 1f, (elapsed * 0.03f) % 1f));
                    }

                    float waveAmp = st.faucetOn ? 0.0055f : (isDraining ? 0.004f : 0.0018f);
                    for (int v = 0; v < _baseVertices.Length; v++)
                    {
                        Vector3 b = _baseVertices[v];
                        float lx = b.x;
                        float lz = b.z;

                        float dy = Mathf.Sin(lx * 18f + elapsed * 3.8f) * Mathf.Cos(lz * 15f - elapsed * 3.1f) * waveAmp * 0.6f;

                        if (st.faucetOn)
                        {
                            float dx = lx - _localStreamX;
                            float dz = lz - _localStreamZ;
                            float dist = Mathf.Sqrt(dx * dx + dz * dz);
                            dy += Mathf.Sin(dist * 46f - elapsed * 13f) * Mathf.Exp(-dist * 3.2f) * waveAmp;
                        }

                        if (isDraining)
                        {
                            float ddx = lx - _localDrainX;
                            float ddz = lz - _localDrainZ;
                            float ddist = Mathf.Sqrt(ddx * ddx + ddz * ddz);
                            dy -= Mathf.Exp(-ddist * 11f) * 0.008f;
                        }

                        _workVertices[v] = new Vector3(lx, dy, lz);
                    }

                    _waterMesh.vertices = _workVertices;
                    _waterMesh.RecalculateNormals();
                }
            }

            if (splashGroup != null)
            {
                splashGroup.gameObject.SetActive(st.faucetOn);
                if (st.faucetOn)
                {
                    Vector3 sp = splashGroup.position;
                    sp.y = (hasWater ? currentY : minY) + 0.003f;
                    splashGroup.position = sp;

                    float maxScale = (maxSplashRadius > 0f ? maxSplashRadius : 0.12f) / 0.022f;
                    if (splashRingTransforms != null)
                    {
                        for (int r = 0; r < splashRingTransforms.Length; r++)
                        {
                            float offset = r / (float)Mathf.Max(1, splashRingTransforms.Length);
                            float phase = (elapsed * 1.65f + offset) % 1f;
                            float sc = 0.4f + phase * maxScale;
                            if (splashRingTransforms[r] != null)
                            {
                                splashRingTransforms[r].localScale = new Vector3(sc, 1f, sc);
                            }
                            if (splashRingRenderers != null && r < splashRingRenderers.Length && splashRingRenderers[r] != null)
                            {
                                float alpha = (1f - phase) * 0.72f;
                                _ringPropBlock.SetColor(BaseColorId, new Color(0.875f, 0.957f, 1f, alpha));
                                splashRingRenderers[r].SetPropertyBlock(_ringPropBlock);
                            }
                        }
                    }

                    if (foamDiscTransform != null)
                    {
                        float foamScale = 0.85f + Mathf.Sin(elapsed * 22f) * 0.25f;
                        foamDiscTransform.localScale = new Vector3(_foamBaseScale.x * foamScale, _foamBaseScale.y, _foamBaseScale.z * foamScale);
                    }
                }
            }
        }
    }
}
