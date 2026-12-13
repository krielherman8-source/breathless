using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// The bunker grid: bench generator (200 W, briquettes; manifold raises it to 350 W; burner kit takes
    /// landfill CH4), the ARK-03 turbine feed over seven pylons, Northfield Landfill Cell 4 wellheads (T1-T3)
    /// and flare stack. Under a brownout, low-priority consumers go quietly OFFLINE.
    /// </summary>
    public class PowerAndLandfillSystem : MonoBehaviour, ISaveable
    {
        class Consumer { public string id; public float watts; public int priority; public bool on; }
        readonly Dictionary<string, Consumer> consumers = new Dictionary<string, Consumer>();
        public BuiltObject Generator;
        public float GeneratorJoules;       // fuel energy in the hopper
        public bool GeneratorRunning;
        public float LandfillLitres = GameConfig.LandfillFieldLitres;
        public readonly List<BuiltObject> Wellheads = new List<BuiltObject>();
        public BuiltObject Flare;
        public bool BearingsFreed, ChipSeated, ExportSleeved, TurbineRunning;
        public int[] PylonTiers = new int[GameConfig.PylonCount];
        public readonly bool[] PylonShorted = new bool[GameConfig.PylonCount];
        public float Supply, Demand, LandfillWatts, GeneratorWatts;
        public bool SparkSource { get; private set; }
        Spinner turbineSpinner;
        float acc;
        readonly List<Consumer> ordered = new List<Consumer>();
        bool dirty = true;
        static readonly System.Comparison<Consumer> ByPriority = (a, b) => b.priority.CompareTo(a.priority);
        readonly List<Light> pylonLamps = new List<Light>();

        public bool FeedLive
        {
            get
            {
                if (!TurbineRunning || !ExportSleeved) return false;
                for (int i = 0; i < PylonTiers.Length; i++) if (PylonTiers[i] < 3 || PylonShorted[i]) return false;
                return true;
            }
        }

        public void Init()
        {
            Game.Saveables.Add(this);
            for (int i = 0; i < PylonTiers.Length; i++) PylonTiers[i] = 1;
            BuildTurbine();
            BuildPylons();
        }

        public void SetConsumer(string id, float watts, int priority)
        {
            Consumer c;
            if (!consumers.TryGetValue(id, out c)) { c = new Consumer { id = id }; consumers[id] = c; dirty = true; }
            if (c.priority != priority) dirty = true;
            c.watts = watts; c.priority = priority;
        }

        public void RemoveConsumer(string id) { consumers.Remove(id); dirty = true; }

        List<Consumer> Ordered()
        {
            if (dirty)
            {
                ordered.Clear();
                foreach (var c in consumers.Values) ordered.Add(c);
                ordered.Sort(ByPriority);
                dirty = false;
            }
            return ordered;
        }

        public bool Powered(string id) { Consumer c; return consumers.TryGetValue(id, out c) && c.on; }

        public void RegisterGenerator(BuiltObject g)
        {
            Generator = g;
            var it = g.GetComponentInChildren<Interactable>();
            it.PromptFn = () => "Generator T" + g.Tier + "  " + GeneratorWatts.ToString("0") + "/" + Cap().ToString("0") + " W  hopper " + (GeneratorJoules / GameConfig.BriquetteJoules).ToString("0.0") + "/" + GameConfig.HopperSize + (Wellheads.Count > 0 && g.Tier >= 2 ? "  CH4 burner " + LandfillWatts.ToString("0") + " W" : "") + "  [E] load briquette";
            it.OnUse = () =>
            {
                if (GeneratorJoules > (GameConfig.HopperSize - 1) * GameConfig.BriquetteJoules) { Game.Toast("Hopper full"); return; }
                if (Game.State.briquettes <= 0) { Game.Toast("No briquettes. Press ore at the bench (2 ore -> 3)."); return; }
                Game.State.briquettes--; GeneratorJoules += GameConfig.BriquetteJoules;
            };
        }

        float Cap() { return Generator != null && Generator.Tier >= 3 ? GameConfig.ManifoldWatts : GameConfig.GeneratorWatts; }

        public void RegisterWellhead(BuiltObject w)
        {
            Wellheads.Add(w);
            var it = w.GetComponentInChildren<Interactable>();
            it.PromptFn = () => "Wellhead T" + w.Tier + "  " + GameConfig.WellheadFlow[Mathf.Clamp(w.Tier - 1, 0, 2)].ToString("0.0") + " L/s CH4  field " + LandfillLitres.ToString("0") + " L";
            if (Game.State.Once("landfill_payoff")) { Game.State.scrap += GameConfig.LandfillPayoff; Game.Toast("+" + GameConfig.LandfillPayoff + " scrap salvaged from the Cell 4 wellhead pit"); }
        }

        public void RegisterFlare(BuiltObject f) { Flare = f; }

        void BuildTurbine()
        {
            var w = Game.World;
            var t = new GameObject("ARK03_Turbine").transform; t.position = w.TurbinePos;
            BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, t, "Casing", new Vector3(0, 2f, 0), new Vector3(3.2f, 1.6f, 3.2f), ProceduralMaterials.Get("darkmetal"), true, new Vector3(0, 0, 90f));
            var rotor = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, t, "Rotor", new Vector3(1.7f, 2f, 0), new Vector3(0.2f, 3.6f, 0.4f), ProceduralMaterials.Get("metal"));
            turbineSpinner = rotor.AddComponent<Spinner>(); turbineSpinner.Axis = Vector3.right; turbineSpinner.Running = false; turbineSpinner.DegreesPerSecond = 400f;
            BreathlessWorldBuilder.Box(t, "ExportStub", new Vector3(-2.2f, 0.8f, 0), new Vector3(1.2f, 0.6f, 0.6f), ProceduralMaterials.Get("hazard"));
            var it = t.GetChild(0).gameObject.AddComponent<Interactable>();
            it.HoldSeconds = 2.5f;
            it.PromptFn = () =>
            {
                if (!BearingsFreed) return "Turbine: bearings seized. Hold [E] to free them (omni-tool)";
                if (!ChipSeated) return "Turbine: empty control bay. [E] seat a control chip (" + Game.State.controlChips + ")";
                if (!ExportSleeved) return "Turbine: export stub T1. [E] sleeve to T3 (6 scrap)";
                if (!TurbineRunning) return "Turbine ready. [E] load 2 briquettes and start";
                return "Turbine RUNNING  " + GameConfig.TurbineWatts + " W  ARK-03 hall O2 " + Game.Atmos.Get(ZoneId.Ark03).O2Pct.ToString("0.0") + "%  [E] stop";
            };
            it.OnUse = () =>
            {
                if (!BearingsFreed) { if (Game.State.omniTool) BearingsFreed = true; else Game.Toast("You need the omni-tool from ARK-01"); }
                else if (!ChipSeated) { if (Game.State.controlChips > 0) { Game.State.controlChips--; ChipSeated = true; } else Game.Toast("Craft a control chip at the bench (scan one in ARK-02)"); }
                else if (!ExportSleeved) { if (Game.Spend(6)) ExportSleeved = true; }
                else if (!TurbineRunning) { if (Game.State.briquettes >= 2) { Game.State.briquettes -= 2; TurbineRunning = true; Game.Audio.PlayAt("spinup", t.position, 1f); } else Game.Toast("Need 2 briquettes to spin up"); }
                else TurbineRunning = false;
            };
        }

        void BuildPylons()
        {
            var w = Game.World;
            for (int i = 0; i < w.Pylons.Length; i++)
            {
                int idx = i;
                var p = new GameObject("Pylon" + (i + 1)).transform; p.position = w.Pylons[i];
                var mast = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, p, "Mast", new Vector3(0, 4f, 0), new Vector3(0.35f, 4f, 0.35f), ProceduralMaterials.Get("metal"), true);
                BreathlessWorldBuilder.Box(p, "Arm", new Vector3(0, 7.6f, 0), new Vector3(3f, 0.2f, 0.2f), ProceduralMaterials.Get("darkmetal"), false);
                pylonLamps.Add(BreathlessWorldBuilder.PointLight(p, new Vector3(0, 8.2f, 0), GameConfig.Cyan, 0f, 10f));
                var it = mast.AddComponent<Interactable>();
                it.PromptFn = () => "Pylon " + (idx + 1) + " T" + PylonTiers[idx] + (PylonShorted[idx] ? "  SHORTED [E] repair (1 scrap)" : "");
                it.CanUse = () => PylonShorted[idx];
                it.OnUse = () => { if (Game.Spend(1)) PylonShorted[idx] = false; };
                it.AltPromptFn = () => PylonTiers[idx] < 3 ? "[G] sleeve mast to T" + (PylonTiers[idx] + 1) + " (3 scrap)" : null;
                it.OnAlt = () => { if (Game.Spend(3)) { PylonTiers[idx]++; BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, p, "Sleeve", new Vector3(0, 1f + PylonTiers[idx], 0), new Vector3(0.5f, 0.4f, 0.5f), ProceduralMaterials.Get("hazard")); } };
                if (i > 0)
                {
                    var lr = p.gameObject.AddComponent<LineRenderer>();
                    lr.positionCount = 2; lr.SetPosition(0, w.Pylons[i - 1] + Vector3.up * 7.6f); lr.SetPosition(1, w.Pylons[i] + Vector3.up * 7.6f);
                    lr.startWidth = lr.endWidth = 0.05f; lr.sharedMaterial = ProceduralMaterials.Get("darkmetal");
                }
            }
        }

        void Update()
        {
            if (!Game.SimRunning) return;
            acc += Time.deltaTime;                       // power balance: 10 Hz
            if (acc < GameConfig.LogicStep) return;
            float dt = acc; acc = 0f;
            Step(dt);
        }

        void Step(float dt)
        {
            SparkSource = false;
            // landfill methane -> generator burner kit (T2+). Excess goes to the flare or vents.
            float ch4 = 0f;
            foreach (var w in Wellheads) ch4 += GameConfig.WellheadFlow[Mathf.Clamp(w.Tier - 1, 0, 2)];
            ch4 = Mathf.Min(ch4, LandfillLitres / Mathf.Max(dt, 1e-4f));
            LandfillLitres = Mathf.Max(0f, LandfillLitres - ch4 * dt);
            LandfillWatts = Generator != null && Generator.Tier >= 2 ? Mathf.Min(ch4 * GameConfig.MethaneJoulesPerLitre, Cap()) : 0f;
            // briquette generator
            float briqWatts = GeneratorJoules > 0f && Game.Atmos.Get(ZoneId.Bunker).O2Pct > 5f ? Mathf.Max(0f, Cap() - LandfillWatts) : 0f;
            float demandAll = 0f; foreach (var c in consumers.Values) demandAll += c.watts;
            float feed = FeedLive ? GameConfig.TurbineWatts : 0f;
            float needFromBriq = Mathf.Clamp(demandAll - feed - LandfillWatts, 0f, briqWatts);
            GeneratorJoules = Mathf.Max(0f, GeneratorJoules - needFromBriq * dt);
            GeneratorWatts = needFromBriq + LandfillWatts;
            GeneratorRunning = GeneratorWatts > 1f;
            if (GeneratorRunning) { Game.Atmos.AddGas(ZoneId.Bunker, -GameConfig.GeneratorO2Burn * dt, GameConfig.GeneratorO2Burn * dt); SparkSource = true; }
            // ARK-03 turbine burns the hall air; under a full push, T1/T2 masts short.
            if (TurbineRunning)
            {
                var hall = Game.Atmos.Get(ZoneId.Ark03);
                hall.O2 = Mathf.Max(0f, hall.O2 - GameConfig.TurbineHallBurn * dt); hall.CO2 += GameConfig.TurbineHallBurn * dt;
                if (hall.O2Pct < 12f) { TurbineRunning = false; Game.Log("Monitor: ARK-03 turbine flamed out (hall air)."); Game.State.crises++; }
                if (ExportSleeved) for (int i = 0; i < PylonTiers.Length; i++) if (PylonTiers[i] < 3 && !PylonShorted[i]) { PylonShorted[i] = true; Game.Log("Monitor: pylon " + (i + 1) + " shorted under load."); }
            }
            turbineSpinner.Running = TurbineRunning;
            for (int i = 0; i < pylonLamps.Count; i++) pylonLamps[i].intensity = FeedLive ? 3f : (PylonShorted[i] ? Mathf.PingPong(Time.time * 4f, 1f) * 2f : 0f);
            Supply = feed + GeneratorWatts + (briqWatts - needFromBriq);
            // priority service: high priority first
            var list = Ordered();
            float left = feed + LandfillWatts + briqWatts; Demand = 0f;
            for (int ci = 0; ci < list.Count; ci++)
            {
                var c = list[ci];
                bool was = c.on;
                c.on = left >= c.watts; if (c.on) left -= c.watts;
                Demand += c.watts;
                if (was && !c.on) Game.Log("Monitor: " + c.id + " OFFLINE (brownout).");
            }
        }

        public void WriteSave(SaveData d)
        {
            d.generatorJoules = GeneratorJoules; d.landfillLitres = LandfillLitres;
            d.turbineRunning = TurbineRunning; d.bearingsFreed = BearingsFreed; d.chipSeated = ChipSeated; d.exportSleeved = ExportSleeved;
            d.pylonTiers = (int[])PylonTiers.Clone();
        }

        public void ReadSave(SaveData d)
        {
            GeneratorJoules = d.generatorJoules; LandfillLitres = d.landfillLitres;
            TurbineRunning = d.turbineRunning; BearingsFreed = d.bearingsFreed; ChipSeated = d.chipSeated; ExportSleeved = d.exportSleeved;
            if (d.pylonTiers != null && d.pylonTiers.Length == PylonTiers.Length) PylonTiers = (int[])d.pylonTiers.Clone();
        }
    }
}
