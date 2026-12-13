using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    public enum SurvivorState { Roaming, Fleeing, Stalking, Trapped, Sedated, Carried, Crew, Down, Relapsed }
    public enum CrewJob { Follow, Wander, Tend, Labor, Haul }

    /// <summary>A feral human survivor of the fallout: gaunt, mottled, ghoul-like. Not a monster.</summary>
    public class Survivor : MonoBehaviour
    {
        public int Index;
        public string Name = "";
        public SurvivorState State;
        public bool Hostile;
        public CrewJob Job = CrewJob.Follow;
        public ZoneId Site = ZoneId.Bunker;
        public ZoneId Zone;
        public float Charge = GameConfig.CollarSeconds;
        public float Reserve = GameConfig.CrewAirReserve;
        public float Timer;
        public BuiltObject Cage;
        public readonly List<Vector3> Path = new List<Vector3>();
        public readonly List<int> PathActions = new List<int>();  // 0 walk, 1 airlock to base, 2 airlock to surface, 3 hatch
        public ZoneId Goal;
        public bool HasTrip;
        public Transform Body, CollarRing;
        public Light CollarLed;
        public bool hasMove; public Vector3 moveTarget; public float moveSpeed;   // set by the 10 Hz AI, followed every frame
        public float orderCooldown;       // after a refused order: do not re-plan (and re-log) for a few seconds
        public bool amberNoted;
    }

    /// <summary>
    /// Ferals roam; trap one in a snare cage, fit a mood-dampener collar in the calm window (hold [E] 2.2 s),
    /// carry it to good air [Q], rouse it [E]. Crew breathe your air, need a charge every ~30 min (docks / [R]),
    /// do labour (main scrap source), and walk a zone/door graph: they cycle the airlock safely (never both
    /// doors open, never cycle you outside) and refuse crossings their air won't cover (monitor log only).
    /// </summary>
    public class SurvivorSystem : MonoBehaviour, ISaveable
    {
        public readonly List<Survivor> All = new List<Survivor>();
        public readonly List<BuiltObject> Cages = new List<BuiltObject>();
        public readonly List<BuiltObject> Docks = new List<BuiltObject>();
        public Survivor Carried;
        public float LabourMul = 1f;
        int crewNumber;
        float aiAcc;

        public int CrewCount { get { int c = 0; foreach (var s in All) if (s.State == SurvivorState.Crew) c++; return c; } }

        public void Init()
        {
            Game.Saveables.Add(this);
            var spawns = Game.World.FeralSpawns;
            for (int i = 0; i < 5; i++)
            {
                var p = spawns[i % spawns.Count] + new Vector3(i * 3f, 0, i * 2f);
                Spawn(i, p, i == 1 || i == 4);
            }
        }

        Survivor Spawn(int index, Vector3 p, bool hostile)
        {
            var go = new GameObject("Feral" + index);
            go.transform.position = Ground(p);
            var s = go.AddComponent<Survivor>();
            s.Index = index; s.Hostile = hostile;
            var body = new GameObject("Body").transform; body.SetParent(go.transform, false); s.Body = body;
            var skin = ProceduralMaterials.Get("skin"); var cloth = ProceduralMaterials.Get("cloth");
            var torso = BreathlessWorldBuilder.Prim(PrimitiveType.Capsule, body, "Torso", new Vector3(0, 1.1f, 0), new Vector3(0.42f, 0.45f, 0.28f), cloth, true);
            BreathlessWorldBuilder.Prim(PrimitiveType.Sphere, body, "Head", new Vector3(0, 1.62f, 0.04f), new Vector3(0.22f, 0.27f, 0.24f), skin);
            BreathlessWorldBuilder.Prim(PrimitiveType.Sphere, body, "EyeL", new Vector3(-0.05f, 1.66f, 0.15f), Vector3.one * 0.035f, ProceduralMaterials.Emissive(new Color(0.9f, 0.85f, 0.6f), 1.5f));
            BreathlessWorldBuilder.Prim(PrimitiveType.Sphere, body, "EyeR", new Vector3(0.05f, 1.66f, 0.15f), Vector3.one * 0.035f, ProceduralMaterials.Emissive(new Color(0.9f, 0.85f, 0.6f), 1.5f));
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.28f : 0.28f;
                BreathlessWorldBuilder.Prim(PrimitiveType.Capsule, body, "Arm", new Vector3(x, 1.05f, 0.05f), new Vector3(0.1f, 0.38f, 0.1f), skin, false, new Vector3(10f, 0, x * 20f));
                BreathlessWorldBuilder.Prim(PrimitiveType.Capsule, body, "Leg", new Vector3(x * 0.5f, 0.42f, 0), new Vector3(0.13f, 0.42f, 0.13f), cloth);
            }
            var ring = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, body, "Collar", new Vector3(0, 1.43f, 0), new Vector3(0.24f, 0.03f, 0.24f), ProceduralMaterials.Get("darkmetal"));
            ring.SetActive(false); s.CollarRing = ring.transform;
            s.CollarLed = BreathlessWorldBuilder.PointLight(ring.transform, new Vector3(0, 0, 1.2f), GameConfig.Cyan, 0.8f, 1.5f);
            var it = torso.AddComponent<Interactable>();
            it.PromptFn = () => Prompt(s);
            it.HoldSeconds = GameConfig.CollarFitSeconds;
            it.CanUse = () => s.State == SurvivorState.Trapped || s.State == SurvivorState.Sedated || s.State == SurvivorState.Crew;
            it.OnUse = () => Use(s);
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;   // moving colliders need a kinematic body
            foreach (var rr in go.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;   // crew keep full shadows
            All.Add(s);
            return s;
        }

        string Prompt(Survivor s)
        {
            switch (s.State)
            {
                case SurvivorState.Trapped: return s.Timer > 0 && IsThrashing(s) ? "Feral THRASHING - wait for the calm" : "Fit collar (hold [E], " + Game.State.collars + " collars)";
                case SurvivorState.Sedated: return Game.Atmos.Breathable(s.Zone) ? "Rouse (hold [E])  [Q] carry" : "Sedated - [Q] carry to good air";
                case SurvivorState.Crew: return s.Name + "  " + s.Job + " @ " + GameConfig.ZoneName(s.Site) + "  collar " + (s.Charge / GameConfig.CollarSeconds * 100f).ToString("0") + "%  [E] next job  [Z] site  hold [R] charge";
                case SurvivorState.Down: return s.Name + " is DOWN";
                default: return s.Hostile ? "Hostile feral" : "Skittish feral";
            }
        }

        bool IsThrashing(Survivor s) { int t = s.Cage != null ? s.Cage.Tier - 1 : 0; return s.Timer > GameConfig.CageCalm[t]; }

        void Use(Survivor s)
        {
            if (s.State == SurvivorState.Trapped)
            {
                if (IsThrashing(s)) { Game.Player.Hurt(8f, "claw"); Game.Toast("It claws your suit - wait for the calm"); return; }
                if (Game.State.collars <= 0) { Game.Toast("Craft a mood-dampener collar first (6 scrap)"); return; }
                Game.State.collars--;
                s.State = SurvivorState.Sedated; s.CollarRing.gameObject.SetActive(true); s.Cage = null;
                Game.Audio.PlayAt("collar", s.transform.position, 1f);
            }
            else if (s.State == SurvivorState.Sedated)
            {
                if (!Game.Atmos.Breathable(s.Zone)) { Game.Toast("Carry it to good air first"); return; }
                s.State = SurvivorState.Crew; s.Name = "CREW-" + (++crewNumber); s.Charge = GameConfig.CollarSeconds; s.Job = CrewJob.Follow;
                Game.Story.OnFirstCollar(s);
            }
            else if (s.State == SurvivorState.Crew)
            {
                s.Job = (CrewJob)(((int)s.Job + 1) % 5);
                if (s.Job == CrewJob.Labor) Order(s, s.Site);
            }
        }

        public void CycleSite(Survivor s)
        {
            ZoneId[] sites = { ZoneId.Bunker, ZoneId.Ark01, ZoneId.Ark02, ZoneId.Ark03, ZoneId.Mine };
            int i = System.Array.IndexOf(sites, s.Site);
            s.Site = sites[(i + 1) % sites.Length];
            Order(s, s.Site);
        }

        public void RegisterCage(BuiltObject c) { Cages.Add(c); }

        public void RegisterDock(BuiltObject d)
        {
            Docks.Add(d);
            Game.Power.SetConsumer("dock_" + d.Uid, GameConfig.DockWattsIdle, 1);
        }

        public int LabourersAt(ZoneId z)
        {
            int n = 0;
            foreach (var s in All) if (s.State == SurvivorState.Crew && s.Job == CrewJob.Labor && s.Zone == z && !s.HasTrip) n++;
            return n;
        }

        public void ToggleCarry()
        {
            if (Carried != null) { Carried.State = SurvivorState.Sedated; Carried.transform.position = Ground(Game.Player.transform.position + Game.Player.transform.forward * 1.2f); Carried = null; return; }
            var a = Game.Player.Aimed != null ? Game.Player.Aimed.GetComponentInParent<Survivor>() : null;
            if (a != null && a.State == SurvivorState.Sedated) { Carried = a; a.State = SurvivorState.Carried; }
        }

        public void HandCharge(Interactable aimed, float dt)
        {
            var s = aimed != null ? aimed.GetComponentInParent<Survivor>() : null;
            if (s != null && s.State == SurvivorState.Crew) s.Charge = Mathf.Min(GameConfig.CollarSeconds, s.Charge + GameConfig.HandChargeRate * dt);
        }

        public static Vector3 Ground(Vector3 p)
        {
            var z = Game.World.ZoneAt(p + Vector3.up);
            p.y = z == ZoneId.Surface ? BreathlessWorldBuilder.GroundHeight(p.x, p.z) : 0f;
            return p;
        }

        // ---------------- zone graph pathing ----------------
        static ZoneId[] Neighbours(ZoneId z)
        {
            switch (z)
            {
                case ZoneId.Bunker: return new[] { ZoneId.Airlock, ZoneId.Mine };
                case ZoneId.Airlock: return new[] { ZoneId.Bunker, ZoneId.Surface };
                case ZoneId.Mine: return new[] { ZoneId.Bunker };
                case ZoneId.Surface: return new[] { ZoneId.Airlock, ZoneId.Ark01, ZoneId.Ark02, ZoneId.Ark03 };
                default: return new[] { ZoneId.Surface };
            }
        }

        List<ZoneId> ZonePath(ZoneId from, ZoneId to)
        {
            var prev = new Dictionary<ZoneId, ZoneId>(); var q = new Queue<ZoneId>(); q.Enqueue(from); prev[from] = from;
            while (q.Count > 0)
            {
                var z = q.Dequeue(); if (z == to) break;
                foreach (var n in Neighbours(z)) if (!prev.ContainsKey(n)) { prev[n] = z; q.Enqueue(n); }
            }
            if (!prev.ContainsKey(to)) return null;
            var path = new List<ZoneId>(); for (var z = to; z != from; z = prev[z]) path.Insert(0, z);
            path.Insert(0, from);
            return path;
        }

        /// <summary>Plans a walk to another zone, or refuses with a reason in the monitor log.</summary>
        public bool Order(Survivor s, ZoneId target)
        {
            s.Path.Clear(); s.PathActions.Clear(); s.HasTrip = false;
            if (s.Zone == target) return true;
            var zp = ZonePath(s.Zone, target);
            if (zp == null) { Refuse(s, "no route"); return false; }
            var w = Game.World;
            float surfaceDist = 0f; Vector3 cur = s.transform.position;
            for (int i = 0; i < zp.Count - 1; i++)
            {
                ZoneId a = zp[i], b = zp[i + 1];
                if (b == ZoneId.Ark03 && w.Hatches[ZoneId.Ark03].Locked) { Refuse(s, "ARK-03 hatch sealed"); return false; }
                if (b == ZoneId.Ark02 && w.Hatches[ZoneId.Ark02].Locked) { Refuse(s, "ARK-02 hatch packed with soil"); return false; }
                if (b == ZoneId.Mine && Game.Dig.MineBlocked()) { Refuse(s, "a cave-in blocks the way"); return false; }
                if (a == ZoneId.Bunker && b == ZoneId.Airlock) { Add(s, w.AirlockInside, 0); Add(s, w.AirlockInside, 1); Add(s, w.AirlockChamber, 0); }
                else if (a == ZoneId.Airlock && b == ZoneId.Surface) { Add(s, w.AirlockChamber, 2); Add(s, w.AirlockOutside, 0); cur = w.AirlockOutside; }
                else if (a == ZoneId.Surface && b == ZoneId.Airlock)
                {
                    LanePoints(s, ref surfaceDist, cur, w.AirlockOutside, s.Zone);
                    Add(s, w.AirlockOutside, 2); Add(s, w.AirlockChamber, 0);
                }
                else if (a == ZoneId.Airlock && b == ZoneId.Bunker) { Add(s, w.AirlockChamber, 1); Add(s, w.AirlockInside, 0); Add(s, w.BunkerCenter, 0); }
                else if (a == ZoneId.Surface) { LanePoints(s, ref surfaceDist, cur, w.HatchOutside[b], b); Add(s, w.HatchOutside[b], 3); Add(s, w.Inside[b], 0); }
                else if (b == ZoneId.Surface) { Add(s, w.Inside[a], 0); Add(s, w.HatchOutside.ContainsKey(a) ? w.HatchOutside[a] : s.transform.position, 3); cur = w.HatchOutside[a]; }
                else if (b == ZoneId.Mine) { Add(s, w.HatchOutside[ZoneId.Mine], 3); Add(s, w.Inside[ZoneId.Mine], 0); }
                else if (a == ZoneId.Mine) { Add(s, w.Inside[ZoneId.Mine], 3); Add(s, w.HatchOutside[ZoneId.Mine], 0); }
            }
            float need = surfaceDist / GameConfig.CrewWalkSpeed * GameConfig.CrossingMargin + GameConfig.CrossingPad;
            if (surfaceDist > 0f && need > s.Reserve) { s.Path.Clear(); s.PathActions.Clear(); Refuse(s, "no air (needs " + need.ToString("0") + "s, has " + s.Reserve.ToString("0") + "s)"); return false; }
            s.Goal = target; s.HasTrip = true;
            return true;
        }

        void LanePoints(Survivor s, ref float dist, Vector3 from, Vector3 to, ZoneId ark)
        {
            List<Vector3> lane;
            var pts = new List<Vector3>();
            if (Game.World.Lanes.TryGetValue(ark, out lane)) pts.AddRange(lane);
            else pts.Add(to);
            if (Vector3.Distance(from, pts[0]) > Vector3.Distance(from, pts[pts.Count - 1])) pts.Reverse();
            Vector3 c = from;
            foreach (var p in pts) { dist += Vector3.Distance(c, p); c = p; Add(s, p, 0); }
        }

        static void Add(Survivor s, Vector3 p, int action) { s.Path.Add(p); s.PathActions.Add(action); }

        void Refuse(Survivor s, string why) { s.orderCooldown = 5f; Game.Log(s.Name + ": can't reach " + GameConfig.ZoneName(s.Site) + ": " + why); }

        // ---------------- update ----------------
        // Movement and cosmetics run every frame. Decisions (breathing, collar charge, path planning, dock seeking)
        // run at 10 Hz and only set a target for the per-frame mover.
        void Update()
        {
            if (!Game.SimRunning) return;
            float dt = Time.deltaTime;
            var player = Game.Player;
            if (Input.GetKeyDown(KeyCode.Z) && player.Aimed != null) { var a = player.Aimed.GetComponentInParent<Survivor>(); if (a != null && a.State == SurvivorState.Crew) CycleSite(a); }
            for (int i = 0; i < All.Count; i++) Motion(All[i], dt);
            aiAcc += dt;
            if (aiAcc < GameConfig.LogicStep) return;
            float step = aiAcc; aiAcc = 0f;
            Think(step);
        }

        void Motion(Survivor s, float dt)
        {
            if (s.State == SurvivorState.Carried)
            {
                s.transform.position = Game.Player.transform.position + Game.Player.transform.forward * 0.8f + Vector3.up * 0.3f;
                return;
            }
            if (s.State == SurvivorState.Trapped) { s.Body.localRotation = Quaternion.Euler(0, IsThrashing(s) ? Mathf.Sin(Time.time * 25f) * 25f : 0f, 0); return; }
            if (!s.hasMove) return;
            var p = s.transform.position; var flat = new Vector3(s.moveTarget.x - p.x, 0, s.moveTarget.z - p.z);
            float d = flat.magnitude;
            if (d > 0.05f)
            {
                var stepV = flat / d * Mathf.Min(d, s.moveSpeed * dt);
                s.transform.position = Ground(p + stepV);
                s.transform.rotation = Quaternion.Slerp(s.transform.rotation, Quaternion.LookRotation(flat), dt * 6f);
            }
        }

        void Think(float dt)
        {
            var player = Game.Player;
            float labourMul = 0f; int labourers = 0;
            for (int i = 0; i < All.Count; i++)
            {
                var s = All[i];
                s.hasMove = false;
                s.Zone = Game.World.ZoneAt(s.transform.position + Vector3.up);
                float dist = Vector3.Distance(s.transform.position, player.transform.position);
                switch (s.State)
                {
                    case SurvivorState.Roaming: Roam(s, dist, dt); break;
                    case SurvivorState.Fleeing:
                        Walk(s, s.transform.position + (s.transform.position - player.transform.position).normalized * 3f, 4.5f, dt);
                        s.Timer -= dt; if (s.Timer <= 0f) s.State = SurvivorState.Roaming; break;   // calms back down: no soft-lock
                    case SurvivorState.Trapped:
                        s.Timer -= dt;
                        if (s.Timer <= 0f) { s.State = SurvivorState.Fleeing; s.Timer = 20f; Game.Log("Monitor: a feral tore free of the cage."); }
                        break;
                    case SurvivorState.Crew: CrewTick(s, dist, dt); if (s.Job == CrewJob.Labor) { labourers++; labourMul += s.Charge / GameConfig.CollarSeconds < GameConfig.CollarRed ? GameConfig.RedWorkMul : 1f; } break;
                    case SurvivorState.Down:
                        s.Timer -= dt; s.Body.localRotation = Quaternion.Euler(80f, 0, 0);
                        if (s.Timer <= 0f) { s.State = SurvivorState.Crew; s.Body.localRotation = Quaternion.identity; } break;
                }
            }
            LabourMul = labourers > 0 ? labourMul / labourers : 1f;
        }

        bool CageOccupied(BuiltObject c)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Cage == c) return true;
            return false;
        }

        void Roam(Survivor s, float dist, float dt)
        {
            if (s.Hostile && dist < 14f)
            {
                Walk(s, Game.Player.transform.position, 3.4f, dt);
                if (dist < 1.4f) Game.Player.Hurt(GameConfig.HostileLungeSuit, "lunge");
                return;
            }
            if (!s.Hostile && dist < GameConfig.SkittishRadius) { s.State = SurvivorState.Fleeing; s.Timer = 6f; return; }
            foreach (var c in Cages)
            {
                if (c == null) continue;
                float cd = Vector3.Distance(c.transform.position, s.transform.position);
                if (cd < GameConfig.BaitRadius && Vector3.Distance(c.transform.position, Game.Player.transform.position) > 3f)
                {
                    Walk(s, c.transform.position, 2f, dt);
                    if (cd < 0.6f && !CageOccupied(c))
                    {
                        int t = c.Tier - 1;
                        s.State = SurvivorState.Trapped; s.Cage = c; s.Timer = GameConfig.CageThrash[t] + GameConfig.CageCalm[t];
                        Game.Audio.PlayAt("cage", c.transform.position, 1f);
                    }
                    return;
                }
            }
            Walk(s, s.transform.position + new Vector3(Mathf.Sin(Time.time * 0.13f + s.Index) * 5f, 0, Mathf.Cos(Time.time * 0.11f + s.Index * 2f) * 5f), 1.1f, dt);
        }

        void CrewTick(Survivor s, float dist, float dt)
        {
            float mul = s.Job == CrewJob.Labor ? GameConfig.LaborBreathMul : s.Job == CrewJob.Tend ? GameConfig.TendBreathMul : 1f;
            bool ok = Game.Atmos.Breathe(s.Zone, GameConfig.SurvivorO2Rest * mul, dt);
            s.Reserve = ok ? Mathf.Min(GameConfig.CrewAirReserve, s.Reserve + 5f * dt) : s.Reserve - dt;
            if (s.Reserve <= 0f) { s.State = SurvivorState.Down; s.Timer = 30f; s.Reserve = 10f; Game.Log(s.Name + " collapsed (no air)."); }
            s.orderCooldown -= dt;
            s.Charge -= dt;
            float frac = s.Charge / GameConfig.CollarSeconds;
            s.CollarLed.color = frac < GameConfig.CollarRed ? GameConfig.Danger : frac < GameConfig.CollarAmber ? GameConfig.Amber : GameConfig.Cyan;
            s.CollarLed.intensity = frac < GameConfig.CollarRed ? Mathf.PingPong(Time.time * 3f, 1f) : 0.8f;
            if (frac < GameConfig.CollarAmber && !s.amberNoted) { s.amberNoted = true; Game.Log(s.Name + ": collar under 25%."); }
            else if (frac > GameConfig.CollarAmber + 0.05f) s.amberNoted = false;
            if (s.Charge <= 0f)
            {
                s.State = Random.value < 0.5f && dist < 5f ? SurvivorState.Roaming : SurvivorState.Fleeing;
                s.Hostile = s.State == SurvivorState.Roaming; s.Timer = 20f; s.CollarRing.gameObject.SetActive(false);
                Game.State.relapses++; Game.State.crises++; Game.Log(s.Name + " RELAPSED. The collar is dead.");
                return;
            }
            // seek a powered dock in the same zone when low
            foreach (var d in Docks)
            {
                if (d == null || Game.World.ZoneAt(d.transform.position + Vector3.up) != s.Zone) continue;
                float dd = Vector3.Distance(d.transform.position, s.transform.position);
                bool charging = dd < 1.4f && Game.Power.Powered("dock_" + d.Uid);
                Game.Power.SetConsumer("dock_" + d.Uid, charging ? GameConfig.DockWattsCharging : GameConfig.DockWattsIdle, 1);
                if (frac < GameConfig.DockSeekBelow && !s.HasTrip) { Walk(s, d.transform.position, GameConfig.CrewWalkSpeed, dt); if (charging) s.Charge = Mathf.Min(GameConfig.CollarSeconds, s.Charge + GameConfig.DockChargeRate * dt); return; }
            }
            if (s.HasTrip) { FollowPath(s, dt); return; }
            if (s.Job == CrewJob.Follow)
            {
                if (s.Zone != Game.Player.Zone && Game.Player.Zone != ZoneId.Airlock) { if (s.orderCooldown <= 0f) Order(s, Game.Player.Zone); }
                else if (dist > 2.5f) Walk(s, Game.Player.transform.position, GameConfig.CrewWalkSpeed, dt);
            }
            else if (s.Job == CrewJob.Labor)
            {
                if (s.Zone != s.Site) { if (s.orderCooldown > 0f) return; Order(s, s.Site); s.Job = s.HasTrip ? CrewJob.Labor : CrewJob.Wander; return; }
                Vector3 bench; if (Game.World.BenchPos.TryGetValue(s.Zone, out bench)) Walk(s, bench + new Vector3(0, 0, -1.2f), GameConfig.CrewWalkSpeed, dt);
            }
            else if (s.Job == CrewJob.Tend)
            {
                Walk(s, Game.World.PlantPos + new Vector3(1.2f, 0, 0), GameConfig.CrewWalkSpeed, dt);
                if (s.Zone == ZoneId.Bunker) Game.Atmos.PlantHealth = Mathf.Min(1f, Game.Atmos.PlantHealth + 0.002f * dt);
            }
            else if (s.Job == CrewJob.Haul)
            {
                if (s.Zone == ZoneId.Mine && Random.value < dt / 40f) Game.State.ore++;
                if (s.Zone != ZoneId.Mine && s.orderCooldown <= 0f && !Game.Dig.MineBlocked()) Order(s, ZoneId.Mine);
            }
            else Walk(s, s.transform.position + new Vector3(Mathf.Sin(Time.time * 0.2f + s.Index), 0, Mathf.Cos(Time.time * 0.17f + s.Index)), 0.8f, dt);
        }

        void FollowPath(Survivor s, float dt)
        {
            if (s.Path.Count == 0) { s.HasTrip = false; return; }
            var lockCtl = Game.World.Airlock;
            int act = s.PathActions[0];
            if (act == 1 || act == 2)
            {
                bool toBase = act == 1;
                // never cycle the player outside: if the player is in the chamber, the cycle is theirs
                if (Game.Player.Zone == ZoneId.Airlock && s.Job != CrewJob.Follow) return;
                if (toBase ? lockCtl.OpenToBase : lockCtl.OpenToSurface) { Pop(s); return; }
                lockCtl.Cycle(toBase, s);   // waits (returns false) while the lock is busy: crew take turns
                return;
            }
            if (act == 3)
            {
                Door hatch = null;
                foreach (var h in Game.World.Hatches.Values) if (Vector3.Distance(h.transform.position, s.transform.position) < 4f) hatch = h;
                if (hatch != null && !hatch.IsOpen) { hatch.TryOpen(); return; }
                if (hatch != null && hatch.IsOpen && Vector3.Distance(s.transform.position, s.Path[0]) < 0.6f) StartCoroutineClose(hatch);
            }
            if (Walk(s, s.Path[0], GameConfig.CrewWalkSpeed, dt) < 0.5f) Pop(s);
            if (s.Zone == ZoneId.Surface && s.Reserve < 6f) { Order(s, ZoneId.Bunker); Game.Log(s.Name + " turned back (air)."); }
        }

        void StartCoroutineClose(Door d) { StartCoroutine(CloseLater(d)); }

        System.Collections.IEnumerator CloseLater(Door d) { yield return new WaitForSeconds(2.5f); d.Close(); }

        static void Pop(Survivor s)
        {
            s.Path.RemoveAt(0); s.PathActions.RemoveAt(0);
            if (s.Path.Count == 0) s.HasTrip = false;
        }

        /// <summary>Sets the survivor's walk target for the per-frame mover. Returns the flat distance to it.</summary>
        float Walk(Survivor s, Vector3 target, float speed, float dt)
        {
            var p = s.transform.position;
            s.hasMove = true; s.moveTarget = target; s.moveSpeed = speed;
            return new Vector3(target.x - p.x, 0, target.z - p.z).magnitude;
        }

        public void KnockDown(Bounds footprint)
        {
            foreach (var s in All) if (s.State == SurvivorState.Crew && footprint.Contains(s.transform.position + Vector3.up)) { s.State = SurvivorState.Down; s.Timer = 40f; Game.Log(s.Name + " is DOWN under the cave-in."); }
        }

        public void WriteSave(SaveData d)
        {
            foreach (var s in All)
            {
                var p = s.transform.position;
                d.survivors.Add(new SurvivorSave { index = s.Index, state = (int)(s.State == SurvivorState.Carried ? SurvivorState.Sedated : s.State), job = (int)s.Job, site = (int)s.Site, zone = (int)s.Zone, goalZone = (int)s.Goal, px = p.x, py = p.y, pz = p.z, charge = s.Charge, reserve = s.Reserve, hostile = s.Hostile, hasTrip = s.HasTrip, name = s.Name });
            }
        }

        public void ReadSave(SaveData d)
        {
            foreach (var r in d.survivors)
            {
                var s = All.Find(x => x.Index == r.index); if (s == null) continue;
                s.State = (SurvivorState)r.state; s.Job = (CrewJob)r.job; s.Site = (ZoneId)r.site; s.Charge = r.charge; s.Reserve = r.reserve; s.Hostile = r.hostile; s.Name = r.name;
                s.transform.position = new Vector3(r.px, r.py, r.pz);
                s.Zone = (ZoneId)r.zone;
                if (s.State == SurvivorState.Trapped) s.State = SurvivorState.Roaming;
                s.CollarRing.gameObject.SetActive(s.State == SurvivorState.Crew || s.State == SurvivorState.Sedated || s.State == SurvivorState.Down);
                if (s.State == SurvivorState.Crew) crewNumber++;
                if (r.hasTrip) Order(s, (ZoneId)r.goalZone);   // re-plan from where they stand
            }
        }
    }
}
