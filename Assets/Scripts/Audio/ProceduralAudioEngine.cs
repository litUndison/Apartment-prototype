using System;
using ApartmentSim.Core;
using UnityEngine;

namespace ApartmentSim.Audio
{
    /// <summary>
    /// Procedural audio synthesizer porting all Web Audio API loops and one-shots from js/audio.js.
    /// Zero external .mp3 or .wav assets required.
    /// </summary>
    public class ProceduralAudioEngine : MonoBehaviour
    {
        private const int SampleRate = 44100;

        private AudioSource _sfxSource;
        private AudioSource _windClosedSrc;
        private AudioSource _windMicroSrc;
        private AudioSource _windOpenSrc;
        private AudioSource _waterSrc;
        private AudioSource _showerSrc;
        private AudioSource _drainSrc;
        private AudioSource _powerHumSrc;
        private AudioSource _mwHumSrc;

        private float _targetWindClosed = 0.014f;
        private float _targetWindMicro = 0f;
        private float _targetWindOpen = 0f;
        private float _targetWaterGain = 0f;
        private float _targetShowerGain = 0f;
        private float _targetDrainGain = 0f;
        private float _targetPowerHumGain = 0.025f;
        private float _targetMwHumGain = 0f;

        private float _masterGain = 0.72f;
        private bool _initialized = false;

        // Cached one-shot clips
        private AudioClip _plugInClip;
        private AudioClip _plugOutClip;
        private AudioClip _switchOnClip;
        private AudioClip _switchOffClip;
        private AudioClip _breakerOnClip;
        private AudioClip _breakerOffClip;
        private AudioClip _doorbellClip;
        private AudioClip _deadboltLockClip;
        private AudioClip _deadboltUnlockClip;
        private AudioClip _doorRattleClip;
        private AudioClip _softDoorOpenClip;
        private AudioClip _softDoorCloseClip;
        private AudioClip _drawerOpenClip;
        private AudioClip _drawerCloseClip;
        private AudioClip _winClosedClip;
        private AudioClip _winMicroClip;
        private AudioClip _winOpenClip;
        private AudioClip _mwDingClip;
        private AudioClip _toiletFlushClip;
        private AudioClip[] _woodSteps;
        private AudioClip[] _tileSteps;

        public bool Initialized => _initialized;

        public void Init()
        {
            if (_initialized) return;

            _sfxSource = CreateVoice("SFX_OneShot", loop: false, vol: _masterGain);
            BuildAmbientLoops();
            BuildOneShotClips();

            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;
            SmoothVol(_windClosedSrc, _targetWindClosed * _masterGain, dt, 4f);
            SmoothVol(_windMicroSrc, _targetWindMicro * _masterGain, dt, 4f);
            SmoothVol(_windOpenSrc, _targetWindOpen * _masterGain, dt, 4f);
            SmoothVol(_waterSrc, _targetWaterGain * _masterGain, dt, 8f);
            SmoothVol(_showerSrc, _targetShowerGain * _masterGain, dt, 8f);
            SmoothVol(_drainSrc, _targetDrainGain * _masterGain, dt, 6.5f);
            SmoothVol(_powerHumSrc, _targetPowerHumGain * _masterGain, dt, 6.5f);
            SmoothVol(_mwHumSrc, _targetMwHumGain * _masterGain, dt, 12f);
        }

        private static void SmoothVol(AudioSource src, float target, float dt, float speed)
        {
            if (src != null)
            {
                src.volume = Mathf.Lerp(src.volume, target, Mathf.Clamp01(dt * speed));
            }
        }

        private AudioSource CreateVoice(string childName, bool loop, float vol)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f; // Global 2D mix matching Web Audio API
            src.volume = vol;
            return src;
        }

        private void BuildAmbientLoops()
        {
            // 1. Night wind layers (bandpass 220/370/520 Hz, Q=1.6)
            _windClosedSrc = StartLoop("Wind_Closed", CreateBandpassNoiseLoop(2.5f, 220f, 1.6f, 101), 0.014f * _masterGain);
            _windMicroSrc = StartLoop("Wind_Micro", CreateBandpassNoiseLoop(2.5f, 370f, 1.6f, 202), 0f);
            _windOpenSrc = StartLoop("Wind_Open", CreateBandpassNoiseLoop(2.5f, 520f, 1.6f, 303), 0f);

            // 2. Running water (bandpass 1450 Hz, Q=0.9) + Shower spray (wider high-freq hiss 3100 Hz, Q=0.55)
            _waterSrc = StartLoop("Water_Running", CreateBandpassNoiseLoop(2.0f, 1450f, 0.9f, 404), 0f);
            _showerSrc = StartLoop("Shower_Running", CreateBandpassNoiseLoop(2.5f, 3100f, 0.55f, 606), 0f);

            // 3. Draining water (LFO-modulated bandpass 460 +/- 95 Hz @ 2.1 Hz)
            _drainSrc = StartLoop("Water_Draining", CreateDrainLoop(3.0f, 505), 0f);

            // 4. 54 Hz mains/fridge hum (lowpass 120 Hz)
            _powerHumSrc = StartLoop("Power_Hum_54Hz", CreateSineHumLoop(2.0f, 54f), 0.025f * _masterGain);

            // 5. Microwave hum (100 Hz sawtooth -> lowpass 240 Hz)
            _mwHumSrc = StartLoop("Microwave_Hum_100Hz", CreateMicrowaveHumLoop(1.0f), 0f);
        }

        private AudioSource StartLoop(string name, AudioClip clip, float initialVol)
        {
            var src = CreateVoice(name, loop: true, vol: initialVol);
            src.clip = clip;
            src.Play();
            return src;
        }

        private void BuildOneShotClips()
        {
            _plugInClip = CreateFreqSweepClip("PlugIn", 0.085f, 240f, 110f, 0.18f, WaveType.Sine);
            _plugOutClip = CreateFreqSweepClip("PlugOut", 0.085f, 170f, 340f, 0.18f, WaveType.Sine);
            _switchOnClip = CreateFreqSweepClip("SwitchOn", 0.035f, 1500f, 220f, 0.18f, WaveType.Triangle);
            _switchOffClip = CreateFreqSweepClip("SwitchOff", 0.035f, 1120f, 220f, 0.18f, WaveType.Triangle);
            _breakerOnClip = CreateFreqSweepClip("BreakerOn", 0.11f, 210f, 48f, 0.26f, WaveType.Square);
            _breakerOffClip = CreateFreqSweepClip("BreakerOff", 0.11f, 160f, 48f, 0.26f, WaveType.Square);
            _doorbellClip = CreateDoorbellClip();
            _deadboltLockClip = CreateBandpassSweepClip("DeadboltLock", 0.095f, 310f, 110f, 720f, 0.22f, WaveType.Sawtooth);
            _deadboltUnlockClip = CreateBandpassSweepClip("DeadboltUnlock", 0.095f, 420f, 180f, 720f, 0.22f, WaveType.Sawtooth);
            _doorRattleClip = CreateDoorRattleClip();
            _softDoorOpenClip = CreateLowpassNoiseShot("SoftDoorOpen", 0.15f, 420f, 0.14f, 601);
            _softDoorCloseClip = CreateLowpassNoiseShot("SoftDoorClose", 0.15f, 280f, 0.14f, 602);
            _drawerOpenClip = CreateDrawerClip("DrawerOpen", 0.24f, 620f, 701);
            _drawerCloseClip = CreateDrawerClip("DrawerClose", 0.24f, 480f, 702);
            _winClosedClip = CreateLowpassSweepClip("WinClosed", 0.09f, 380f, 140f, 900f, 0.16f, WaveType.Square);
            _winMicroClip = CreateLowpassSweepClip("WinMicro", 0.09f, 520f, 140f, 900f, 0.16f, WaveType.Square);
            _winOpenClip = CreateLowpassSweepClip("WinOpen", 0.09f, 620f, 140f, 900f, 0.16f, WaveType.Square);
            _mwDingClip = CreateToneClip("MwDing", 1.2f, 2150f, 0.24f);
            _toiletFlushClip = CreateToiletFlushClip();

            _woodSteps = new AudioClip[3];
            _tileSteps = new AudioClip[3];
            for (int i = 0; i < 3; i++)
            {
                _woodSteps[i] = CreateFootstepClip($"StepWood_{i}", 260f + i * 35f, 1.3f, 0.08f, 800 + i);
                _tileSteps[i] = CreateFootstepClip($"StepTile_{i}", 680f + i * 55f, 2.2f, 0.095f, 900 + i);
            }
        }

        /* ---------------- Ambient Layer Controls ---------------- */

        public void SetWindLevel(WindowMode mode)
        {
            _targetWindClosed = mode == WindowMode.Closed ? 0.014f : 0f;
            _targetWindMicro = mode == WindowMode.Micro ? 0.055f : 0f;
            _targetWindOpen = mode == WindowMode.Open ? 0.14f : 0f;
        }

        public void SetPowerHum(bool on) => _targetPowerHumGain = on ? 0.025f : 0f;
        public void SetMicrowaveHum(bool running) => _targetMwHumGain = running ? 0.085f : 0f;

        public void SetWaterRunning(int activeCount)
        {
            _targetWaterGain = activeCount > 0 ? Mathf.Min(0.24f, 0.095f + (activeCount - 1) * 0.045f) : 0f;
        }

        public void SetShowerRunning(bool running)
        {
            _targetShowerGain = running ? 0.17f : 0f;
        }

        public void SetWaterDraining(int drainingCount)
        {
            _targetDrainGain = drainingCount > 0 ? Mathf.Min(0.18f, 0.08f + (drainingCount - 1) * 0.035f) : 0f;
        }

        /* ---------------- One-Shot Play Methods ---------------- */

        public void PlayPlugSound(bool plugged) => PlayClip(plugged ? _plugInClip : _plugOutClip);
        public void PlaySwitchClick(bool on) => PlayClip(on ? _switchOnClip : _switchOffClip);
        public void PlayBreakerClunk(bool on) => PlayClip(on ? _breakerOnClip : _breakerOffClip);
        public void PlayDoorbell() => PlayClip(_doorbellClip);
        public void PlayDeadbolt(bool locked) => PlayClip(locked ? _deadboltLockClip : _deadboltUnlockClip);
        public void PlayDoorRattle() => PlayClip(_doorRattleClip);
        public void PlaySoftDoor(bool open) => PlayClip(open ? _softDoorOpenClip : _softDoorCloseClip);
        public void PlayDrawerSlide(bool open) => PlayClip(open ? _drawerOpenClip : _drawerCloseClip);

        public void PlayWindowHandle(WindowMode mode)
        {
            PlayClip(mode switch
            {
                WindowMode.Closed => _winClosedClip,
                WindowMode.Micro => _winMicroClip,
                _ => _winOpenClip
            });
        }

        public void PlayMicrowaveBeep(float freq = 1850f, float duration = 0.075f)
        {
            if (!_initialized) return;
            var clip = CreateToneClip("MwBeep", duration + 0.01f, freq, 0.14f);
            PlayClip(clip);
        }

        public void PlayMicrowaveDing() => PlayClip(_mwDingClip);
        public void PlayToiletFlush() => PlayClip(_toiletFlushClip);

        public void PlayFootstep(bool isTile)
        {
            if (!_initialized) return;
            var pool = isTile ? _tileSteps : _woodSteps;
            PlayClip(pool[UnityEngine.Random.Range(0, pool.Length)]);
        }

        private void PlayClip(AudioClip clip)
        {
            if (!_initialized || _sfxSource == null || clip == null) return;
            _sfxSource.PlayOneShot(clip, 1f);
        }

        /* ---------------- DSP Synthesis Helpers ---------------- */

        private enum WaveType { Sine, Triangle, Square, Sawtooth }

        private static float SampleWave(WaveType type, float phase)
        {
            float p = phase - Mathf.Floor(phase);
            return type switch
            {
                WaveType.Sine => Mathf.Sin(p * Mathf.PI * 2f),
                WaveType.Triangle => 1f - 4f * Mathf.Abs(p - 0.5f),
                WaveType.Square => p < 0.5f ? 1f : -1f,
                WaveType.Sawtooth => 2f * p - 1f,
                _ => 0f
            };
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateBandpassNoiseLoop(float seconds, float freq, float q, int seed)
        {
            int n = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            var bq = new Biquad();
            bq.SetBandpass(freq, q, SampleRate);

            // Warm up filter for seamless loop
            for (int i = 0; i < 2048; i++) bq.Process((float)(rng.NextDouble() * 2.0 - 1.0));

            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white), -1f, 1f);
            }
            CrossfadeLoopEdges(data, Mathf.Min(n / 10, 2205));
            return CreateClip($"NoiseBP_{freq}", data);
        }

        private static AudioClip CreateDrainLoop(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            var bq = new Biquad();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                if ((i & 31) == 0)
                {
                    float f = 460f + Mathf.Sin(t * Mathf.PI * 2f * 2.1f) * 95f;
                    bq.SetBandpass(f, 1.6f, SampleRate);
                }
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white), -1f, 1f);
            }
            CrossfadeLoopEdges(data, 2205);
            return CreateClip("DrainLoop", data);
        }

        private static AudioClip CreateSineHumLoop(float seconds, float freq)
        {
            int cycles = Mathf.Max(1, Mathf.RoundToInt(seconds * freq));
            int n = Mathf.RoundToInt(cycles * SampleRate / freq);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                data[i] = Mathf.Sin(2f * Mathf.PI * cycles * i / n);
            }
            return CreateClip("PowerHum", data);
        }

        private static AudioClip CreateMicrowaveHumLoop(float seconds)
        {
            int cycles = Mathf.Max(1, Mathf.RoundToInt(seconds * 100f));
            int n = Mathf.RoundToInt(cycles * SampleRate / 100f);
            float[] data = new float[n];
            var bq = new Biquad();
            bq.SetLowpass(240f, 0.707f, SampleRate);
            for (int i = 0; i < n; i++)
            {
                float saw = SampleWave(WaveType.Sawtooth, cycles * i / (float)n);
                data[i] = bq.Process(saw);
            }
            CrossfadeLoopEdges(data, 512);
            return CreateClip("MicrowaveHum", data);
        }

        private static AudioClip CreateFreqSweepClip(string name, float dur, float f0, float f1, float peakGain, WaveType wave)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = Mathf.Clamp01(t / dur);
                float freq = f0 * Mathf.Pow(f1 / f0, u);
                phase += freq / SampleRate;
                float env = peakGain * Mathf.Pow(0.001f / peakGain, u);
                data[i] = SampleWave(wave, phase) * env;
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateBandpassSweepClip(string name, float dur, float f0, float f1, float bpFreq, float peakGain, WaveType wave)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var bq = new Biquad();
            bq.SetBandpass(bpFreq, 1.2f, SampleRate);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Mathf.Max(1, n - 1);
                float freq = f0 * Mathf.Pow(f1 / f0, u);
                phase += freq / SampleRate;
                float env = peakGain * Mathf.Pow(0.001f / peakGain, u);
                data[i] = Mathf.Clamp(bq.Process(SampleWave(wave, phase)) * env, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateLowpassSweepClip(string name, float dur, float f0, float f1, float lpFreq, float peakGain, WaveType wave)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var bq = new Biquad();
            bq.SetLowpass(lpFreq, 0.707f, SampleRate);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Mathf.Max(1, n - 1);
                float freq = f0 * Mathf.Pow(f1 / f0, u);
                phase += freq / SampleRate;
                float env = peakGain * Mathf.Pow(0.001f / peakGain, u);
                data[i] = Mathf.Clamp(bq.Process(SampleWave(wave, phase)) * env, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateToneClip(string name, float dur, float freq, float peakGain)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Mathf.Max(1, n - 1);
                float env = peakGain * Mathf.Pow(0.0008f / peakGain, u);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)SampleRate)) * env;
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateDoorbellClip()
        {
            float totalDur = 1.32f;
            int n = Mathf.RoundToInt(totalDur * SampleRate);
            float[] data = new float[n];

            void AddNote(float freq, float startOffset, float dur)
            {
                int start = Mathf.RoundToInt(startOffset * SampleRate);
                int len = Mathf.RoundToInt(dur * SampleRate);
                for (int k = 0; k < len && start + k < n; k++)
                {
                    float t = k / (float)SampleRate;
                    float env = t < 0.015f
                        ? Mathf.Lerp(0.001f, 0.28f, t / 0.015f)
                        : 0.28f * Mathf.Pow(0.0008f / 0.28f, (t - 0.015f) / Mathf.Max(0.01f, dur - 0.015f));
                    float main = Mathf.Sin(2f * Mathf.PI * freq * t);
                    float over = SampleWave(WaveType.Triangle, freq * 2f * t) * 0.18f;
                    data[start + k] = Mathf.Clamp(data[start + k] + (main + over) * env, -1f, 1f);
                }
            }

            AddNote(659.25f, 0.0f, 0.65f); // E5
            AddNote(523.25f, 0.34f, 0.95f); // C5
            return CreateClip("Doorbell_DingDong", data);
        }

        private static AudioClip CreateDoorRattleClip()
        {
            float totalDur = 0.18f;
            int n = Mathf.RoundToInt(totalDur * SampleRate);
            float[] data = new float[n];
            float[] delays = { 0f, 0.09f };

            foreach (float d in delays)
            {
                int start = Mathf.RoundToInt(d * SampleRate);
                int len = Mathf.RoundToInt(0.08f * SampleRate);
                float phase = 0f;
                for (int k = 0; k < len && start + k < n; k++)
                {
                    float u = k / (float)len;
                    float freq = 135f * Mathf.Pow(52f / 135f, u);
                    phase += freq / SampleRate;
                    float env = 0.24f * Mathf.Pow(0.001f / 0.24f, u);
                    data[start + k] = Mathf.Clamp(data[start + k] + SampleWave(WaveType.Triangle, phase) * env, -1f, 1f);
                }
            }
            return CreateClip("DoorRattle", data);
        }

        private static AudioClip CreateLowpassNoiseShot(string name, float dur, float cutoff, float peakGain, int seed)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            var bq = new Biquad();
            bq.SetLowpass(cutoff, 0.707f, SampleRate);
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Mathf.Max(1, n - 1);
                float env = peakGain * Mathf.Pow(0.001f / peakGain, u);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white) * env, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateDrawerClip(string name, float dur, float bpFreq, int seed)
        {
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            var bq = new Biquad();
            bq.SetBandpass(bpFreq, 1.4f, SampleRate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = t < 0.04f
                    ? Mathf.Lerp(0.001f, 0.12f, t / 0.04f)
                    : 0.12f * Mathf.Pow(0.001f / 0.12f, (t - 0.04f) / Mathf.Max(0.01f, dur - 0.04f));
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white) * env, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private static AudioClip CreateToiletFlushClip()
        {
            float dur = 2.6f;
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(999);
            var bq = new Biquad();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                if ((i & 31) == 0)
                {
                    float u = Mathf.Clamp01(t / 2.3f);
                    float freq = 920f * Mathf.Pow(340f / 920f, u);
                    bq.SetBandpass(freq, 0.85f, SampleRate);
                }
                float env;
                if (t < 0.25f) env = Mathf.Lerp(0.001f, 0.26f, t / 0.25f);
                else if (t < 1.3f) env = Mathf.Lerp(0.26f, 0.22f, (t - 0.25f) / 1.05f);
                else env = 0.22f * Mathf.Pow(0.001f / 0.22f, Mathf.Clamp01((t - 1.3f) / 1.25f));

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white) * env, -1f, 1f);
            }
            return CreateClip("ToiletFlush", data);
        }

        private static AudioClip CreateFootstepClip(string name, float freq, float q, float peakGain, int seed)
        {
            float dur = 0.07f;
            int n = Mathf.RoundToInt(dur * SampleRate);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            var bq = new Biquad();
            bq.SetBandpass(freq, q, SampleRate);
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Mathf.Max(1, n - 1);
                float env = peakGain * Mathf.Pow(0.001f / peakGain, u);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(bq.Process(white) * env, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private static void CrossfadeLoopEdges(float[] data, int fadeSamples)
        {
            int n = data.Length;
            fadeSamples = Mathf.Min(fadeSamples, n / 4);
            for (int i = 0; i < fadeSamples; i++)
            {
                float t = i / (float)fadeSamples;
                data[i] = Mathf.Lerp(data[n - fadeSamples + i], data[i], t);
            }
        }

        private struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

            public void SetBandpass(float freq, float q, float fs)
            {
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, fs * 0.45f) / fs;
                float alpha = Mathf.Sin(w0) / (2f * Mathf.Max(0.1f, q));
                float a0 = 1f + alpha;
                _b0 = alpha / a0;
                _b1 = 0f;
                _b2 = -alpha / a0;
                _a1 = (-2f * Mathf.Cos(w0)) / a0;
                _a2 = (1f - alpha) / a0;
            }

            public void SetLowpass(float freq, float q, float fs)
            {
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, fs * 0.45f) / fs;
                float cosW = Mathf.Cos(w0);
                float alpha = Mathf.Sin(w0) / (2f * Mathf.Max(0.1f, q));
                float a0 = 1f + alpha;
                _b0 = ((1f - cosW) * 0.5f) / a0;
                _b1 = (1f - cosW) / a0;
                _b2 = _b0;
                _a1 = (-2f * cosW) / a0;
                _a2 = (1f - alpha) / a0;
            }

            public float Process(float x)
            {
                float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1;
                _x1 = x;
                _y2 = _y1;
                _y1 = y;
                return y;
            }
        }
    }
}
