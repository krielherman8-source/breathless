using System;
using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>One mesh that grows: tier add-ons are child parts enabled at their tier (never a swapped model).</summary>
    public class BuiltObject : MonoBehaviour
    {
        public string Uid;
        public string Id;
        public int Tier = 1;
        public readonly List<GameObject>[] AddOns = { new List<GameObject>(), new List<GameObject>(), new List<GameObject>(), new List<GameObject>(), new List<GameObject>() };
        public Action<BuiltObject> TierChanged;

        public void SetTier(int t)
        {
            Tier = Mathf.Clamp(t, 1, 5);
            for (int i = 0; i < 5; i++) foreach (var g in AddOns[i]) g.SetActive(i < Tier);
            if (TierChanged != null) TierChanged(this);
        }
    }

    public class Blueprint
    {
        public string Id, Name;
        public int MaxTier = 5;
        public int[] Cost = { 4, 3, 4, 5, 6 };     // T1 cost, then each upgrade
        public ZoneId[] Zones;                     // where it may be placed (null = anywhere)
        public bool Placeable = true;
        public Action<BuiltObject> Model;          // base mesh + add-ons per tier
        public Action<BuiltObject> OnSpawn;
    }

    public class Recipe
    {
        public string Id, Name;
        public int Scrap, Ore, BenchTier = 1;
        public float Seconds;
        public string Unlock;   // blueprint id that must be scanned (null = always)
        public Action Give;
    }

    /// <summary>
    /// Scan once to unlock a blueprint permanently; T1-T5 dropdown per object (locked tiers greyed);
    /// cyan/red hologram placement; upgrade in place with [G] (the hologram shows the next add-on);
    /// bench crafting queue of 4 with a job board that crew labour pays into; salvage caches.
    /// </summary>
    public class BuildingSystem : MonoBehaviour, ISaveable
    {
        public readonly Dictionary<string, Blueprint> Blueprints = new Dictionary<string, Blueprint>();
        public readonly List<Blueprint> Placeables = new List<Blueprint>();
        public readonly List<Recipe> Recipes = new List<Recipe>();
        public readonly List<BuiltObject> Built = new List<BuiltObject>();
        public bool BuildMode;
        public int Selected;
        public int SelectedTier = 1;
        public float Rotation;
        public bool GhostValid;
        public string GhostReason = "";
        public BuiltObject Bench;
        public class Job { public Recipe R; public float Progress; public int Paid; }
        public readonly List<Job> Queue = new List<Job>();
        public float LabourRate;     // scrap per second from crew
        public int Labourers;
        GameObject ghost;
        int ghostKey = -1;
        Renderer[] ghostRenderers;
        int ghostShown = -1;
        float logicAcc;
        readonly string[] needStr = new string[256];
        readonly string[] lockedStr = new string[6];
        readonly string[] placeStr = new string[7];
        float labourAcc;
        readonly Dictionary<int, int> cacheStrips = new Dictionary<int, int>();

        public void Init()
        {
            Game.Saveables.Add(this);
            Define();
            var w = Game.World;
            Bench = Spawn("workbench", 1, w.BenchPos[ZoneId.Bunker], 180f, "bench");
            var gen = Spawn("generator", 1, w.GeneratorPos, 0f, "generator");
            Game.Power.RegisterGenerator(gen);
            Game.State.unlocked.Add("workbench"); Game.State.unlocked.Add("shoring_prop"); Game.State.unlocked.Add("wall_patch"); Game.State.unlocked.Add("filter");
            // scan targets (wrecks / finds) that unlock blueprints
            ScanTarget("gas_pump", "Broken gas pump", w.PumpWreckPos);
            ScanTarget("snare_cage", "Collar crate (survivor kit)", w.ScanSpots["Ark01"]);
            ScanTarget("o2_regulator", "O2 regulator", w.ScanSpots["Ark01"] + new Vector3(0, 0, 2.5f));
            ScanTarget("control_chip", "Control chip", w.ScanSpots["Ark02"]);
            ScanTarget("sump_pump", "Sump pump", w.ScanSpots["Ark02"] + new Vector3(0, 0, 2.5f));
            ScanTarget("wellhead", "Landfill vent", w.ScanSpots["Vent"] + new Vector3(1.5f, 0, 0));
            ScanTarget("bench_t2", "Vice", w.ScanSpots["Ark01"] + new Vector3(0, 0, -2.5f));
            ScanTarget("bench_t3", "Bench drill", w.ScanSpots["Ark02"] + new Vector3(0, 0, -2.5f));
            ScanTarget("bench_t4", "Turntable", w.ScanSpots["Ark03"]);
            ScanTarget("bench_t5", "Lathe", w.ScanSpots["Ark03"] + new Vector3(0, 0, 2.5f));
            ScanTarget("generator_t3", "Generator manifold", w.ScanSpots["Ark03"] + new Vector3(0, 0, -2.5f));
            for (int i = 0; i < w.CachePositions.Count; i++) MakeCache(i, w.CachePositions[i]);
        }

        // ---------------- definitions ----------------
        void Define()
        {
            var metal = ProceduralMaterials.Get("metal"); var dark = ProceduralMaterials.Get("darkmetal"); var haz = ProceduralMaterials.Get("hazard");
            var cyan = ProceduralMaterials.Emissive(GameConfig.Cyan, 2.5f);
            Add(new Blueprint { Id = "workbench", Name = "Workbench", Placeable = false, Cost = new[] { 0, 4, 6, 9, 12 }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.9f, 0), new Vector3(2.2f, 0.1f, 1f), metal, true);
                for (int i = 0; i < 4; i++) Part(b, 0, PrimitiveType.Cube, new Vector3(i < 2 ? -1f : 1f, 0.45f, i % 2 == 0 ? -0.4f : 0.4f), new Vector3(0.08f, 0.9f, 0.08f), dark);
                Part(b, 0, PrimitiveType.Cube, new Vector3(-0.6f, 0.97f, 0.1f), new Vector3(0.25f, 0.04f, 0.06f), dark);          // pliers
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(-0.2f, 0.97f, 0.2f), new Vector3(0.04f, 0.15f, 0.04f), dark, false, new Vector3(0, 0, 90f)); // hammer
                Part(b, 1, PrimitiveType.Cube, new Vector3(0.85f, 1.05f, -0.3f), new Vector3(0.3f, 0.2f, 0.25f), haz);             // T2 vice
                Part(b, 2, PrimitiveType.Cylinder, new Vector3(0.4f, 1.3f, 0.3f), new Vector3(0.12f, 0.4f, 0.12f), metal);          // T3 bench drill
                Part(b, 3, PrimitiveType.Cylinder, new Vector3(-0.5f, 0.97f, -0.25f), new Vector3(0.5f, 0.03f, 0.5f), dark);        // T4 turntable
                Part(b, 4, PrimitiveType.Cylinder, new Vector3(0f, 1.05f, -0.35f), new Vector3(0.18f, 0.5f, 0.18f), metal, false, new Vector3(0, 0, 90f)); // T5 lathe
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 1.5f, 0.48f), new Vector3(0.8f, 0.45f, 0.04f), cyan);                // job board screen
            }});
            Add(new Blueprint { Id = "generator", Name = "Generator", Placeable = false, Cost = new[] { 0, 5, 8, 8, 10 }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.6f, 0), new Vector3(1.6f, 1.2f, 1f), dark, true);
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0.6f, 1.5f, 0), new Vector3(0.18f, 0.4f, 0.18f), metal);
                Part(b, 1, PrimitiveType.Cylinder, new Vector3(-0.9f, 0.6f, 0), new Vector3(0.3f, 0.3f, 0.3f), haz, false, new Vector3(0, 0, 90f));  // T2 burner kit
                Part(b, 2, PrimitiveType.Cube, new Vector3(0, 1.3f, -0.45f), new Vector3(1.4f, 0.25f, 0.2f), metal);                              // T3 manifold
                Part(b, 3, PrimitiveType.Cube, new Vector3(0, 0.6f, 0.55f), new Vector3(1.5f, 1f, 0.06f), metal);                                 // T4 heat shroud
                Part(b, 4, PrimitiveType.Cylinder, new Vector3(-0.5f, 1.6f, 0), new Vector3(0.15f, 0.5f, 0.15f), metal);                          // T5 twin exhaust
            }});
            Add(new Blueprint { Id = "gas_pump", Name = "Gas pump (scrubber)", Zones = new[] { ZoneId.Bunker }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 0.55f, 0), new Vector3(0.9f, 0.55f, 0.9f), metal, true);          // cone body
                Part(b, 0, PrimitiveType.Sphere, new Vector3(0, 1.1f, 0), new Vector3(0.5f, 0.35f, 0.5f), dark);
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.8f, 0.46f), new Vector3(0.35f, 0.22f, 0.04f), cyan);                // monitor
                Part(b, 0, PrimitiveType.Cube, new Vector3(0.46f, 0.5f, 0), new Vector3(0.04f, 0.3f, 0.25f), haz);                  // filter hatch
                Part(b, 1, PrimitiveType.Cylinder, new Vector3(-0.45f, 0.95f, 0), new Vector3(0.14f, 0.18f, 0.14f), metal, false, new Vector3(0, 0, 90f)); // T2 extra outlet
                Part(b, 2, PrimitiveType.Cylinder, new Vector3(0, 0.08f, 0), new Vector3(1.25f, 0.06f, 1.25f), dark);               // T3 bigger intake ring
                Part(b, 3, PrimitiveType.Cube, new Vector3(0, 0.55f, -0.48f), new Vector3(0.25f, 0.25f, 0.08f), cyan);               // T4 control link
                Part(b, 4, PrimitiveType.Cylinder, new Vector3(0.45f, 0.95f, 0), new Vector3(0.14f, 0.18f, 0.14f), metal, false, new Vector3(0, 0, 90f)); // T5 more outlets
            }, OnSpawn = b => { Game.Power.SetConsumer(b.Uid, GameConfig.PumpWatts, 3); Game.Pipes.RegisterPump(b); } });
            Add(new Blueprint { Id = "o2_planter", Name = "O2 planter", Cost = new[] { 6, 3, 4, 5, 6 }, Zones = new[] { ZoneId.Bunker, ZoneId.Ark01, ZoneId.Ark02, ZoneId.Ark03 }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.3f, 0), new Vector3(1.2f, 0.6f, 0.8f), metal, true);
                Part(b, 0, PrimitiveType.Sphere, new Vector3(0, 0.85f, 0), new Vector3(0.9f, 0.5f, 0.6f), ProceduralMaterials.Get("plant"));
                Part(b, 1, PrimitiveType.Cube, new Vector3(0, 1.6f, 0), new Vector3(1.0f, 0.05f, 0.2f), ProceduralMaterials.Emissive(new Color(1f, 0.4f, 0.9f), 2f)); // grow lamp
                Part(b, 2, PrimitiveType.Cylinder, new Vector3(0.55f, 0.7f, 0), new Vector3(0.05f, 0.4f, 0.05f), metal);   // drip line
            }, OnSpawn = b => Game.Atmos.Planters++ });
            Add(new Blueprint { Id = "o2_regulator", Name = "O2 regulator", Cost = new[] { 5, 3, 3, 4, 5 }, Zones = new[] { ZoneId.Bunker }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 0.7f, 0), new Vector3(0.35f, 0.7f, 0.35f), metal, true);
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 1.3f, 0.2f), new Vector3(0.3f, 0.02f, 0.3f), cyan, false, new Vector3(90f, 0, 0)); // gauge
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0.3f, 1f, 0), new Vector3(0.3f, 0.02f, 0.3f), haz, false, new Vector3(0, 0, 90f));   // handwheel
            }, OnSpawn = b =>
            {
                Game.Atmos.Regulators++;
                var it = b.GetComponentInChildren<Interactable>();
                it.PromptFn = () => "O2 regulator: vents above " + GameConfig.RegulatorSetpoints[Game.Atmos.RegulatorSetpoint] + "%  [E] change setpoint";
                it.OnUse = () => Game.Atmos.RegulatorSetpoint = (Game.Atmos.RegulatorSetpoint + 1) % 3;
            } });
            Add(new Blueprint { Id = "snare_cage", Name = "Snare cage", MaxTier = 2, Cost = new[] { 5, 3 }, Zones = new[] { ZoneId.Surface, ZoneId.Ark01, ZoneId.Ark02, ZoneId.Ark03 }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.05f, 0), new Vector3(1.8f, 0.1f, 1.8f), dark, true);
                for (int i = 0; i < 4; i++) Part(b, 0, PrimitiveType.Cylinder, new Vector3(i < 2 ? -0.85f : 0.85f, 1f, i % 2 == 0 ? -0.85f : 0.85f), new Vector3(0.06f, 1f, 0.06f), metal);
                Part(b, 0, PrimitiveType.Sphere, new Vector3(0, 0.25f, 0), Vector3.one * 0.25f, ProceduralMaterials.Tinted("skin", new Color(0.8f, 0.3f, 0.25f)));  // bait
                Part(b, 1, PrimitiveType.Cube, new Vector3(0, 2f, 0), new Vector3(1.8f, 0.08f, 1.8f), haz);   // T2 reinforced roof
            }, OnSpawn = b => Game.Crew.RegisterCage(b) });
            Add(new Blueprint { Id = "collar_dock", Name = "Collar dock", Cost = new[] { 6, 3, 4, 4, 5 }, Zones = new[] { ZoneId.Bunker, ZoneId.Ark01, ZoneId.Ark02, ZoneId.Ark03 }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.6f, 0), new Vector3(0.6f, 1.2f, 0.4f), dark, true);
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 1.0f, 0.22f), new Vector3(0.35f, 0.03f, 0.35f), cyan, false, new Vector3(90f, 0, 0));
            }, OnSpawn = b => Game.Crew.RegisterDock(b) });
            Add(new Blueprint { Id = "shoring_prop", Name = "Shoring prop", MaxTier = 2, Cost = new[] { GameConfig.PropCost, GameConfig.PropUpgradeCost }, Zones = new[] { ZoneId.Mine }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 1.6f, 0), new Vector3(0.22f, 3.2f, 0.22f), ProceduralMaterials.Tinted("cloth", new Color(0.8f, 0.6f, 0.4f)), true);
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 3.1f, 0), new Vector3(0.7f, 0.15f, 0.3f), metal);
                Part(b, 1, PrimitiveType.Cube, new Vector3(0, 3.05f, 0), new Vector3(2.8f, 0.22f, 0.3f), metal);                       // T2 header beam
                Part(b, 1, PrimitiveType.Cube, new Vector3(0.5f, 2.6f, 0), new Vector3(0.1f, 1.2f, 0.1f), metal, false, new Vector3(0, 0, 40f));   // braces
                Part(b, 1, PrimitiveType.Cube, new Vector3(-0.5f, 2.6f, 0), new Vector3(0.1f, 1.2f, 0.1f), metal, false, new Vector3(0, 0, -40f));
            }, OnSpawn = b => Game.Dig.RegisterProp(b) });
            Add(new Blueprint { Id = "sump_pump", Name = "Sump pump", Cost = new[] { 5, 3, 4, 5, 6 }, Zones = new[] { ZoneId.Mine }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 0.4f, 0), new Vector3(0.7f, 0.4f, 0.7f), haz, true);
                Part(b, 0, PrimitiveType.Cube, new Vector3(0, 0.9f, 0), new Vector3(0.4f, 0.2f, 0.4f), dark);
            }, OnSpawn = b => { Game.Power.SetConsumer("sump", GameConfig.SumpBaseWatts + GameConfig.SumpPumpWatts, 2); Game.Pipes.RegisterSump(b); } });
            Add(new Blueprint { Id = "wellhead", Name = "Landfill wellhead", MaxTier = 3, Cost = new[] { 6, 5, 7 }, Zones = new[] { ZoneId.Surface }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 0.6f, 0), new Vector3(0.4f, 0.6f, 0.4f), metal, true);
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 1.25f, 0), new Vector3(0.6f, 0.05f, 0.6f), haz);
                Part(b, 1, PrimitiveType.Cube, new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0.5f), dark);                       // T2 blower
                Part(b, 2, PrimitiveType.Cylinder, new Vector3(0, 0.1f, 1.2f), new Vector3(0.12f, 1.2f, 0.12f), metal, false, new Vector3(90f, 0, 0)); // T3 laterals
                Part(b, 2, PrimitiveType.Cylinder, new Vector3(0, 0.1f, -1.2f), new Vector3(0.12f, 1.2f, 0.12f), metal, false, new Vector3(90f, 0, 0));
            }, OnSpawn = b => Game.Power.RegisterWellhead(b) });
            Add(new Blueprint { Id = "flare_stack", Name = "Flare stack", MaxTier = 1, Cost = new[] { 4 }, Zones = new[] { ZoneId.Surface }, Model = b =>
            {
                Part(b, 0, PrimitiveType.Cylinder, new Vector3(0, 3f, 0), new Vector3(0.3f, 3f, 0.3f), metal, true);
                Part(b, 0, PrimitiveType.Sphere, new Vector3(0, 6.2f, 0), Vector3.one * 0.5f, ProceduralMaterials.Emissive(new Color(1f, 0.5f, 0.1f), 6f));
            }, OnSpawn = b => Game.Power.RegisterFlare(b) });
            Game.State.unlocked.Add("flare_stack_req_wellhead");
            Recipes.Add(new Recipe { Id = "collar", Name = "Mood-dampener collar", Scrap = 6, Seconds = 20f, Unlock = "snare_cage", Give = () => Game.State.collars++ });
            Recipes.Add(new Recipe { Id = "wall_patch", Name = "Wall patch", Scrap = GameConfig.WallPatchCost, Seconds = 8f, Give = () => Game.State.wallPatches++ });
            Recipes.Add(new Recipe { Id = "hose_reel", Name = "Hose reel (25 m)", Scrap = 3, Seconds = 10f, Unlock = "sump_pump", Give = () => Game.State.hoseReels++ });
            Recipes.Add(new Recipe { Id = "control_chip", Name = "Control chip", Scrap = 4, Seconds = 15f, BenchTier = 2, Unlock = "control_chip", Give = () => Game.State.controlChips++ });
            Recipes.Add(new Recipe { Id = "filter", Name = "Filter cartridge", Scrap = 1, Seconds = 6f, Give = () => Game.State.filters++ });
            Recipes.Add(new Recipe { Id = "briquettes", Name = "Press briquettes (2 ore -> 3)", Ore = 2, Seconds = 5f, Give = () => Game.State.briquettes += 3 });
            Recipes.Add(new Recipe { Id = "seedling", Name = "Plant seedling", Scrap = 3, Seconds = 12f, Unlock = "o2_planter", Give = () => { Game.Atmos.PlantHealth = 1f; } });
        }

        void Add(Blueprint b) { Blueprints[b.Id] = b; if (b.Placeable) Placeables.Add(b); }

        static GameObject Part(BuiltObject b, int tier, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, bool collider = false, Vector3? euler = null)
        {
            var g = BreathlessWorldBuilder.Prim(t, b.transform, "T" + (tier + 1) + "_part", pos, scale, m, collider, euler);
            b.AddOns[tier].Add(g);
            return g;
        }

        /// <summary>Highest tier you can make right now: blueprint max, bench tier cap, and tier scans.</summary>
        public int UnlockedTier(Blueprint b)
        {
            if (b.Id == "workbench") { int t = 1; for (int i = 2; i <= 5; i++) if (Game.State.unlocked.Contains("bench_t" + i)) t = i; else break; return t; }
            if (b.Id == "generator") return Game.State.unlocked.Contains("generator_t3") ? 5 : 2;
            if (!Game.State.unlocked.Contains(b.Id)) return 0;
            return Mathf.Min(b.MaxTier, Bench != null ? Bench.Tier : 1);
        }

        public int CostUpTo(Blueprint b, int tier) { int c = 0; for (int i = 0; i < tier && i < b.Cost.Length; i++) c += b.Cost[i]; return c; }

        public BuiltObject Spawn(string id, int tier, Vector3 pos, float yaw, string uid = null)
        {
            var bp = Blueprints[id];
            var go = new GameObject(bp.Name);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var b = go.AddComponent<BuiltObject>();
            b.Id = id; b.Uid = uid ?? Game.NewUid();
            bp.Model(b);
            foreach (var rr in go.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;   // machines keep full shadows
            var col = go.GetComponentInChildren<Collider>();
            var it = (col != null ? col.gameObject : go).AddComponent<Interactable>();
            it.Prompt = bp.Name + " T" + tier;
            it.AltPromptFn = () =>
            {
                if (b.Tier >= bp.MaxTier) return null;
                if (UnlockedTier(bp) <= b.Tier) return "T" + (b.Tier + 1) + " locked (scan finds / upgrade the bench)";
                return "[G] bolt on T" + (b.Tier + 1) + " (" + bp.Cost[b.Tier] + " scrap)";
            };
            it.AltHoldSeconds = 1.5f;
            it.OnAlt = () => { if (b.Tier < bp.MaxTier && UnlockedTier(bp) > b.Tier && Game.Spend(bp.Cost[b.Tier])) { b.SetTier(b.Tier + 1); Game.Audio.PlayAt("bolt", b.transform.position, 0.8f); } };
            b.SetTier(tier);
            Built.Add(b);
            if (id == "workbench") SetupBench(b, it);
            if (bp.OnSpawn != null) bp.OnSpawn(b);
            return b;
        }

        void SetupBench(BuiltObject b, Interactable it)
        {
            it.PromptFn = () => "Workbench T" + b.Tier + "  queue " + Queue.Count + "/" + GameConfig.CraftQueueSize + "  labour " + Labourers + " (" + (LabourRate * 60f).ToString("0.0") + " scrap/min)  [E] craft menu";
            it.OnUse = () => Game.Hud.OpenCraft();
        }

        void ScanTarget(string unlock, string name, Vector3 pos)
        {
            var g = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "Find_" + unlock, pos + new Vector3(0, 0.45f, 0), new Vector3(0.8f, 0.9f, 0.6f), ProceduralMaterials.Get("pod"), true, new Vector3(0, 25f, 8f));
            BreathlessWorldBuilder.PointLight(g.transform, new Vector3(0, 1.2f, 0), GameConfig.Cyan, 0.6f, 3f);
            var it = g.AddComponent<Interactable>();
            it.ScanId = unlock; it.ScanName = name;
            it.PromptFn = () => name + (Game.State.unlocked.Contains(unlock) ? " (scanned)" : "  hold [F] to scan");
        }

        public void Scan(Interactable target, Vector3 point)
        {
            if (target == null || string.IsNullOrEmpty(target.ScanId)) { Game.Dig.XRayScan(point); return; }
            if (Game.State.unlocked.Add(target.ScanId))
            {
                Game.Toast("Blueprint unlocked: " + target.ScanName);
                Game.Audio.Play("chime", 0.7f);
                if (target.ScanId == "wellhead") Game.State.unlocked.Add("flare_stack");
                if (target.ScanId == "snare_cage") Game.State.unlocked.Add("collar_dock");
            }
            else Game.Toast(target.ScanName + ": already scanned");
        }

        void MakeCache(int index, Vector3 pos)
        {
            cacheStrips[index] = GameConfig.CacheStrips;
            var g = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "SalvageCache" + index, pos, new Vector3(0.9f, 0.6f, 0.6f), ProceduralMaterials.Get("hazard"), true);
            var it = g.AddComponent<Interactable>();
            it.ScanId = "cache" + index; it.ScanName = "Salvage cache";
            it.HoldSeconds = 1.2f;
            it.PromptFn = () => !Game.State.unlocked.Contains("cache" + index) ? "Salvage cache: hold [F] to scan first" : cacheStrips[index] > 0 ? "Strip cache (+" + GameConfig.CacheStripScrap + " scrap, " + cacheStrips[index] + " left)" : "Stripped";
            it.CanUse = () => Game.State.unlocked.Contains("cache" + index) && cacheStrips[index] > 0;
            it.OnUse = () => { cacheStrips[index]--; Game.State.scrap += GameConfig.CacheStripScrap; Game.Audio.Play("bolt", 0.6f); };
        }

        // ---------------- crafting queue ----------------
        public bool Enqueue(Recipe r)
        {
            if (Queue.Count >= GameConfig.CraftQueueSize) { Game.Toast("Queue full (4)"); return false; }
            if (r.Unlock != null && !Game.State.unlocked.Contains(r.Unlock)) { Game.Toast("Scan it first"); return false; }
            if (Bench.Tier < r.BenchTier) { Game.Toast("Needs a T" + r.BenchTier + " bench"); return false; }
            if (Game.State.ore < r.Ore) { Game.Toast("Need " + r.Ore + " ore"); return false; }
            Game.State.ore -= r.Ore;
            int pay = Mathf.Min(Game.State.scrap, r.Scrap);
            Game.State.scrap -= pay;
            Queue.Add(new Job { R = r, Paid = pay });
            return true;
        }

        public void Cancel(int i)
        {
            if (i < 0 || i >= Queue.Count) return;
            Game.State.scrap += Queue[i].Paid; Game.State.ore += Queue[i].R.Ore;
            Queue.RemoveAt(i);
        }

        public float Eta(Job j)
        {
            int owed = j.R.Scrap - j.Paid;
            float pay = owed > 0 ? (LabourRate > 0 ? owed / LabourRate : float.PositiveInfinity) : 0f;
            return pay + j.R.Seconds * (1f - j.Progress);
        }

        void Update()
        {
            if (!Game.SimRunning) return;
            logicAcc += Time.deltaTime;                  // labour and the craft queue: 10 Hz
            if (logicAcc >= GameConfig.LogicStep) { Tick(logicAcc); logicAcc = 0f; }
            UpdateBuildMode();
        }

        string NeedStr(int c) { if (c < 0 || c >= needStr.Length) return "Need " + c + " scrap"; return needStr[c] ?? (needStr[c] = "Need " + c + " scrap"); }
        string LockedStr(int t) { return lockedStr[t] ?? (lockedStr[t] = "T" + t + " locked"); }
        string PlaceStr(ZoneId z) { int i = (int)z; return placeStr[i] ?? (placeStr[i] = "Can't place in " + GameConfig.ZoneName(z)); }
        static bool ZoneAllowed(Blueprint bp, ZoneId z) { if (bp.Zones == null) return true; for (int i = 0; i < bp.Zones.Length; i++) if (bp.Zones[i] == z) return true; return false; }

        void Tick(float dt)
        {
            Labourers = Mathf.Min(Game.Crew.LabourersAt(ZoneId.Bunker), GameConfig.MaxLabourWorkers);
            int n = Labourers;
            LabourRate = n == 0 ? 0f : n / GameConfig.LabourSecondsPerScrap * (1f + GameConfig.LabourTierBonus * (Bench.Tier - 1)) * (1f + GameConfig.LabourExtraWorkerBonus * (n - 1)) * Game.Crew.LabourMul;
            labourAcc += LabourRate * dt;
            while (labourAcc >= 1f)
            {
                labourAcc -= 1f;
                if (Queue.Count > 0 && Queue[0].Paid < Queue[0].R.Scrap) Queue[0].Paid++; else Game.State.scrap++;
            }
            if (Queue.Count > 0)
            {
                var j = Queue[0];
                if (j.Paid >= j.R.Scrap)
                {
                    j.Progress += dt / j.R.Seconds;
                    if (j.Progress >= 1f) { j.R.Give(); Queue.RemoveAt(0); Game.Log("Bench: " + j.R.Name + " ready."); Game.Audio.Play("chime", 0.4f); }
                }
            }
        }

        // ---------------- build mode + holograms ----------------
        void UpdateBuildMode()
        {
            if (Input.GetKeyDown(KeyCode.B) && !Game.Hud.CursorNeeded) BuildMode = !BuildMode;
            if (!BuildMode || Placeables.Count == 0) { if (ghost != null) { Destroy(ghost); ghost = null; ghostKey = -1; } return; }
            float wheel = Input.GetAxis("Mouse ScrollWheel");
            if (wheel > 0.01f) Selected = (Selected + Placeables.Count - 1) % Placeables.Count;
            if (wheel < -0.01f) Selected = (Selected + 1) % Placeables.Count;
            for (int k = 0; k < 5; k++) if (Input.GetKeyDown(KeyCode.Alpha1 + k)) SelectedTier = k + 1;
            if (Input.GetKeyDown(KeyCode.R)) Rotation = (Rotation + 90f) % 360f;
            var bp = Placeables[Selected];
            SelectedTier = Mathf.Clamp(SelectedTier, 1, bp.MaxTier);
            int key = Selected * 8 + SelectedTier;
            if (key != ghostKey || ghost == null)
            {
                if (ghost != null) Destroy(ghost);
                var tmp = new GameObject("Ghost");
                var b = tmp.AddComponent<BuiltObject>(); b.Id = bp.Id; bp.Model(b); b.SetTier(SelectedTier);
                foreach (var c in tmp.GetComponentsInChildren<Collider>()) Destroy(c);
                tmp.AddComponent<HologramFx>();
                ghost = tmp; ghostKey = key;
                ghostRenderers = tmp.GetComponentsInChildren<Renderer>(); ghostShown = -1;
                foreach (var gr in ghostRenderers) gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // holograms never cast shadows
            }
            var p = Game.Player;
            bool hit = p.HasAimHit && p.AimHit.normal.y > 0.7f && p.AimHit.distance < 6f;
            Vector3 pos = hit ? p.AimHit.point : p.Cam.transform.position + p.Cam.transform.forward * 3f;
            pos.x = Mathf.Round(pos.x * 2f) / 2f; pos.z = Mathf.Round(pos.z * 2f) / 2f;
            ghost.transform.position = pos; ghost.transform.rotation = Quaternion.Euler(0, Rotation, 0);
            ZoneId zone = Game.World.ZoneAt(pos + Vector3.up);
            int unlocked = UnlockedTier(bp);
            int cost = CostUpTo(bp, SelectedTier);
            GhostReason = "";
            if (unlocked == 0) GhostReason = "Not scanned";
            else if (SelectedTier > unlocked) GhostReason = LockedStr(SelectedTier);
            else if (!hit) GhostReason = "Aim at a floor";
            else if (!ZoneAllowed(bp, zone)) GhostReason = PlaceStr(zone);
            else if (bp.Id == "wellhead" && NearestSocket(pos) > 2.5f) GhostReason = "Place on a landfill vent";
            else if (Game.State.scrap < cost) GhostReason = NeedStr(cost);
            else if (Physics.CheckBox(pos + Vector3.up * 1.1f, new Vector3(0.45f, 0.9f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) GhostReason = "Blocked";
            GhostValid = GhostReason == "";
            int shown = GhostValid ? 1 : 0;
            if (shown != ghostShown)
            {
                ghostShown = shown;
                var mat = ProceduralMaterials.Holo(GhostValid);
                for (int gi = 0; gi < ghostRenderers.Length; gi++) ghostRenderers[gi].sharedMaterial = mat;
            }
            if (GhostValid && Input.GetMouseButtonDown(0) && Game.Spend(cost))
            {
                Spawn(bp.Id, SelectedTier, pos, Rotation);
                Game.Audio.PlayAt("bolt", pos, 1f);
                Game.State.Once("built_" + bp.Id);
            }
        }

        float NearestSocket(Vector3 p)
        {
            float best = 999f;
            foreach (var s in Game.World.WellheadSockets) best = Mathf.Min(best, Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(s.x, 0, s.z)));
            return best;
        }

        public int Count(string id) { int c = 0; foreach (var b in Built) if (b != null && b.Id == id) c++; return c; }

        public void WriteSave(SaveData d)
        {
            foreach (var b in Built)
            {
                if (b == null) continue;
                var p = b.transform.position;
                d.built.Add(new BuiltSave { uid = b.Uid, id = b.Id, tier = b.Tier, px = p.x, py = p.y, pz = p.z, ry = b.transform.eulerAngles.y });
            }
            foreach (var j in Queue) d.craft.Add(new CraftJobSave { recipe = j.R.Id, progress = j.Progress, paid = j.Paid });
            foreach (var kv in cacheStrips) d.flags.Add("cachestrips" + kv.Key + "=" + kv.Value);
        }

        public void ReadSave(SaveData d)
        {
            foreach (var s in d.built)
            {
                var existing = Built.Find(b => b.Uid == s.uid);
                if (existing != null) { existing.SetTier(s.tier); continue; }
                if (Blueprints.ContainsKey(s.id)) Spawn(s.id, s.tier, new Vector3(s.px, s.py, s.pz), s.ry, s.uid);
            }
            foreach (var c in d.craft) { var r = Recipes.Find(x => x.Id == c.recipe); if (r != null) Queue.Add(new Job { R = r, Progress = c.progress, Paid = c.paid }); }
            foreach (var f in d.flags)
                if (f.StartsWith("cachestrips")) { var parts = f.Substring(11).Split('='); int i, v; if (parts.Length == 2 && int.TryParse(parts[0], out i) && int.TryParse(parts[1], out v)) cacheStrips[i] = v; }
        }
    }
}
