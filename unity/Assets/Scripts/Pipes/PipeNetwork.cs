using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>One pipe or hose segment. Reinforced in place (visible collar bands), never replaced.</summary>
    public class PipeSegment : MonoBehaviour
    {
        public string Owner;
        public int Index;
        public int Tier = 1;
        public bool Liquid;
        public float Health = 1f;
        public bool Burst;
        public bool Pinched;
        public float Tolerance;     // fixed +/-15%: the weakest lets go first
        public float Flow;
        public float Overload;
        public Renderer Body;
        readonly List<GameObject> bands = new List<GameObject>();

        public float MaxFlow { get { var t = Liquid ? GameConfig.HoseMaxFlow : GameConfig.PipeMaxFlow; return t[Mathf.Clamp(Tier - 1, 0, 4)] * (1f + Tolerance); } }
        public float LeakFraction { get { return Burst ? 1f : (1f - Health) * 0.6f; } }

        public void Reinforce()
        {
            if (Tier >= 5) return;
            Tier++;
            var band = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, transform, "Collar", new Vector3(0, -0.35f + bands.Count * 0.18f, 0), new Vector3(1.35f, 0.05f, 1.35f), Liquid ? ProceduralMaterials.Get("hazard") : ProceduralMaterials.Get("metal"));
            bands.Add(band);
        }

        public void SetTier(int t) { while (Tier < t) Reinforce(); }
    }

    /// <summary>
    /// Gas + liquid pipe graph with the exact overload bands: 0-20% safe, 20-30% slow crack with growing leak
    /// (minutes), 30-75% faster failure (40 -> 8 s), 75%+ bursts in ~3 s. Pumps wear filters (300 L per
    /// cartridge). The sump pump draws the densest liquid first through a player-laid hose reel.
    /// </summary>
    public class PipeNetwork : MonoBehaviour, ISaveable
    {
        public class Run
        {
            public BuiltObject Source;
            public readonly List<PipeSegment> Segments = new List<PipeSegment>();
            public float Filter = 1f;
            public bool Liquid;
            public bool SumpFuelMode;
            public float Delivered;
            public bool FilterNoted;
        }

        public readonly List<Run> Runs = new List<Run>();
        public bool SparkSource { get; private set; }
        public float ScrubbedPerSecond { get; private set; }
        int rngSeed = 1234;
        float acc;

        public void Init() { Game.Saveables.Add(this); }

        public void RegisterPump(BuiltObject pump)
        {
            var run = new Run { Source = pump };
            Vector3 start = pump.transform.position + Vector3.up * 1.1f;
            Vector3 end = new Vector3(-8.3f, 2.8f, pump.transform.position.z); // wall scrubber stack on the bunker west wall
            BuildSegments(run, pump.Uid, start, end, false, 6);
            Runs.Add(run);
            var it = pump.GetComponentInChildren<Interactable>();
            it.PromptFn = () => "Gas pump T" + pump.Tier + "  flow " + PumpFlow(run).ToString("0.00") + " L/s  filter " + (run.Filter * 100f).ToString("0") + "%  PIPE LOAD " + (Load(run) * 100f).ToString("0") + "%  [E] new filter (1 scrap)";
            it.HoldSeconds = 1.2f;
            it.OnUse = () => { if (Game.State.filters > 0) { Game.State.filters--; run.Filter = 1f; } else if (Game.Spend(1)) run.Filter = 1f; };
        }

        public void RegisterSump(BuiltObject sump)
        {
            var run = new Run { Source = sump, Liquid = true };
            Runs.Add(run);
            var it = sump.GetComponentInChildren<Interactable>();
            it.PromptFn = () => run.Segments.Count == 0 ? "Sump pump: NO HOSE  [E] lay hose reel (" + Game.State.hoseReels + " reels)"
                : "Sump " + (run.SumpFuelMode ? "FUEL" : "HOME") + "  " + Game.Dig.TopLiquidName() + "  [E] toggle HOME/FUEL";
            it.OnUse = () =>
            {
                if (run.Segments.Count == 0)
                {
                    if (Game.State.hoseReels <= 0) { Game.Toast("Craft a hose reel at the bench (3 scrap)"); return; }
                    float dist = Vector3.Distance(sump.transform.position, Game.World.TankPos);
                    int reels = Mathf.CeilToInt(dist / GameConfig.HoseReelMetres);
                    if (Game.State.hoseReels < reels) { Game.Toast("Need " + reels + " hose reels for " + dist.ToString("0") + " m"); return; }
                    Game.State.hoseReels -= reels;
                    BuildSegments(run, sump.Uid, sump.transform.position + Vector3.up * 0.4f, Game.World.TankPos + Vector3.up * 1.6f, true, Mathf.Max(4, Mathf.RoundToInt(dist / 2.5f)));
                }
                else run.SumpFuelMode = !run.SumpFuelMode;
            };
        }

        void BuildSegments(Run run, string owner, Vector3 a, Vector3 b, bool liquid, int count)
        {
            var mat = liquid ? ProceduralMaterials.Tinted("cloth", new Color(0.9f, 0.55f, 0.2f)) : ProceduralMaterials.Get("metal");
            var rnd = new System.Random(rngSeed + owner.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                Vector3 p0 = Vector3.Lerp(a, b, (float)i / count), p1 = Vector3.Lerp(a, b, (i + 1f) / count);
                var go = new GameObject((liquid ? "Hose" : "Pipe") + i);
                go.transform.position = (p0 + p1) * 0.5f;
                go.transform.up = (p1 - p0).normalized;
                var body = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, go.transform, "Body", Vector3.zero, new Vector3(liquid ? 0.12f : 0.16f, Vector3.Distance(p0, p1) * 0.5f, liquid ? 0.12f : 0.16f), mat, true);
                var seg = go.AddComponent<PipeSegment>();
                seg.Owner = owner; seg.Index = i; seg.Liquid = liquid; seg.Body = body.GetComponent<Renderer>();
                seg.Tolerance = ((float)rnd.NextDouble() * 2f - 1f) * GameConfig.PipeTolerance;
                var it = body.AddComponent<Interactable>();
                it.PromptFn = () => (seg.Liquid ? "Hose" : "Pipe") + " T" + seg.Tier + "  load " + (seg.Flow / Mathf.Max(0.01f, seg.MaxFlow) * 100f).ToString("0") + "%  health " + (seg.Health * 100f).ToString("0") + "%" + (seg.Burst ? "  BURST" : seg.Pinched ? "  PINCHED" : "") + "  [E] patch (1 scrap)";
                it.HoldSeconds = 2f;
                it.CanUse = () => seg.Health < 0.999f || seg.Burst;
                it.OnUse = () => { if (Game.Spend(1)) { seg.Health = 1f; seg.Burst = false; } };
                it.AltPromptFn = () => seg.Tier < 5 ? "[G] reinforce to T" + (seg.Tier + 1) + " (2 scrap)" : null;
                it.OnAlt = () => { if (Game.Spend(2)) seg.Reinforce(); };
                run.Segments.Add(seg);
            }
        }

        public float PumpFlow(Run r)
        {
            if (r.Liquid) return Game.Power.Powered("sump") && Game.Dig.MineLiquidTotal > 1f ? GameConfig.SumpFlow : 0f;
            if (!Game.Power.Powered(r.Source.Uid)) return 0f;
            float f = GameConfig.PumpFlow[Mathf.Clamp(r.Source.Tier - 1, 0, 4)];
            if (r.Filter <= 0f) return 0f;
            if (r.Filter < GameConfig.FilterLowFlowAt) f *= 0.5f;
            return f;
        }

        public float Load(Run r) { return r.Segments.Count == 0 ? 0f : PumpFlow(r) / GameConfig.PipeMaxFlow[Mathf.Clamp(r.Segments[0].Tier - 1, 0, 4)]; }

        /// <summary>Seconds-to-failure at a given overload, per the design bands. Infinity when safe.</summary>
        public static float FailSeconds(float x)
        {
            if (x < GameConfig.BandSafe) return float.PositiveInfinity;
            if (x < GameConfig.BandCrack) return Mathf.Lerp(GameConfig.CrackSecondsAt20, GameConfig.CrackSecondsAt30, (x - GameConfig.BandSafe) / (GameConfig.BandCrack - GameConfig.BandSafe));
            if (x < GameConfig.BandBurst) return Mathf.Lerp(GameConfig.FastFailAt30, GameConfig.FastFailAt75, (x - GameConfig.BandCrack) / (GameConfig.BandBurst - GameConfig.BandCrack));
            return GameConfig.BurstSeconds;
        }

        void Update()
        {
            if (!Game.SimRunning) return;
            acc += Time.deltaTime;                       // pipe flow / wear: 10 Hz
            if (acc < GameConfig.LogicStep) return;
            float dt = acc; acc = 0f;
            Step(dt);
        }

        void Step(float dt)
        {
            SparkSource = false;
            float scrub = 0f;
            foreach (var r in Runs)
            {
                if (r.Source == null) continue;
                float flow = PumpFlow(r);
                float through = flow;
                bool blocked = false;
                foreach (var s in r.Segments)
                {
                    s.Flow = blocked ? 0f : through;
                    s.Overload = (s.Flow - s.MaxFlow) / s.MaxFlow;
                    if (s.Pinched || s.Burst) blocked = true;
                    float fs = FailSeconds(s.Overload);
                    if (!s.Burst && !float.IsInfinity(fs))
                    {
                        float before = s.Health;
                        s.Health -= dt / fs;
                        if (before > 0.5f && s.Health <= 0.5f && Game.State.Once("crack_" + r.Source.Uid)) Game.Log("Monitor: " + (s.Liquid ? "hose" : "pipe") + " " + (s.Index + 1) + " humming over its rating.");
                        if (s.Health <= 0f) { s.Health = 0f; s.Burst = true; Game.State.crises++; Game.Audio.PlayAt("burst", s.transform.position, 1f); SparkSource = true; }
                    }
                    if (s.LeakFraction > 0.05f) Game.Audio.Hiss(s.transform.position, s.LeakFraction);
                    through *= 1f - s.LeakFraction * 0.5f;
                }
                if (r.Segments.Count == 0) continue;
                float delivered = blocked ? 0f : through;
                r.Delivered = delivered;
                if (!r.Liquid)
                {
                    r.Filter = Mathf.Max(0f, r.Filter - flow * dt / GameConfig.FilterLitres);
                    if (r.Filter < 0.3f && !r.FilterNoted) { r.FilterNoted = true; Game.Log("Monitor: scrubber filter under 30%."); }
                    var b = Game.Atmos.Get(ZoneId.Bunker);
                    float co2 = Mathf.Min(b.CO2, delivered * 0.45f * dt);
                    b.CO2 -= co2; scrub += co2 / Mathf.Max(dt, 1e-4f);
                }
                else Game.Dig.DrawLiquid(delivered * dt, r.SumpFuelMode);
            }
            ScrubbedPerSecond = scrub;
        }

        /// <summary>Cave-in pinches any pipe or hose segment inside the fall footprint.</summary>
        public void Pinch(Bounds footprint)
        {
            foreach (var r in Runs) foreach (var s in r.Segments) if (footprint.Contains(s.transform.position)) s.Pinched = true;
        }

        public void Unpinch(Bounds cell)
        {
            foreach (var r in Runs) foreach (var s in r.Segments) if (cell.Contains(s.transform.position)) s.Pinched = false;
        }

        public void WriteSave(SaveData d)
        {
            foreach (var r in Runs)
            {
                if (r.Source == null) continue;
                d.segments.Add(new SegSave { owner = r.Source.Uid, index = -1, health = r.Filter, burst = r.SumpFuelMode, tier = r.Segments.Count });
                foreach (var s in r.Segments) d.segments.Add(new SegSave { owner = s.Owner, index = s.Index, tier = s.Tier, health = s.Health, burst = s.Burst, pinched = s.Pinched });
            }
        }

        public void ReadSave(SaveData d)
        {
            foreach (var r in Runs)
            {
                if (r.Source == null) continue;
                foreach (var ss in d.segments)
                {
                    if (ss.owner != r.Source.Uid) continue;
                    if (ss.index < 0)
                    {
                        r.Filter = ss.health; r.SumpFuelMode = ss.burst;
                        if (r.Liquid && ss.tier > 0 && r.Segments.Count == 0)
                            BuildSegments(r, r.Source.Uid, r.Source.transform.position + Vector3.up * 0.4f, Game.World.TankPos + Vector3.up * 1.6f, true, ss.tier);
                    }
                }
                foreach (var ss in d.segments)
                    if (ss.owner == r.Source.Uid && ss.index >= 0 && ss.index < r.Segments.Count)
                    {
                        var s = r.Segments[ss.index]; s.SetTier(ss.tier); s.Health = ss.health; s.Burst = ss.burst; s.Pinched = ss.pinched;
                    }
            }
        }
    }
}
