using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Breathless
{
    /// <summary>Positions and handles every system needs from the built world.</summary>
    public class WorldRefs
    {
        public Transform Root;
        public Vector3 PlayerSpawn;
        public float SpawnYaw;
        public readonly Dictionary<ZoneId, Bounds> ZoneBounds = new Dictionary<ZoneId, Bounds>();
        public readonly Dictionary<ZoneId, Door> Hatches = new Dictionary<ZoneId, Door>();   // ARK hatches + mine hatch
        public readonly Dictionary<ZoneId, Vector3> Inside = new Dictionary<ZoneId, Vector3>();  // a standing point in each zone
        public readonly Dictionary<ZoneId, Vector3> HatchOutside = new Dictionary<ZoneId, Vector3>();
        public readonly Dictionary<ZoneId, List<Vector3>> Lanes = new Dictionary<ZoneId, List<Vector3>>();
        public readonly Dictionary<ZoneId, Vector3> BenchPos = new Dictionary<ZoneId, Vector3>();
        public AirlockController Airlock;
        public Vector3 AirlockOutside, AirlockChamber, AirlockInside;
        public Transform Pod;
        public Vector3 PodPos;
        public Vector3 BunkerCenter, PlantPos, OrbPos, MonitorPos, GeneratorPos, TankPos, PumpWreckPos;
        public Vector3 TurbinePos, LandfillPos, FlarePos;
        public Vector3[] WellheadSockets;
        public Vector3[] Pylons;
        public Vector3 MineOrigin, DriftOrigin;
        public readonly List<Vector3> CachePositions = new List<Vector3>();
        public readonly List<Vector3> FeralSpawns = new List<Vector3>();
        public readonly Dictionary<string, Vector3> ScanSpots = new Dictionary<string, Vector3>();
        public Light Sun;
        Bounds[] zb = new Bounds[7];
        bool[] zh = new bool[7];

        /// <summary>Call once after the world is built: copies zone bounds into flat arrays so ZoneAt is allocation-free and fast.</summary>
        public void FinaliseBounds()
        {
            foreach (var kv in ZoneBounds) { zb[(int)kv.Key] = kv.Value; zh[(int)kv.Key] = true; }
        }

        public ZoneId ZoneAt(Vector3 p)
        {
            for (int i = 1; i < 7; i++) if (zh[i] && zb[i].Contains(p)) return (ZoneId)i;
            return ZoneId.Surface;
        }
    }

    /// <summary>
    /// Builds the outdoor crash site and burning pod, the surface and lanes, Bunker 1 with a working
    /// two-door airlock, ARK-01/02/03, Northfield Landfill Cell 4, the Wet bluff dig and the pylon line.
    /// </summary>
    public static class BreathlessWorldBuilder
    {
        public const float BunkerMinX = -9f, BunkerMaxX = 9f, BunkerMinZ = 32f, BunkerMaxZ = 48.5f, BunkerH = 4f;
        static Transform root;

        public static float GroundHeight(float x, float z)
        {
            float h = (ProceduralMaterials.Fbm(x / 400f + 0.5f, z / 400f + 0.5f, 4, 5, 7) - 0.5f) * 9f;
            float crater = Vector2.Distance(new Vector2(x, z), new Vector2(8f, -6f));
            h -= Mathf.Exp(-crater * crater / 40f) * 2.2f;
            h += Mathf.Exp(-(crater - 6.5f) * (crater - 6.5f) / 4f) * 0.8f;
            float lm = Vector2.Distance(new Vector2(x, z), new Vector2(100f, 278f));
            h += Mathf.Exp(-lm * lm / 260f) * 7f;                      // landfill mound
            h = Flatten(h, x, z, -14f, 32f, 24f, 56f, 6f);            // bunker + bluff pad
            h = Flatten(h, x, z, -72f, -46f, 80f, 100f, 6f);          // ARK-01
            h = Flatten(h, x, z, 8f, 32f, 136f, 160f, 6f);            // ARK-02
            h = Flatten(h, x, z, 76f, 104f, 192f, 222f, 6f);          // ARK-03
            return h;
        }

        static float Flatten(float h, float x, float z, float x0, float x1, float z0, float z1, float blend)
        {
            float dx = Mathf.Max(x0 - x, 0f, x - x1), dz = Mathf.Max(z0 - z, 0f, z - z1);
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return Mathf.Lerp(0f, h, Mathf.SmoothStep(0f, 1f, d / blend));
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider = true)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider)
            {
                Object.Destroy(g.GetComponent<Collider>());
                if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.5f) NoShadow(g);   // strips, skirts, stripes, screens: shadows add cost, not looks
            }
            return g;
        }

        /// <summary>Tiny emissive / decorative parts do not cast shadows.</summary>
        public static void NoShadow(GameObject g)
        {
            var r = g.GetComponent<Renderer>();
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool collider = false, Vector3? euler = null)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            if (euler.HasValue) g.transform.localEulerAngles = euler.Value;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider)
            {
                Object.Destroy(g.GetComponent<Collider>());
                if (Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z)) < 0.5f) NoShadow(g);
            }
            return g;
        }

        public static Light PointLight(Transform parent, Vector3 pos, Color c, float intensity, float range, bool shadows = false)
        {
            var g = new GameObject("Light");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            LightCuller.Track(l);
            return l;
        }

        public static Light SpotLight(Transform parent, Vector3 pos, Vector3 euler, Color c, float intensity, float range, float angle)
        {
            var l = PointLight(parent, pos, c, intensity, range, true);
            l.type = LightType.Spot; l.spotAngle = angle;
            l.transform.localEulerAngles = euler;
            return l;
        }

        public static ParticleSystem Particles(Transform parent, Vector3 pos, Color c, float rate, float life, float speed, float size, float gravity, float radius)
        {
            var g = new GameObject("FX");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var ps = g.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = c; main.startLifetime = life; main.startSpeed = speed; main.startSize = size;
            main.gravityModifier = gravity; main.maxParticles = 600; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralMaterials.Particle(c);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        public static WorldRefs Build(Transform worldRoot)
        {
            root = worldRoot;
            var w = new WorldRefs { Root = worldRoot };
            BuildSkyAndLight(w);
            BuildTerrain();
            BuildCrashSite(w);
            BuildBunker(w);
            BuildBluff(w);
            BuildArk(w, ZoneId.Ark01, new Vector3(-60f, 0f, 90f), new Vector3(16f, 5f, 12f), new Color(0.2f, 0.95f, 0.85f), "ARK-01  LIFE / GROW");
            BuildArk(w, ZoneId.Ark02, new Vector3(20f, 0f, 150f), new Vector3(16f, 5f, 12f), new Color(1f, 0.55f, 0.2f), "ARK-02  BODY / MIND");
            BuildArk(w, ZoneId.Ark03, new Vector3(90f, 0f, 210f), new Vector3(20f, 7f, 16f), new Color(1f, 0.78f, 0.3f), "ARK-03  GENERATE / STORE / MINE");
            BuildLandfill(w);
            BuildLanesAndPylons(w);
            w.FinaliseBounds();
            StaticBatchWorld(w);
            return w;
        }

        /// <summary>
        /// Combines every motionless world mesh (bunker, ARK hulls, bluff, lane posts, boulders...) into a few big
        /// static batches, grouped by material. Doors, hatches, the pod, the strobe lens and the terrain chunks are left
        /// alone, and colliders are untouched, so gameplay is identical.
        /// </summary>
        static void StaticBatchWorld(WorldRefs w)
        {
            var list = new List<GameObject>(2048);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var go = r.gameObject;
                if (go.name.StartsWith("TerrainChunk") || go.name == "StrobeLens") continue;
                if (w.Pod != null && r.transform.IsChildOf(w.Pod)) continue;
                if (r.GetComponentInParent<Door>() != null) continue;
                if (r.GetComponent<MeshFilter>() == null) continue;
                list.Add(go);
            }
            if (list.Count > 1) StaticBatchingUtility.Combine(list.ToArray(), root.gameObject);
        }

        static void BuildSkyAndLight(WorldRefs w)
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(root);
            sunGo.transform.rotation = Quaternion.Euler(16f, -38f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.78f, 0.6f); sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.9f;
            w.Sun = sun;
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0105f;
            RenderSettings.fogColor = new Color(0.46f, 0.38f, 0.33f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.45f, 0.45f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.32f, 0.27f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.1f, 0.09f);
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var sky = new Material(skyShader);
                sky.SetFloat("_SunSize", 0.05f); sky.SetFloat("_AtmosphereThickness", 2.1f);
                sky.SetColor("_SkyTint", new Color(0.62f, 0.45f, 0.38f)); sky.SetColor("_GroundColor", new Color(0.2f, 0.16f, 0.14f));
                sky.SetFloat("_Exposure", 1.1f);
                RenderSettings.skybox = sky;
            }
        }

        static void BuildTerrain()
        {
            const int n = 241; const float span = 480f; const int chunk = 40;   // 6 x 6 chunks of 40 x 40 quads
            float step = span / (n - 1);
            Vector3 origin = new Vector3(-200f, 0f, -120f);
            var hts = new float[n * n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) hts[z * n + x] = GroundHeight(origin.x + x * step, origin.z + z * step);
            var mat = ProceduralMaterials.Get("regolith");
            var parent = new GameObject("Terrain").transform;
            parent.SetParent(root);
            int cv = chunk + 1;
            var verts = new Vector3[cv * cv]; var nrms = new Vector3[cv * cv]; var tans = new Vector4[cv * cv]; var uvs = new Vector2[cv * cv];
            var tris = new int[chunk * chunk * 6];
            int t = 0;
            for (int z = 0; z < chunk; z++)
                for (int x = 0; x < chunk; x++)
                {
                    int i = z * cv + x;
                    tris[t++] = i; tris[t++] = i + cv; tris[t++] = i + 1;
                    tris[t++] = i + 1; tris[t++] = i + cv; tris[t++] = i + cv + 1;
                }
            for (int cz = 0; cz < (n - 1) / chunk; cz++)
                for (int cx = 0; cx < (n - 1) / chunk; cx++)
                {
                    for (int lz = 0; lz < cv; lz++)
                        for (int lx = 0; lx < cv; lx++)
                        {
                            int gx = cx * chunk + lx, gz = cz * chunk + lz;
                            int xl = Mathf.Max(gx - 1, 0), xr = Mathf.Min(gx + 1, n - 1), zd = Mathf.Max(gz - 1, 0), zu = Mathf.Min(gz + 1, n - 1);
                            float dhx = (hts[gz * n + xr] - hts[gz * n + xl]) / ((xr - xl) * step);
                            float dhz = (hts[zu * n + gx] - hts[zd * n + gx]) / ((zu - zd) * step);
                            float wx = origin.x + gx * step, wz = origin.z + gz * step;
                            int k = lz * cv + lx;
                            verts[k] = new Vector3(wx, hts[gz * n + gx], wz);
                            nrms[k] = new Vector3(-dhx, 1f, -dhz).normalized;
                            var tg = new Vector3(1f, dhx, 0f).normalized;
                            tans[k] = new Vector4(tg.x, tg.y, tg.z, -1f);
                            uvs[k] = new Vector2(wx / 6f, wz / 6f);
                        }
                    var mesh = new Mesh { name = "TerrainChunk" + cx + "_" + cz };
                    mesh.vertices = verts; mesh.normals = nrms; mesh.tangents = tans; mesh.uv = uvs; mesh.triangles = tris;
                    mesh.RecalculateBounds();
                    var go = new GameObject("TerrainChunk" + cx + "_" + cz);
                    go.transform.SetParent(parent);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                }
            // scattered boulders and debris
            var rnd = new System.Random(42);
            var rock = ProceduralMaterials.Get("rock");
            for (int i = 0; i < 140; i++)
            {
                float x = (float)rnd.NextDouble() * 400f - 180f, z = (float)rnd.NextDouble() * 420f - 100f;
                if (Mathf.Abs(x) < 20f && z > 20f && z < 60f) continue;
                float s = 0.6f + (float)rnd.NextDouble() * 2.6f;
                Prim(PrimitiveType.Sphere, root, "Boulder", new Vector3(x, GroundHeight(x, z) + s * 0.2f, z), new Vector3(s * 1.3f, s * 0.7f, s), rock, true, new Vector3(0, (float)rnd.NextDouble() * 360f, 0));
            }
        }

        static void BuildCrashSite(WorldRefs w)
        {
            w.PodPos = new Vector3(8f, GroundHeight(8f, -6f) + 1.1f, -6f);
            var pod = new GameObject("EscapePod").transform;
            pod.SetParent(root);
            pod.position = w.PodPos;
            pod.rotation = Quaternion.Euler(18f, 35f, -24f);
            var hull = ProceduralMaterials.Get("pod");
            Prim(PrimitiveType.Capsule, pod, "Hull", Vector3.zero, new Vector3(2.6f, 2.2f, 2.6f), hull, true, new Vector3(90f, 0, 0));
            Prim(PrimitiveType.Cylinder, pod, "HeatShield", new Vector3(0, 0, -2.0f), new Vector3(2.9f, 0.15f, 2.9f), ProceduralMaterials.Get("darkmetal"), false, new Vector3(90f, 0, 0));
            Prim(PrimitiveType.Cube, pod, "BlownHatch", new Vector3(1.8f, -0.9f, 0.6f), new Vector3(1.2f, 0.1f, 1.4f), hull, true, new Vector3(0, 30f, 70f));
            Prim(PrimitiveType.Cube, pod, "Window", new Vector3(0, 0.9f, 0.6f), new Vector3(0.9f, 0.05f, 0.5f), ProceduralMaterials.Emissive(new Color(1f, 0.4f, 0.1f), 1.5f));
            var fire = PointLight(pod, new Vector3(0, 0.4f, -1.5f), new Color(1f, 0.45f, 0.12f), 9f, 16f, true);
            var fl = fire.gameObject.AddComponent<FlickerLight>(); fl.BaseIntensity = 9f; fl.Amount = 0.45f;
            Particles(pod, new Vector3(0, 0, -1.6f), new Color(1f, 0.5f, 0.15f, 0.9f), 60f, 0.8f, 1.6f, 0.8f, -0.3f, 0.7f);
            Particles(pod, new Vector3(0, 0.5f, -1.4f), new Color(0.18f, 0.16f, 0.15f, 0.55f), 22f, 6f, 1.2f, 3f, -0.05f, 0.8f);
            var strobe = PointLight(pod, new Vector3(0, 1.4f, 0.4f), Color.red, 4f, 10f);
            strobe.gameObject.AddComponent<Strobe>().Target = strobe;
            // torn chute
            Prim(PrimitiveType.Quad, root, "Chute", w.PodPos + new Vector3(-5f, -0.6f, 4f), new Vector3(6f, 4f, 1f), ProceduralMaterials.Tinted("cloth", new Color(1f, 0.45f, 0.2f)), false, new Vector3(80f, 20f, 0));
            w.Pod = pod;
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(-6f + i * 9f, 0, 6f + i * 4f); p.y = GroundHeight(p.x, p.z) + 0.3f;
                w.CachePositions.Add(p);
                Prim(PrimitiveType.Cube, root, "Debris", p + new Vector3(1.4f, 0.1f, 0.4f), new Vector3(2.2f, 0.4f, 1.1f), hull, true, new Vector3(10f, i * 50f, 14f));
            }
            w.PlayerSpawn = new Vector3(3f, GroundHeight(3f, -1f) + 1.2f, -1f);
            w.SpawnYaw = 0f;
        }

        static void BuildBunker(WorldRefs w)
        {
            var b = new GameObject("Bunker1").transform; b.SetParent(root);
            var metal = ProceduralMaterials.Get("metal"); var conc = ProceduralMaterials.Get("concrete"); var dark = ProceduralMaterials.Get("darkmetal");
            float cx = 0f, cz = (BunkerMinZ + BunkerMaxZ) * 0.5f, lx = BunkerMaxX - BunkerMinX, lz = BunkerMaxZ - BunkerMinZ;
            Box(b, "Floor", new Vector3(cx, -0.15f, cz), new Vector3(lx + 1f, 0.3f, lz + 1f), dark);
            Box(b, "Roof", new Vector3(cx, BunkerH + 0.3f, cz), new Vector3(lx + 1.2f, 0.6f, lz + 1.2f), conc);
            Box(b, "WallW", new Vector3(BunkerMinX - 0.2f, BunkerH / 2, cz), new Vector3(0.4f, BunkerH, lz), metal);
            Box(b, "WallN", new Vector3(cx, BunkerH / 2, BunkerMaxZ + 0.2f), new Vector3(lx + 0.8f, BunkerH, 0.4f), metal);
            // east wall with the mine hatch gap at z 39.6..41.0
            Box(b, "WallE_S", new Vector3(BunkerMaxX + 0.2f, BunkerH / 2, (BunkerMinZ + 39.6f) / 2), new Vector3(0.4f, BunkerH, 39.6f - BunkerMinZ), metal);
            Box(b, "WallE_N", new Vector3(BunkerMaxX + 0.2f, BunkerH / 2, (41f + BunkerMaxZ) / 2), new Vector3(0.4f, BunkerH, BunkerMaxZ - 41f), metal);
            Box(b, "WallE_Top", new Vector3(BunkerMaxX + 0.2f, 3.3f, 40.3f), new Vector3(0.4f, 1.4f, 1.4f), metal);
            // south wall with the inner airlock door gap x -1.2..1.2
            Box(b, "WallS_W", new Vector3((BunkerMinX - 1.2f) / 2, BunkerH / 2, BunkerMinZ - 0.2f), new Vector3(BunkerMinX * -1 - 1.2f, BunkerH, 0.4f), metal);
            Box(b, "WallS_E", new Vector3((BunkerMaxX + 1.2f) / 2, BunkerH / 2, BunkerMinZ - 0.2f), new Vector3(BunkerMaxX - 1.2f, BunkerH, 0.4f), metal);
            Box(b, "WallS_Top", new Vector3(0, 3.3f, BunkerMinZ - 0.2f), new Vector3(2.4f, 1.4f, 0.4f), metal);
            // emissive ceiling strips + practical lights
            for (int i = 0; i < 3; i++)
            {
                float z = BunkerMinZ + 3f + i * 5.5f;
                Box(b, "Strip", new Vector3(0, BunkerH - 0.05f, z), new Vector3(10f, 0.06f, 0.25f), ProceduralMaterials.Emissive(new Color(0.75f, 0.95f, 1f), 3f), false);
                PointLight(b, new Vector3(0, BunkerH - 0.6f, z), new Color(0.8f, 0.92f, 1f), 2.4f, 12f, i == 1);
            }
            Box(b, "HazardSkirt", new Vector3(0, 0.15f, BunkerMinZ + 0.1f), new Vector3(lx, 0.3f, 0.05f), ProceduralMaterials.Get("hazard"), false);
            // Airlock chamber x -2..2, z 28..32
            var a = new GameObject("Airlock").transform; a.SetParent(root);
            Box(a, "LockFloor", new Vector3(0, -0.15f, 30f), new Vector3(4.4f, 0.3f, 4.4f), dark);
            Box(a, "LockRoof", new Vector3(0, 3.35f, 30f), new Vector3(4.8f, 0.5f, 4.8f), conc);
            Box(a, "LockW", new Vector3(-2.2f, 1.6f, 30f), new Vector3(0.4f, 3.2f, 4f), metal);
            Box(a, "LockE", new Vector3(2.2f, 1.6f, 30f), new Vector3(0.4f, 3.2f, 4f), metal);
            Box(a, "OuterFrameW", new Vector3(-1.7f, 1.6f, 27.8f), new Vector3(0.8f, 3.2f, 0.4f), ProceduralMaterials.Get("hazard"));
            Box(a, "OuterFrameE", new Vector3(1.7f, 1.6f, 27.8f), new Vector3(0.8f, 3.2f, 0.4f), ProceduralMaterials.Get("hazard"));
            Box(a, "OuterTop", new Vector3(0, 2.9f, 27.8f), new Vector3(2.6f, 0.6f, 0.4f), metal);
            var inner = MakeDoor(a, "InnerDoor", new Vector3(0, 1.3f, BunkerMinZ - 0.2f), new Vector3(2.4f, 2.6f, 0.2f), new Vector3(0, 2.4f, 0), ZoneId.Bunker, ZoneId.Airlock);
            var outer = MakeDoor(a, "OuterDoor", new Vector3(0, 1.3f, 27.8f), new Vector3(2.6f, 2.6f, 0.25f), new Vector3(0, 2.4f, 0), ZoneId.Airlock, ZoneId.Surface);
            inner.Label = "Inner lock door"; outer.Label = "Outer lock door";
            w.Airlock = a.gameObject.AddComponent<AirlockController>();
            w.Airlock.Inner = inner; w.Airlock.Outer = outer;
            var lockLight = PointLight(a, new Vector3(0, 2.8f, 30f), new Color(1f, 0.5f, 0.2f), 2f, 6f);
            lockLight.name = "LockLight";
            // exterior: blast frame, red strobe the player sees from the pod, flood light
            var strobe = PointLight(root, new Vector3(0, 4.2f, 27.4f), new Color(1f, 0.1f, 0.05f), 8f, 30f);
            var st = strobe.gameObject.AddComponent<Strobe>(); st.Target = strobe; st.Intensity = 8f;
            st.Lens = Prim(PrimitiveType.Sphere, root, "StrobeLens", new Vector3(0, 4.2f, 27.6f), Vector3.one * 0.3f, ProceduralMaterials.Emissive(Color.red, 6f)).GetComponent<Renderer>();
            SpotLight(root, new Vector3(0, 5f, 26f), new Vector3(60f, 180f, 0f), new Color(1f, 0.85f, 0.65f), 6f, 18f, 70f);
            Prim(PrimitiveType.Cylinder, root, "Antenna", new Vector3(-6f, 6f, 40f), new Vector3(0.12f, 2.5f, 0.12f), metal);
            w.ZoneBounds[ZoneId.Airlock] = new Bounds(new Vector3(0, 1.6f, 30f), new Vector3(3.9f, 3.2f, 3.6f));
            w.ZoneBounds[ZoneId.Bunker] = new Bounds(new Vector3(cx, BunkerH / 2, cz), new Vector3(lx, BunkerH, lz));
            w.AirlockOutside = new Vector3(0, 0, 25.5f); w.AirlockChamber = new Vector3(0, 0, 30f); w.AirlockInside = new Vector3(0, 0, 34.5f);
            w.BunkerCenter = new Vector3(0, 0, 40f);
            w.Inside[ZoneId.Bunker] = w.BunkerCenter; w.Inside[ZoneId.Airlock] = w.AirlockChamber;
            w.PlantPos = new Vector3(-6f, 0, 45f); w.OrbPos = new Vector3(6f, 1.1f, 46.5f); w.MonitorPos = new Vector3(-8.4f, 1.5f, 38f);
            w.GeneratorPos = new Vector3(6.5f, 0, 34.5f); w.TankPos = new Vector3(-7.5f, 0, 47f); w.PumpWreckPos = new Vector3(-3f, 0, 47f);
            w.BenchPos[ZoneId.Bunker] = new Vector3(2.5f, 0, 47.2f);
        }

        static Door MakeDoor(Transform parent, string name, Vector3 pos, Vector3 size, Vector3 openOffset, ZoneId a, ZoneId b)
        {
            var frame = new GameObject(name).transform;
            frame.SetParent(parent, false);
            frame.localPosition = pos;
            var panel = Box(frame, "Panel", Vector3.zero, size, ProceduralMaterials.Get("darkmetal"));
            var prb = panel.AddComponent<Rigidbody>(); prb.isKinematic = true; prb.useGravity = false;   // a moving collider must be kinematic or physics rebuilds the static tree every frame
            Box(panel.transform, "Stripe", new Vector3(0, 0.3f, -0.6f), new Vector3(0.9f, 0.05f, 0.2f), ProceduralMaterials.Emissive(GameConfig.Amber, 2f), false);
            var d = frame.gameObject.AddComponent<Door>();
            d.Panel = panel.transform; d.ClosedLocal = Vector3.zero; d.OpenLocal = openOffset; d.A = a; d.B = b;
            return d;
        }

        static void BuildBluff(WorldRefs w)
        {
            // The Wet bluff: a rock massif east of the bunker; its interior is the diggable grid (DiggingAndStabilitySystem).
            var t = new GameObject("WetBluff").transform; t.SetParent(root);
            var rock = ProceduralMaterials.Get("rock");
            w.MineOrigin = new Vector3(BunkerMaxX + 0.4f, 0f, 33.5f);
            float mx = w.MineOrigin.x, w2 = 12 * GameConfig.CellSize, d2 = 10 * GameConfig.CellSize, h = GameConfig.CellHeight;
            Box(t, "BluffFloor", new Vector3(mx + w2 / 2, -0.15f, 33.5f + d2 / 2), new Vector3(w2, 0.3f, d2), ProceduralMaterials.Get("wetsoil"));
            Box(t, "BluffRoof", new Vector3(mx + w2 / 2, h + 0.3f, 33.5f + d2 / 2), new Vector3(w2 + 1f, 0.6f, d2 + 1f), ProceduralMaterials.Get("soil"));
            Box(t, "BluffE", new Vector3(mx + w2 + 0.5f, h / 2, 33.5f + d2 / 2), new Vector3(1f, h + 0.6f, d2 + 2f), rock);
            Box(t, "BluffS", new Vector3(mx + w2 / 2, h / 2, 33f), new Vector3(w2 + 1f, h + 0.6f, 1f), rock);
            Box(t, "BluffN", new Vector3(mx + w2 / 2, h / 2, 33.5f + d2 + 0.5f), new Vector3(w2 + 1f, h + 0.6f, 1f), rock);
            var rnd = new System.Random(7);
            for (int i = 0; i < 18; i++)
            {
                float x = mx + (float)rnd.NextDouble() * w2, z = 33.5f + (float)rnd.NextDouble() * d2, s = 2f + (float)rnd.NextDouble() * 4f;
                Prim(PrimitiveType.Sphere, t, "BluffLump", new Vector3(x, h + 0.4f + s * 0.2f, z), new Vector3(s * 1.4f, s * 0.8f, s * 1.2f), rock, true);
            }
            w.ZoneBounds[ZoneId.Mine] = new Bounds(new Vector3(mx + w2 / 2, h / 2, 33.5f + d2 / 2), new Vector3(w2, h, d2));
            w.Inside[ZoneId.Mine] = new Vector3(mx + 2.2f, 0, 40.25f);
            var hatch = MakeDoor(root, "MineHatch", new Vector3(BunkerMaxX + 0.2f, 1.3f, 40.3f), new Vector3(0.25f, 2.6f, 1.4f), new Vector3(0, 2.4f, 0), ZoneId.Bunker, ZoneId.Mine);
            hatch.Label = "Dig hatch";
            w.Hatches[ZoneId.Mine] = hatch;
            w.HatchOutside[ZoneId.Mine] = new Vector3(BunkerMaxX - 1f, 0, 40.3f);
        }

        static void BuildArk(WorldRefs w, ZoneId id, Vector3 c, Vector3 size, Color accent, string sign)
        {
            var t = new GameObject(id.ToString()).transform; t.SetParent(root);
            var conc = ProceduralMaterials.Get("concrete"); var hull = ProceduralMaterials.Get("hull");
            float minZ = c.z - size.z / 2, maxZ = c.z + size.z / 2, minX = c.x - size.x / 2, maxX = c.x + size.x / 2;
            Box(t, "Floor", new Vector3(c.x, -0.15f, c.z), new Vector3(size.x, 0.3f, size.z), ProceduralMaterials.Get("darkmetal"));
            Box(t, "Roof", new Vector3(c.x, size.y + 0.35f, c.z), new Vector3(size.x + 1.4f, 0.7f, size.z + 1.4f), conc);
            Box(t, "WallW", new Vector3(minX - 0.2f, size.y / 2, c.z), new Vector3(0.4f, size.y, size.z), hull);
            Box(t, "WallN", new Vector3(c.x, size.y / 2, maxZ + 0.2f), new Vector3(size.x + 0.8f, size.y, 0.4f), hull);
            if (id != ZoneId.Ark01) Box(t, "WallE", new Vector3(maxX + 0.2f, size.y / 2, c.z), new Vector3(0.4f, size.y, size.z), hull);
            else
            {   // ARK-01 east wall: upper band only; the lower band is hull panels owned by the drift dig grid (breachable)
                Box(t, "WallE_Upper", new Vector3(maxX + 0.2f, (GameConfig.CellHeight + size.y) / 2, c.z), new Vector3(0.4f, size.y - GameConfig.CellHeight, size.z), hull);
                w.DriftOrigin = new Vector3(maxX, 0f, minZ);
            }
            float half = (size.x - 2.4f) / 2;
            Box(t, "WallS_W", new Vector3(minX + half / 2, size.y / 2, minZ - 0.2f), new Vector3(half, size.y, 0.4f), hull);
            Box(t, "WallS_E", new Vector3(maxX - half / 2, size.y / 2, minZ - 0.2f), new Vector3(half, size.y, 0.4f), hull);
            Box(t, "WallS_Top", new Vector3(c.x, (2.6f + size.y) / 2, minZ - 0.2f), new Vector3(2.4f, size.y - 2.6f, 0.4f), hull);
            var hatch = MakeDoor(t, "Hatch", new Vector3(c.x, 1.3f, minZ - 0.2f), new Vector3(2.4f, 2.6f, 0.3f), new Vector3(0, 2.4f, 0), ZoneId.Surface, id);
            hatch.Label = id.ToString().ToUpper() + " hatch";
            w.Hatches[id] = hatch;
            w.HatchOutside[id] = new Vector3(c.x, 0, minZ - 2.5f);
            w.Inside[id] = new Vector3(c.x, 0, c.z);
            w.ZoneBounds[id] = new Bounds(new Vector3(c.x, size.y / 2, c.z), new Vector3(size.x, size.y, size.z));
            w.BenchPos[id] = new Vector3(c.x + size.x / 2 - 2f, 0, maxZ - 1.5f);
            Box(t, "Sign", new Vector3(c.x, size.y - 0.6f, minZ - 0.45f), new Vector3(size.x * 0.6f, 0.5f, 0.05f), ProceduralMaterials.Emissive(accent, 2.5f), false);
            for (int i = 0; i < 2; i++)
            {
                Box(t, "Strip", new Vector3(c.x, size.y - 0.05f, c.z - size.z / 4 + i * size.z / 2), new Vector3(size.x * 0.7f, 0.06f, 0.2f), ProceduralMaterials.Emissive(accent, 2.5f), false);
                PointLight(t, new Vector3(c.x, size.y - 0.8f, c.z - size.z / 4 + i * size.z / 2), accent, 2.2f, 13f, i == 0);
            }
            SpotLight(t, new Vector3(c.x, size.y + 0.5f, minZ - 1.5f), new Vector3(70f, 0f, 0f), accent, 5f, 14f, 60f);
            w.CachePositions.Add(new Vector3(minX + 1.5f, 0.3f, maxZ - 1.5f));
            w.ScanSpots[id.ToString()] = new Vector3(minX + 2.5f, 0, c.z);
            w.FeralSpawns.Add(new Vector3(c.x + 14f, 0, minZ - 10f));
            if (id == ZoneId.Ark03)
            {
                w.TurbinePos = new Vector3(c.x - 4f, 0, c.z + 2f);
                Box(t, "Chevrons", new Vector3(c.x, 0.02f, c.z), new Vector3(size.x - 2f, 0.04f, 1f), ProceduralMaterials.Get("hazard"), false);
            }
        }

        static void BuildLandfill(WorldRefs w)
        {
            var t = new GameObject("NorthfieldLandfillCell4").transform; t.SetParent(root);
            w.LandfillPos = new Vector3(100f, GroundHeight(100f, 278f), 278f);
            var sign = new Vector3(92f, GroundHeight(92f, 262f), 262f);
            Prim(PrimitiveType.Cube, t, "HazardSign", sign + new Vector3(0, 1.6f, 0), new Vector3(2.4f, 1.4f, 0.1f), ProceduralMaterials.Get("hazard"), true);
            Prim(PrimitiveType.Cylinder, t, "SignPost", sign + new Vector3(0, 0.8f, 0.06f), new Vector3(0.1f, 0.8f, 0.1f), ProceduralMaterials.Get("metal"));
            var pond = new Vector3(116f, GroundHeight(116f, 270f) + 0.05f, 270f);
            Prim(PrimitiveType.Cylinder, t, "LeachatePond", pond, new Vector3(9f, 0.05f, 7f), ProceduralMaterials.Liquid(new Color(0.25f, 0.22f, 0.08f), 0.85f, 0.95f));
            w.WellheadSockets = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float x = 94f + i * 6f, z = 276f + (i % 2) * 4f;
                w.WellheadSockets[i] = new Vector3(x, GroundHeight(x, z), z);
                Particles(t, w.WellheadSockets[i] + Vector3.up * 0.2f, new Color(0.6f, 0.62f, 0.5f, 0.25f), 5f, 4f, 0.5f, 1.4f, -0.02f, 0.3f);
            }
            w.FlarePos = new Vector3(110f, GroundHeight(110f, 284f), 284f);
            w.ScanSpots["Vent"] = w.WellheadSockets[0];
            w.ZoneBounds.Remove(ZoneId.Surface);
        }

        static void BuildLanesAndPylons(WorldRefs w)
        {
            var t = new GameObject("Lanes").transform; t.SetParent(root);
            var post = ProceduralMaterials.Get("metal");
            var lamp = ProceduralMaterials.Emissive(GameConfig.Amber, 4f);
            AddLane(w, ZoneId.Ark01, new[] { w.AirlockOutside, new Vector3(-20f, 0, 40f), new Vector3(-45f, 0, 65f), w.HatchOutside[ZoneId.Ark01] });
            AddLane(w, ZoneId.Ark02, new[] { w.AirlockOutside, new Vector3(-16f, 0, 30f), new Vector3(-12f, 0, 90f), new Vector3(10f, 0, 125f), w.HatchOutside[ZoneId.Ark02] });
            AddLane(w, ZoneId.Ark03, new[] { w.AirlockOutside, new Vector3(-16f, 0, 30f), new Vector3(-12f, 0, 90f), new Vector3(40f, 0, 165f), new Vector3(85f, 0, 185f), w.HatchOutside[ZoneId.Ark03] });
            int k = 0;
            foreach (var lane in w.Lanes.Values)
                for (int i = 0; i < lane.Count - 1; i++)
                {
                    float len = Vector3.Distance(lane[i], lane[i + 1]);
                    for (float d = 6f; d < len; d += 14f)
                    {
                        var p = Vector3.Lerp(lane[i], lane[i + 1], d / len) + new Vector3(1.6f, 0, 0);
                        p.y = GroundHeight(p.x, p.z);
                        Prim(PrimitiveType.Cylinder, t, "LanePost", p + Vector3.up * 0.6f, new Vector3(0.12f, 0.6f, 0.12f), post, true);
                        Prim(PrimitiveType.Sphere, t, "LaneLamp", p + Vector3.up * 1.25f, Vector3.one * 0.16f, lamp);
                        if (k++ % 4 == 0) PointLight(t, p + Vector3.up * 1.4f, GameConfig.Amber, 1.2f, 7f);
                    }
                }
            // seven-mast pylon line from ARK-03 home to the bunker
            w.Pylons = new Vector3[GameConfig.PylonCount];
            Vector3 a = w.HatchOutside[ZoneId.Ark03] + new Vector3(6f, 0, 0), b = new Vector3(6f, 0, 26f);
            for (int i = 0; i < w.Pylons.Length; i++)
            {
                var p = Vector3.Lerp(a, b, (i + 1f) / (w.Pylons.Length + 1f)) + new Vector3(8f, 0, 0);
                p.y = GroundHeight(p.x, p.z);
                w.Pylons[i] = p;
            }
        }

        static void AddLane(WorldRefs w, ZoneId id, Vector3[] pts)
        {
            var list = new List<Vector3>();
            foreach (var p in pts) list.Add(new Vector3(p.x, GroundHeight(p.x, p.z), p.z));
            w.Lanes[id] = list;
        }
    }
}
