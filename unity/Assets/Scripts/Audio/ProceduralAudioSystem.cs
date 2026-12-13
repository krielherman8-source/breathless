using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// Every sound is synthesised at startup with AudioClip.Create: helmet breathing (calm / close / fast / gasping),
    /// wind and bunker hum ambience, pipe hiss, creaks, alarms, chimes, the win chord. Effects and ambience buses
    /// scale under a master volume from Settings.
    /// </summary>
    public class ProceduralAudioSystem : MonoBehaviour
    {
        const int Rate = 22050;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        AudioSource breath, wind, hum, hiss;
        AudioLowPassFilter humFilter;
        AudioSource[] pool2d, pool3d;     // one-shots reuse a fixed set of sources: no GameObject spawned per sound
        int next2d, next3d;
        float breathVol, windVol, humVol, breathPitch = 1f, humCut = 8000f;
        float hissLevel;
        Vector3 hissPos;

        public void Init()
        {
            clips["breath"] = Make(4f, (t, r) => { float cyc = t % 4f; float env = cyc < 1.4f ? Mathf.Sin(cyc / 1.4f * Mathf.PI) : cyc > 2f && cyc < 3.5f ? Mathf.Sin((cyc - 2f) / 1.5f * Mathf.PI) * 0.7f : 0f; return Noise(r) * env * 0.35f; }, true);
            clips["wind"] = Make(6f, (t, r) => Brown(r) * (0.6f + 0.4f * Mathf.Sin(t * 1.05f)) * 0.6f, true);
            clips["hum"] = Make(2f, (t, r) => (Mathf.Sin(t * 50f * 6.283f) * 0.3f + Mathf.Sin(t * 100f * 6.283f) * 0.15f + Noise(r) * 0.03f) * 0.5f, true);
            clips["hiss"] = Make(2f, (t, r) => Noise(r) * 0.4f, true);
            clips["creak"] = Make(1.2f, (t, r) => Mathf.Sin(6.283f * (90f + 40f * Mathf.Sin(t * 7f)) * t) * Mathf.Exp(-t * 2f) * 0.6f + Noise(r) * 0.05f);
            clips["collapse"] = Make(2.5f, (t, r) => Brown(r) * Mathf.Exp(-t * 1.4f) * 1.6f);
            clips["burst"] = Make(1.2f, (t, r) => Noise(r) * Mathf.Exp(-t * 3f));
            clips["alarm"] = Make(1.6f, (t, r) => Mathf.Sign(Mathf.Sin(6.283f * (t % 0.8f < 0.4f ? 660f : 520f) * t)) * 0.25f);
            clips["chime"] = Make(1.2f, (t, r) => (Mathf.Sin(6.283f * (t < 0.25f ? 880f : 1320f) * t)) * Mathf.Exp(-(t % 0.25f) * 2f) * 0.4f);
            clips["win"] = Make(4f, (t, r) => (Mathf.Sin(6.283f * 261.6f * t) + Mathf.Sin(6.283f * 329.6f * t) + Mathf.Sin(6.283f * 392f * t)) * 0.18f * Mathf.Min(1f, t * 3f) * Mathf.Exp(-t * 0.6f));
            clips["dig"] = Make(0.25f, (t, r) => Brown(r) * Mathf.Exp(-t * 14f) * 1.4f);
            clips["bolt"] = Make(0.4f, (t, r) => Mathf.Sin(6.283f * 1800f * t) * Mathf.Exp(-t * 18f) * 0.5f + Noise(r) * Mathf.Exp(-t * 30f) * 0.3f);
            clips["cycle"] = Make(2.5f, (t, r) => Noise(r) * 0.25f * Mathf.Sin(t / 2.5f * Mathf.PI));
            clips["hurt"] = Make(0.4f, (t, r) => Noise(r) * Mathf.Exp(-t * 8f) * 0.8f);
            clips["drip"] = Make(0.3f, (t, r) => Mathf.Sin(6.283f * (1200f - t * 2000f) * t) * Mathf.Exp(-t * 20f) * 0.5f);
            clips["collar"] = Make(0.8f, (t, r) => Mathf.Sin(6.283f * (300f + t * 900f) * t) * 0.3f * Mathf.Exp(-t * 2f));
            clips["cage"] = Make(0.6f, (t, r) => Noise(r) * Mathf.Exp(-t * 10f) + Mathf.Sin(6.283f * 140f * t) * Mathf.Exp(-t * 6f) * 0.5f);
            clips["spinup"] = Make(3f, (t, r) => Mathf.Sin(6.283f * (40f + t * t * 60f) * t) * 0.35f * Mathf.Min(1f, t));
            breath = Loop("breath", 0.4f, false); wind = Loop("wind", 0.5f, false); hum = Loop("hum", 0.25f, false); hiss = Loop("hiss", 0f, true);
            humFilter = hum.gameObject.AddComponent<AudioLowPassFilter>();
            pool2d = MakePool(4, 0f); pool3d = MakePool(14, 1f);
        }

        AudioSource[] MakePool(int count, float spatial)
        {
            var arr = new AudioSource[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("OneShot" + i); go.transform.SetParent(transform);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = spatial; s.minDistance = 2f; s.maxDistance = 70f; s.rolloffMode = AudioRolloffMode.Linear;
                arr[i] = s;
            }
            return arr;
        }

        static float noiseState; static uint seed = 22222;
        static float Noise(System.Random r) { return (float)r.NextDouble() * 2f - 1f; }
        static float Brown(System.Random r) { noiseState = Mathf.Clamp(noiseState + Noise(r) * 0.08f, -1f, 1f); seed++; return noiseState; }

        AudioClip Make(float seconds, System.Func<float, System.Random, float> f, bool loop = false)
        {
            int n = (int)(seconds * Rate);
            var data = new float[n]; var r = new System.Random(n);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f((float)i / Rate, r), -1f, 1f);
            if (loop) { int fade = Rate / 20; for (int i = 0; i < fade; i++) { float k = (float)i / fade; data[i] *= k; data[n - 1 - i] *= k; } }
            var c = AudioClip.Create("br_" + seconds, n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        AudioSource Loop(string clip, float vol, bool spatial)
        {
            var go = new GameObject("Audio_" + clip); go.transform.SetParent(transform);
            var s = go.AddComponent<AudioSource>(); s.clip = clips[clip]; s.loop = true; s.volume = vol; s.spatialBlend = spatial ? 1f : 0f; s.Play();
            return s;
        }

        float Bus(AudioBus b) { var st = Game.Settings; return st.master * (b == AudioBus.Effects ? st.effects : st.ambience); }

        public void Play(string name, float vol)
        {
            AudioClip c; if (!clips.TryGetValue(name, out c)) return;
            var s = pool2d[next2d]; next2d = (next2d + 1) % pool2d.Length;
            s.PlayOneShot(c, vol * Bus(AudioBus.Effects));
        }

        public void PlayAt(string name, Vector3 pos, float vol)
        {
            AudioClip c; if (!clips.TryGetValue(name, out c)) return;
            var s = pool3d[next3d]; next3d = (next3d + 1) % pool3d.Length;
            s.transform.position = pos;
            s.PlayOneShot(c, vol * Bus(AudioBus.Effects));
        }

        public void Hiss(Vector3 pos, float amount) { if (amount > hissLevel) { hissLevel = amount; hissPos = pos; } }

        void Update()
        {
            if (Game.Player == null || Game.State == null) return;
            var p = Game.Player; float suit = Game.State.suit;
            bool outside = !Game.Atmos.Breathable(p.Zone);
            bool surface = p.Zone == ZoneId.Surface;
            float dt = Time.unscaledDeltaTime * 4f;     // glide to the targets: no clicks when you walk through a door
            float fx = Bus(AudioBus.Effects), amb = Bus(AudioBus.Ambience);
            breathVol = Mathf.MoveTowards(breathVol, fx * (outside ? 0.6f : 0.25f), dt);
            breathPitch = Mathf.MoveTowards(breathPitch, suit <= 0.5f ? 1.8f : suit < 25f ? 1.45f : outside ? 1.1f : 0.95f, dt);
            windVol = Mathf.MoveTowards(windVol, amb * (surface ? 0.55f : 0.06f), dt);
            humVol = Mathf.MoveTowards(humVol, amb * (surface ? 0.03f : 0.25f), dt);
            humCut = Mathf.MoveTowards(humCut, outside ? 600f : 8000f, dt * 20000f);   // room hum muffles as you go onto suit air
            breath.volume = breathVol; breath.pitch = breathPitch;
            wind.volume = windVol; hum.volume = humVol; humFilter.cutoffFrequency = humCut;
            hiss.transform.position = hissPos; hiss.volume = fx * hissLevel;
            hissLevel = Mathf.Max(0f, hissLevel - Time.deltaTime);
        }
    }
}
