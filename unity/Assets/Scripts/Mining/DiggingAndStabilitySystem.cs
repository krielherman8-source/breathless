using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    public enum CellType { Empty = 0, Soil = 1, Ore = 2, Rock = 3, Rubble = 4, Hull = 5, Water = 6, Brine = 7, Oil = 8 }

    public class DigCell : MonoBehaviour { public DigGrid Grid; public int I, J; }

    /// <summary>A 2D grid of 1.5 m x 3.2 m diggable cells.</summary>
    public class DigGrid
    {
        public string Name; public int W, D; public Vector3 Origin; public bool Roofed;
        public CellType[] Cells; public float[] Stress; public bool[] Grandfathered; public GameObject[] Views;
        public int Idx(int i, int j) { return j * W + i; }
        public bool In(int i, int j) { return i >= 0 && j >= 0 && i < W && j < D; }
        public Vector3 Center(int i, int j) { return Origin + new Vector3((i + 0.5f) * GameConfig.CellSize, GameConfig.CellHeight / 2f, (j + 0.5f) * GameConfig.CellSize); }
        public string Encode() { var c = new char[Cells.Length]; for (int k = 0; k < c.Length; k++) c[k] = (char)('0' + (int)Cells[k]); return new string(c); }
    }

    /// <summary>
    /// Digging, rock stress from unsupported span (never random), quiet tells (dust -> creak + one LUCID line) then
    /// a cave-in that refills a 3x3 as rubble, hurts occupants, pinches pipes/hoses and cuts crew routes. Shoring
    /// props hold a radius. Rubble re-digs for scrap/ore. Digging ARK-01's hull opens an air-leaking breach.
    /// Underground reservoirs (water/brine/oil) flood the dig when breached.
    /// </summary>
    public class DiggingAndStabilitySystem : MonoBehaviour, ISaveable
    {
        public DigGrid Mine, Drift;
        public readonly List<BuiltObject> Props = new List<BuiltObject>();
        public readonly Dictionary<int, GameObject> Breaches = new Dictionary<int, GameObject>();
        public float Water, Brine, Oil;                 // litres loose in the dig
        public float W1 = 1800f, Aquifer = 2400f, B1 = 650f, O1 = 820f;
        public bool W1Open, B1Open, O1Open;
        public float LiquidDepth { get { return MineLiquidTotal / Mathf.Max(1f, DugCellCount * 900f); } }
        public float MineLiquidTotal { get { return Water + Brine + Oil; } }
        public int DugCellCount { get; private set; }
        DigCell digging; float digProgress;
        ParticleSystem dust; GameObject liquidPlane;
        float acc;
        bool liquidShown;

        public void Init()
        {
            Game.Saveables.Add(this);
            Mine = MakeGrid("Mine", Game.World.MineOrigin, 12, 10, true);
            for (int j = 0; j < Mine.D; j++) for (int i = 0; i < Mine.W; i++)
                {
                    var t = CellType.Soil;
                    if ((i * 7 + j * 3) % 11 == 0) t = CellType.Ore;
                    if (i >= 10 && j <= 1) t = CellType.Rock;
                    if ((i == 8 || i == 9) && (j == 2 || j == 3)) t = CellType.Water;
                    if (i == 10 && j == 7) t = CellType.Brine;
                    if ((i == 6 || i == 7) && j == 9) t = CellType.Oil;
                    Mine.Cells[Mine.Idx(i, j)] = t;
                }
            for (int i = 0; i < 3; i++) Mine.Cells[Mine.Idx(i, 4)] = CellType.Empty;   // entry tunnel
            Drift = MakeGrid("Drift", Game.World.DriftOrigin + new Vector3(-0.2f, 0, 0), 4, 8, false);
            for (int j = 0; j < Drift.D; j++) for (int i = 0; i < Drift.W; i++) Drift.Cells[Drift.Idx(i, j)] = i == 0 ? CellType.Hull : CellType.Soil;
            RebuildViews(Mine); RebuildViews(Drift);
            dust = BreathlessWorldBuilder.Particles(transform, Vector3.zero, new Color(0.5f, 0.42f, 0.35f, 0.6f), 0f, 2.5f, 0.2f, 0.25f, 0.4f, 0.6f);
            liquidPlane = BreathlessWorldBuilder.Box(null, "DigLiquid", Mine.Origin + new Vector3(Mine.W * 0.75f, 0, Mine.D * 0.75f), new Vector3(Mine.W * 1.5f, 0.02f, Mine.D * 1.5f), ProceduralMaterials.Liquid(new Color(0.12f, 0.2f, 0.22f), 0.7f, 0.95f), false);
        }

        DigGrid MakeGrid(string name, Vector3 origin, int w, int d, bool roofed)
        {
            var g = new DigGrid { Name = name, W = w, D = d, Origin = origin, Roofed = roofed, Cells = new CellType[w * d], Stress = new float[w * d], Grandfathered = new bool[w * d], Views = new GameObject[w * d] };
            return g;
        }

        Material MatFor(CellType t)
        {
            switch (t)
            {
                case CellType.Ore: return ProceduralMaterials.Get("ore");
                case CellType.Rock: return ProceduralMaterials.Get("rock");
                case CellType.Rubble: return ProceduralMaterials.Get("rubble");
                case CellType.Hull: return ProceduralMaterials.Get("hull");
                case CellType.Water: case CellType.Brine: case CellType.Oil: return ProceduralMaterials.Get("wetsoil");   // darker soil near a reservoir
                default: return ProceduralMaterials.Get("soil");
            }
        }

        void RebuildViews(DigGrid g)
        {
            for (int j = 0; j < g.D; j++) for (int i = 0; i < g.W; i++) RefreshCell(g, i, j);
            if (g == Mine) { int c = 0; foreach (var t in g.Cells) if (t == CellType.Empty) c++; DugCellCount = c; }
        }

        void RefreshCell(DigGrid g, int i, int j)
        {
            int k = g.Idx(i, j);
            if (g.Views[k] != null) Destroy(g.Views[k]);
            if (g.Cells[k] == CellType.Empty) return;
            bool hull = g.Cells[k] == CellType.Hull;
            var size = hull ? new Vector3(0.4f, GameConfig.CellHeight, GameConfig.CellSize) : new Vector3(GameConfig.CellSize, GameConfig.CellHeight, GameConfig.CellSize);
            var pos = g.Center(i, j); if (hull) pos.x = g.Origin.x + 0.2f;
            var v = BreathlessWorldBuilder.Box(null, g.Name + "Cell", pos, size, MatFor(g.Cells[k]));
            var dc = v.AddComponent<DigCell>(); dc.Grid = g; dc.I = i; dc.J = j;
            g.Views[k] = v;
        }

        float DigTime(CellType t)
        {
            switch (t)
            {
                case CellType.Ore: return GameConfig.DigOre;
                case CellType.Rock: return GameConfig.DigRock;
                case CellType.Rubble: return GameConfig.DigSoil * GameConfig.RubbleDigMul;
                case CellType.Hull: return GameConfig.DigHull;
                default: return GameConfig.DigSoil;
            }
        }

        public void DigAt(Collider c, float dt)
        {
            var cell = c != null ? c.GetComponent<DigCell>() : null;
            if (cell == null) { ReleaseDig(); return; }
            if (!Game.State.omniTool) { if (Game.State.Once("nodig")) Game.Toast("You need the omni-tool (ARK-01) to dig"); return; }
            var g = cell.Grid; var t = g.Cells[g.Idx(cell.I, cell.J)];
            if (t == CellType.Rock && !Game.State.digLaser) { Game.Toast("Hard rock: needs LUCID's dig-laser"); return; }
            if (g == Drift && (t == CellType.Hull || cell.I == 1) && Game.State.Once("breach_hint")) Game.Log("LUCID: That's ARK-01's skin behind the drift. Cut it and the room breathes out.", true);
            if (cell != digging) { digging = cell; digProgress = 0f; }
            digProgress += dt / DigTime(t);
            if (Random.value < dt * 6f) Game.Audio.PlayAt("dig", cell.transform.position, 0.35f);
            if (digProgress >= 1f) { Remove(g, cell.I, cell.J); digging = null; }
        }

        public void ReleaseDig() { digging = null; digProgress = 0f; }

        public float DigProgress { get { return digging != null ? digProgress : 0f; } }

        void Remove(DigGrid g, int i, int j)
        {
            int k = g.Idx(i, j); var t = g.Cells[k];
            g.Cells[k] = CellType.Empty; g.Stress[k] = 0f;
            if (t == CellType.Ore) Game.State.ore++;
            if (t == CellType.Rubble) { if (Random.value < 0.5f) Game.State.scrap++; else Game.State.ore++; Game.Pipes.Unpinch(new Bounds(g.Center(i, j), new Vector3(1.6f, 3.4f, 1.6f))); }
            if (t == CellType.Water) { W1Open = true; Game.Log("Monitor: water reservoir W-1 breached."); }
            if (t == CellType.Brine) { B1Open = true; Game.Log("Monitor: brine pocket B-1 breached."); }
            if (t == CellType.Oil) { O1Open = true; Game.Log("Monitor: crude pocket O-1 breached."); }
            if (t == CellType.Hull) OpenBreach(j);
            RefreshCell(g, i, j);
            if (g == Mine) DugCellCount++;
        }

        void OpenBreach(int j)
        {
            var pos = Drift.Center(0, j); pos.x = Drift.Origin.x + 0.2f;
            var hole = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, null, "Breach", pos, new Vector3(1.1f, 0.25f, 1.1f), ProceduralMaterials.Get("darkmetal"), true, new Vector3(0, 0, 90f));
            BreathlessWorldBuilder.Particles(hole.transform, Vector3.zero, new Color(0.8f, 0.85f, 0.9f, 0.3f), 30f, 0.6f, 4f, 0.3f, 0f, 0.2f);
            var it = hole.AddComponent<Interactable>();
            it.PromptFn = () => "Hull breach - hissing. Hold [E] to patch (" + (Game.State.wallPatches > 0 ? "wall patch" : GameConfig.BareScrapPatchCost + " scrap") + ")";
            it.HoldSeconds = GameConfig.WallPatchSeconds;
            it.OnUse = () =>
            {
                if (Game.State.wallPatches > 0) Game.State.wallPatches--;
                else if (!Game.Spend(GameConfig.BareScrapPatchCost)) return;
                ClosePatch(j);
            };
            Breaches[j] = hole;
            Game.State.crises++;
            UpdateBreachLinks();
        }

        void ClosePatch(int j)
        {
            GameObject h; if (Breaches.TryGetValue(j, out h)) Destroy(h);
            Breaches.Remove(j);
            Drift.Cells[Drift.Idx(0, j)] = CellType.Hull; RefreshCell(Drift, 0, j);
            BreathlessWorldBuilder.Box(Drift.Views[Drift.Idx(0, j)].transform, "PatchScar", new Vector3(-0.6f, 0, 0), new Vector3(0.3f, 0.5f, 0.6f), ProceduralMaterials.Get("hazard"), false);
            UpdateBreachLinks();
            Game.Toast("Breach patched");
        }

        void UpdateBreachLinks()
        {
            Game.Atmos.SetLink(ZoneId.Ark01, ZoneId.Surface, Breaches.Count > 0 ? Breaches.Count * (2f / GameConfig.BreachTau) : 0f);
        }

        public void RegisterProp(BuiltObject b) { Props.Add(b); }

        int PropRadius(BuiltObject p) { return p.Tier >= 2 ? GameConfig.PropRadiusT2 : GameConfig.PropRadiusT1; }

        /// <summary>Distance (in cells) from an open cell to the nearest wall, solid cell or prop.</summary>
        int Span(int i, int j)
        {
            for (int r = 1; r <= 6; r++)
                for (int dj = -r; dj <= r; dj++) for (int di = -r; di <= r; di++)
                    {
                        if (Mathf.Max(Mathf.Abs(di), Mathf.Abs(dj)) != r) continue;
                        int ni = i + di, nj = j + dj;
                        if (!Mine.In(ni, nj) || Mine.Cells[Mine.Idx(ni, nj)] != CellType.Empty) return r;
                    }
            return 7;
        }

        bool Propped(int i, int j)
        {
            foreach (var p in Props)
            {
                if (p == null) continue;
                var local = p.transform.position - Mine.Origin;
                int pi = Mathf.FloorToInt(local.x / GameConfig.CellSize), pj = Mathf.FloorToInt(local.z / GameConfig.CellSize);
                if (Mathf.Max(Mathf.Abs(pi - i), Mathf.Abs(pj - j)) <= PropRadius(p)) return true;
            }
            return false;
        }

        void Update()
        {
            if (!Game.SimRunning) return;
            acc += Time.deltaTime;                       // rock stress and seepage change over many seconds: 5 Hz is plenty
            if (acc < GameConfig.SlowStep) return;
            float dt = acc; acc = 0f;
            Step(dt);
        }

        void Step(float dt)
        {
            var em = dust.emission; em.rateOverTime = 0f;
            for (int j = 0; j < Mine.D; j++) for (int i = 0; i < Mine.W; i++)
                {
                    int k = Mine.Idx(i, j);
                    if (Mine.Cells[k] != CellType.Empty || Mine.Grandfathered[k]) continue;
                    int span = Span(i, j);
                    if (span <= GameConfig.SafeSpan || Propped(i, j)) { Mine.Stress[k] = Mathf.Max(0f, Mine.Stress[k] - GameConfig.StressRelax * dt); continue; }
                    float before = Mine.Stress[k];
                    Mine.Stress[k] += GameConfig.StressPerCell * (span - GameConfig.SafeSpan) * dt;
                    if (Mine.Stress[k] >= GameConfig.DustAt) { dust.transform.position = Mine.Center(i, j) + Vector3.up * 1.5f; em.rateOverTime = 12f; }
                    if (before < GameConfig.CreakAt && Mine.Stress[k] >= GameConfig.CreakAt)
                    {
                        Game.Audio.PlayAt("creak", Mine.Center(i, j), 0.7f);
                        if (Game.State.Once("creak_line")) Game.Log("LUCID: That roof is talking. Wide spans want props.", true);
                    }
                    if (Mine.Stress[k] >= GameConfig.CollapseAt) Collapse(i, j);   // no toast, no beep
                }
            // reservoirs seep into the dig
            if (W1Open) { float f = Mathf.Min(W1, 6f * dt); W1 -= f; Water += f; if (W1 <= 0f) { float a = Mathf.Min(Aquifer, 4f * dt); Aquifer -= a; Water += a; } }
            if (B1Open) { float f = Mathf.Min(B1, 3f * dt); B1 -= f; Brine += f; }
            if (O1Open) { float f = Mathf.Min(O1, 3f * dt); O1 -= f; Oil += f; }
            liquidPlane.transform.position = new Vector3(liquidPlane.transform.position.x, Mathf.Min(LiquidDepth, 3f), liquidPlane.transform.position.z);
            bool show = MineLiquidTotal > 1f;
            if (show != liquidShown) { liquidShown = show; liquidPlane.SetActive(show); }
        }

        void Collapse(int ci, int cj)
        {
            var b = new Bounds(Mine.Center(ci, cj), new Vector3(GameConfig.CellSize * 3f, GameConfig.CellHeight, GameConfig.CellSize * 3f));
            for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                {
                    int i = ci + di, j = cj + dj;
                    if (!Mine.In(i, j) || Mine.Cells[Mine.Idx(i, j)] != CellType.Empty) continue;
                    if (i <= 1 && j == 4) continue;  // the hatch mouth stays clear
                    Mine.Cells[Mine.Idx(i, j)] = CellType.Rubble; Mine.Stress[Mine.Idx(i, j)] = 0f; DugCellCount--;
                    RefreshCell(Mine, i, j);
                }
            Props.RemoveAll(p => { if (p != null && b.Contains(p.transform.position + Vector3.up)) { Destroy(p.gameObject); return true; } return false; });
            Game.Pipes.Pinch(b);
            Game.Crew.KnockDown(b);
            Game.Audio.PlayAt("collapse", b.center, 1f);
            Game.State.crises++;
            if (b.Contains(Game.Player.transform.position + Vector3.up))
            {
                Game.Player.PushTo(Game.World.Inside[ZoneId.Mine]);       // hurt, not entombed
                Game.Player.Hurt(GameConfig.CollapseSuitLoss, "cavein");
            }
        }

        /// <summary>True when rubble cuts the entry tunnel (crew refuse cleanly).</summary>
        public bool MineBlocked() { return Mine.Cells[Mine.Idx(1, 4)] == CellType.Rubble || Mine.Cells[Mine.Idx(2, 4)] == CellType.Rubble; }

        public string TopLiquidName() { return Brine > 1f ? "BRINE (densest first)" : Water > 1f ? "WATER" : Oil > 1f ? "CRUDE" : "dry"; }

        public void DrawLiquid(float litres, bool fuelMode)
        {
            if (litres <= 0f) return;
            if (Brine > 1f) { if (fuelMode) return; if (Game.State.Once("brine_refused")) Game.Log("Sump: brine refused at the base intake (contamination)."); Brine = Mathf.Max(0, Brine - litres); return; }
            if (Water > 1f) { float f = Mathf.Min(Water, litres); Water -= f; if (!fuelMode) Game.Atmos.PlantWater += f; return; }
            if (Oil > 1f && fuelMode) { float f = Mathf.Min(Oil, litres); Oil -= f; Game.Power.GeneratorJoules += f * GameConfig.CrudeJoulesPerLitre; }
        }

        public void XRayScan(Vector3 point)
        {
            float best = 999f; string what = "";
            for (int j = 0; j < Mine.D; j++) for (int i = 0; i < Mine.W; i++)
                {
                    var t = Mine.Cells[Mine.Idx(i, j)];
                    if (t != CellType.Water && t != CellType.Brine && t != CellType.Oil) continue;
                    float d = Vector3.Distance(point, Mine.Center(i, j));
                    if (d < best) { best = d; what = t == CellType.Water ? "Water W-1 " + W1.ToString("0") + " L" : t == CellType.Brine ? "Brine B-1 " + B1.ToString("0") + " L" : "Crude O-1 " + O1.ToString("0") + " L"; }
                }
            Game.Toast(best <= 3.2f ? "X-ray: " + what + " at " + best.ToString("0.0") + " m" : "X-ray: nothing within 3.2 m");
        }

        public void WriteSave(SaveData d)
        {
            d.mineCells = Mine.Encode(); d.driftCells = Drift.Encode();
            d.stress.AddRange(Mine.Stress);
            foreach (var k in Breaches.Keys) d.breaches.Add(k);
            d.reservoirs.AddRange(new[] { W1, Aquifer, B1, O1, Water, Brine, Oil, W1Open ? 1f : 0f, B1Open ? 1f : 0f, O1Open ? 1f : 0f });
        }

        public void ReadSave(SaveData d)
        {
            Decode(Mine, d.mineCells); Decode(Drift, d.driftCells);
            for (int k = 0; k < Mine.Stress.Length; k++)
            {
                Mine.Stress[k] = d.hasStability && k < d.stress.Count ? d.stress[k] : 0f;
                Mine.Grandfathered[k] = !d.hasStability && Mine.Cells[k] == CellType.Empty;   // old saves: existing spans never fall
            }
            foreach (var j in d.breaches) if (j >= 0 && j < Drift.D) { Drift.Cells[Drift.Idx(0, j)] = CellType.Empty; RefreshCell(Drift, 0, j); OpenBreach(j); }
            var r = d.reservoirs;
            if (r != null && r.Count >= 10) { W1 = r[0]; Aquifer = r[1]; B1 = r[2]; O1 = r[3]; Water = r[4]; Brine = r[5]; Oil = r[6]; W1Open = r[7] > 0; B1Open = r[8] > 0; O1Open = r[9] > 0; }
        }

        void Decode(DigGrid g, string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != g.Cells.Length) return;
            for (int k = 0; k < s.Length; k++) g.Cells[k] = (CellType)(s[k] - '0');
            RebuildViews(g);
        }
    }
}
