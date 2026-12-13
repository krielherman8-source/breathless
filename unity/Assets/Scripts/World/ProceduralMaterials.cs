using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Breathless
{
    /// <summary>
    /// Generates every texture at runtime (albedo, normal, metallic/smoothness) so the project ships with
    /// zero external texture files. Uses URP/Lit when URP is active, Standard otherwise.
    /// </summary>
    public static class ProceduralMaterials
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader lit, unlit, particle;
        static int size = 512;
        static int aniso = 8;
        public static bool Urp { get; private set; }

        public static void Init(QualityPreset q)
        {
            cache.Clear();
            size = q == QualityPreset.High ? 512 : 1024;
            aniso = q == QualityPreset.High ? 8 : 16;
            Urp = GraphicsSettings.currentRenderPipeline != null;
            lit = FindShader("BreathlessShaders/Lit", Urp ? "Universal Render Pipeline/Lit" : "Standard");
            unlit = FindShader("BreathlessShaders/Unlit", Urp ? "Universal Render Pipeline/Unlit" : "Unlit/Color");
            particle = FindShader("BreathlessShaders/Particles", Urp ? "Universal Render Pipeline/Particles/Unlit" : "Particles/Standard Unlit");
        }

        static Shader FindShader(string resource, string name)
        {
            var m = Resources.Load<Material>(resource);   // created by the editor setup so builds keep the shader
            if (m != null && m.shader != null) return m.shader;
            var s = Shader.Find(name);
            return s != null ? s : Shader.Find("Standard");
        }

        // ---------- tileable noise ----------
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        static float Value(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int ax = ((x0 % period) + period) % period, ay = ((y0 % period) + period) % period;
            int bx = (ax + 1) % period, by = (ay + 1) % period;
            float a = Mathf.Lerp(Hash(ax, ay, seed), Hash(bx, ay, seed), fx);
            float b = Mathf.Lerp(Hash(ax, by, seed), Hash(bx, by, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        public static float Fbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0; int f = baseFreq;
            for (int o = 0; o < octaves; o++) { sum += amp * Value(u * f, v * f, f, seed + o * 17); norm += amp; amp *= 0.5f; f *= 2; }
            return sum / norm;
        }

        delegate void Painter(float u, float v, out Color albedo, out float height, out float metal, out float smooth);

        static Material MakeLit(string key, Painter p, float bump = 1f, Color? emission = null)
        {
            Material cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            int n = size;
            var alb = new Texture2D(n, n, TextureFormat.RGBA32, true, false);
            var nrm = new Texture2D(n, n, TextureFormat.RGBA32, true, true);
            var ms = new Texture2D(n, n, TextureFormat.RGBA32, true, true);
            var h = new float[n * n];
            var ac = new Color32[n * n];
            var mc = new Color32[n * n];
            // pure math only (no Unity objects) so the heavy per-pixel painting runs on every CPU core: much faster load
            System.Threading.Tasks.Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    Color c; float ht, me, sm;
                    p((float)x / n, (float)y / n, out c, out ht, out me, out sm);
                    h[y * n + x] = ht;
                    ac[y * n + x] = c;
                    mc[y * n + x] = new Color(me, 1f, 0f, sm);
                }
            });
            var nc = new Color32[n * n];
            float k = 4f * bump;
            System.Threading.Tasks.Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float l = h[y * n + (x + n - 1) % n], r = h[y * n + (x + 1) % n];
                    float d = h[((y + n - 1) % n) * n + x], u = h[((y + 1) % n) * n + x];
                    var v = new Vector3((l - r) * k, (d - u) * k, 1f).normalized;
                    nc[y * n + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
                }
            });
            // makeNoLongerReadable = true: the CPU copy is dropped once uploaded (same pixels on screen, half the RAM)
            alb.SetPixels32(ac); alb.Apply(true, true);
            nrm.SetPixels32(nc); nrm.Apply(true, true);
            ms.SetPixels32(mc); ms.Apply(true, true);
            foreach (var t in new[] { alb, nrm, ms }) { t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = aniso; t.filterMode = FilterMode.Trilinear; }
            var m = new Material(lit) { name = "BR_" + key, enableInstancing = true };
            m.SetTexture("_BaseMap", alb); m.SetTexture("_MainTex", alb);
            m.SetColor("_BaseColor", Color.white); m.SetColor("_Color", Color.white);
            m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_Smoothness", 1f); m.SetFloat("_GlossMapScale", 1f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.EnableKeyword("_METALLICGLOSSMAP");
            if (emission.HasValue) SetEmission(m, emission.Value);
            cache[key] = m;
            return m;
        }

        public static void SetEmission(Material m, Color c)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c);
        }

        public static Material Get(string key)
        {
            switch (key)
            {
                case "metal": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {   // brushed bunker metal: streaks along U plus panel seams
                    float streak = Fbm(u * 0.25f, v * 8f, 8, 3, 3);
                    float seam = (Mathf.Repeat(u * 4f, 1f) < 0.012f || Mathf.Repeat(v * 2f, 1f) < 0.012f) ? 1f : 0f;
                    float g = 0.42f + streak * 0.16f - seam * 0.2f;
                    c = new Color(g, g * 1.02f, g * 1.06f); h = streak * 0.3f - seam; me = 0.9f; sm = 0.55f + streak * 0.2f - seam * 0.3f;
                });
                case "darkmetal": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 6, 4, 11); float g = 0.16f + n * 0.08f;
                    c = new Color(g, g, g * 1.08f); h = n * 0.5f; me = 0.85f; sm = 0.42f + n * 0.2f;
                });
                case "pod": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {   // rusted pod hull with scorch
                    float rust = Mathf.SmoothStep(0.45f, 0.75f, Fbm(u, v, 4, 5, 21));
                    float scorch = Mathf.SmoothStep(0.5f, 0.8f, Fbm(u + 0.3f, v, 3, 4, 22));
                    var paint = new Color(0.78f, 0.76f, 0.7f);
                    var rustC = new Color(0.45f, 0.2f, 0.08f);
                    c = Color.Lerp(Color.Lerp(paint, rustC, rust), new Color(0.05f, 0.04f, 0.04f), scorch * 0.85f);
                    h = rust * 0.6f + Fbm(u, v, 32, 2, 23) * 0.2f; me = Mathf.Lerp(0.8f, 0.15f, rust); sm = Mathf.Lerp(0.6f, 0.15f, Mathf.Max(rust, scorch));
                });
                case "regolith": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 8, 6, 31); float pebbles = Mathf.SmoothStep(0.62f, 0.7f, Fbm(u, v, 32, 2, 32));
                    c = Color.Lerp(new Color(0.36f, 0.29f, 0.24f), new Color(0.55f, 0.46f, 0.38f), n) * (1f - pebbles * 0.25f);
                    h = n + pebbles * 0.6f; me = 0f; sm = 0.12f + pebbles * 0.1f;
                }, 1.6f);
                case "soil": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 6, 6, 41);
                    c = Color.Lerp(new Color(0.22f, 0.16f, 0.11f), new Color(0.38f, 0.28f, 0.2f), n); h = n; me = 0f; sm = 0.08f;
                }, 1.8f);
                case "wetsoil": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 6, 6, 42);
                    c = Color.Lerp(new Color(0.1f, 0.08f, 0.07f), new Color(0.2f, 0.15f, 0.12f), n); h = n; me = 0f; sm = 0.55f;
                }, 1.4f);
                case "ore": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 6, 5, 51); float vein = Mathf.SmoothStep(0.6f, 0.66f, Fbm(u, v, 12, 3, 52));
                    c = Color.Lerp(new Color(0.3f, 0.25f, 0.22f), new Color(0.75f, 0.5f, 0.25f), vein); h = n + vein * 0.4f; me = vein * 0.8f; sm = 0.2f + vein * 0.5f;
                }, 1.5f);
                case "rock": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 4, 6, 61); float cr = Mathf.Abs(Fbm(u, v, 8, 3, 62) - 0.5f) < 0.02f ? 1f : 0f;
                    float g = 0.3f + n * 0.25f - cr * 0.15f; c = new Color(g, g * 0.97f, g * 0.93f); h = n - cr * 0.5f; me = 0f; sm = 0.25f;
                }, 2f);
                case "rubble": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 16, 4, 71); float g = 0.25f + n * 0.3f;
                    c = new Color(g * 1.05f, g, g * 0.9f); h = n * 1.5f; me = 0f; sm = 0.1f;
                }, 2.5f);
                case "concrete": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float n = Fbm(u, v, 8, 5, 81); float stain = Mathf.SmoothStep(0.55f, 0.8f, Fbm(u, v * 0.3f, 3, 3, 82));
                    float g = 0.5f + n * 0.12f - stain * 0.18f; c = new Color(g, g * 0.98f, g * 0.95f); h = n * 0.4f; me = 0f; sm = 0.2f + stain * 0.2f;
                });
                case "hazard": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    bool y = Mathf.Repeat((u + v) * 6f, 1f) < 0.5f; float wear = Fbm(u, v, 16, 3, 91);
                    c = y ? new Color(0.95f, 0.72f, 0.08f) : new Color(0.06f, 0.06f, 0.06f); if (wear > 0.66f) c = Color.Lerp(c, new Color(0.4f, 0.4f, 0.42f), 0.7f);
                    h = wear * 0.2f; me = wear > 0.66f ? 0.8f : 0.1f; sm = 0.4f;
                });
                case "hull": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float rivet = (Mathf.Repeat(u * 8f, 1f) - 0.5f) * (Mathf.Repeat(u * 8f, 1f) - 0.5f) + (Mathf.Repeat(v * 8f, 1f) - 0.5f) * (Mathf.Repeat(v * 8f, 1f) - 0.5f) < 0.004f ? 1f : 0f;
                    float n = Fbm(u, v, 4, 4, 101); c = new Color(0.32f + n * 0.1f, 0.36f + n * 0.1f, 0.36f + n * 0.08f); h = rivet + n * 0.2f; me = 0.85f; sm = 0.45f;
                });
                case "skin": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {   // irradiated, mottled, peeling
                    float m = Fbm(u, v, 8, 5, 111); float peel = Mathf.SmoothStep(0.62f, 0.68f, Fbm(u, v, 12, 3, 112));
                    c = Color.Lerp(new Color(0.55f, 0.47f, 0.4f), new Color(0.38f, 0.26f, 0.24f), m); c = Color.Lerp(c, new Color(0.7f, 0.55f, 0.5f), peel);
                    h = m * 0.3f + peel * 0.3f; me = 0f; sm = 0.35f;
                });
                case "cloth": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float weave = (Mathf.Sin(u * 400f) + Mathf.Sin(v * 400f)) * 0.25f + 0.5f; float dirt = Fbm(u, v, 6, 4, 121);
                    c = new Color(0.25f, 0.23f, 0.19f) * (0.7f + dirt * 0.5f); h = weave * 0.3f; me = 0f; sm = 0.1f;
                });
                case "plant": return MakeLit(key, (float u, float v, out Color c, out float h, out float me, out float sm) =>
                {
                    float vein = Mathf.Abs(Mathf.Sin(v * 60f + Fbm(u, v, 4, 2, 131) * 6f)); c = Color.Lerp(new Color(0.12f, 0.4f, 0.16f), new Color(0.3f, 0.65f, 0.3f), vein);
                    h = vein * 0.3f; me = 0f; sm = 0.5f;
                });
                default: return MakeLit("metal", (float u, float v, out Color c, out float h, out float me, out float sm) => { c = Color.gray; h = 0; me = 0.5f; sm = 0.5f; });
            }
        }

        public static Material Tinted(string key, Color tint)
        {
            string k = key + "#" + ColorUtility.ToHtmlStringRGBA(tint);
            Material m;
            if (cache.TryGetValue(k, out m)) return m;
            m = new Material(Get(key)) { name = "BR_" + k, enableInstancing = true };
            m.SetColor("_BaseColor", tint); m.SetColor("_Color", tint);
            cache[k] = m;
            return m;
        }

        /// <summary>Emissive accent strips, screens and lamp lenses (bloom picks them up).</summary>
        public static Material Emissive(Color c, float intensity)
        {
            string k = "emis#" + ColorUtility.ToHtmlStringRGB(c) + intensity.ToString("0.0");
            Material m;
            if (cache.TryGetValue(k, out m)) return m;
            m = new Material(lit) { name = "BR_" + k, enableInstancing = true };
            m.SetColor("_BaseColor", c * 0.3f); m.SetColor("_Color", c * 0.3f);
            SetEmission(m, c * intensity);
            cache[k] = m;
            return m;
        }

        public static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Mode", 3f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_ALPHABLEND_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>Holographic blueprint: cyan when valid, red when it cannot be confirmed. Scanlines scroll via HologramFx.</summary>
        public static Material Holo(bool valid)
        {
            string k = valid ? "holo_cyan" : "holo_red";
            Material m;
            if (cache.TryGetValue(k, out m)) return m;
            var tex = new Texture2D(4, 64, TextureFormat.RGBA32, true, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1, 1, 1, (y % 8) < 2 ? 1f : 0.45f));
            tex.Apply(); tex.wrapMode = TextureWrapMode.Repeat;
            Color c = valid ? GameConfig.Cyan : GameConfig.Danger;
            m = new Material(lit) { name = "BR_" + k, enableInstancing = true };
            MakeTransparent(m);
            m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex);
            m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 0.32f)); m.SetColor("_Color", new Color(c.r, c.g, c.b, 0.32f));
            m.SetTextureScale("_BaseMap", new Vector2(1f, 6f));
            SetEmission(m, c * 2.2f);
            cache[k] = m;
            return m;
        }

        public static Material Liquid(Color c, float alpha, float smooth)
        {
            string k = "liq#" + ColorUtility.ToHtmlStringRGB(c);
            Material m;
            if (cache.TryGetValue(k, out m)) return m;
            m = new Material(Get("wetsoil")) { name = "BR_" + k, enableInstancing = true };
            MakeTransparent(m);
            m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, alpha)); m.SetColor("_Color", new Color(c.r, c.g, c.b, alpha));
            m.SetFloat("_Smoothness", smooth);
            cache[k] = m;
            return m;
        }

        public static Material Particle(Color c)
        {
            string k = "ptc#" + ColorUtility.ToHtmlStringRGBA(c);
            Material m;
            if (cache.TryGetValue(k, out m)) return m;
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
                }
            tex.Apply();
            m = new Material(particle) { name = "BR_" + k, enableInstancing = true };
            MakeTransparent(m);
            m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex);
            m.SetColor("_BaseColor", c); m.SetColor("_Color", c);
            cache[k] = m;
            return m;
        }

        public static Material Unlit(Color c)
        {
            var m = new Material(unlit) { enableInstancing = true };
            m.SetColor("_BaseColor", c); m.SetColor("_Color", c);
            return m;
        }
    }

    /// <summary>Scrolls the hologram scanlines. Touches only the two shared hologram materials (no per-frame allocations).</summary>
    public class HologramFx : MonoBehaviour
    {
        Material cyan, red;
        void Start() { cyan = ProceduralMaterials.Holo(true); red = ProceduralMaterials.Holo(false); }
        void Update()
        {
            var o = new Vector2(0f, -Time.time * 0.6f);
            cyan.SetTextureOffset("_BaseMap", o);
            red.SetTextureOffset("_BaseMap", o);
        }
    }
}
