using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// Suit air, LUCID, world props (pod locker, omni-tool, hatches, airlock panels), the 10-step objective chain
    /// ending at BREATHING ROOM (300 s hold, lapses bleed back at 2x), death/win, and four skippable in-engine
    /// cutscenes (letterbox, subtitles, fades, title cards; once per save; Settings toggle; [Space]/[Esc] skips).
    /// </summary>
    public class ObjectiveAndCutsceneSystem : MonoBehaviour, ISaveable
    {
        public static readonly string[] Steps =
        {
            "FIND SHELTER - reach the bunker airlock and cycle in",
            "Wake LUCID",
            "Keep the oxygen plant watered",
            "Scan the broken pump and place a gas pump",
            "Reach ARK-01",
            "Collar a survivor",
            "Reach ARK-02",
            "Reach ARK-03",
            "Get the ARK-03 feed live",
            "BREATHING ROOM - hold 300 s (feed live, 2+ crew, O2 >= 19%, CO2 < 2%)"
        };
        public int Objective;
        public float HoldTimer;
        public bool InCutscene;
        public float Letterbox;       // 0..1
        public float Fade;            // 0..1 black
        public string Subtitle = "";
        public string TitleCard = "";
        bool skip;
        GameObject orb;
        float objAcc;

        public string ObjectiveText { get { return Objective < Steps.Length ? (Objective + 1) + "/10  " + Steps[Objective] : "Free play"; } }

        public void Init()
        {
            Game.Saveables.Add(this);
            var w = Game.World;
            // LUCID orb
            orb = BreathlessWorldBuilder.Prim(PrimitiveType.Sphere, null, "LUCID", w.OrbPos, Vector3.one * 0.35f, ProceduralMaterials.Emissive(GameConfig.Cyan, 0.4f), true);
            orb.AddComponent<Bobber>();
            var oi = orb.AddComponent<Interactable>();
            oi.PromptFn = () => Game.State.lucidAwake ? "LUCID (awake)" : "Wake LUCID (hold [E])";
            oi.HoldSeconds = 1.5f;
            oi.CanUse = () => !Game.State.lucidAwake;
            oi.OnUse = () => { Game.State.lucidAwake = true; WakeOrbFx(); Game.Log("LUCID: You took your time. The air in here is old. Water the plant.", true); Game.Audio.Play("chime", 0.8f); };
            // pod locker + flight log
            var locker = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "PodLocker", w.PodPos + new Vector3(-2.2f, -0.4f, -1f), new Vector3(0.6f, 1f, 0.4f), ProceduralMaterials.Get("darkmetal"), true);
            var li = locker.AddComponent<Interactable>();
            li.PromptFn = () => Game.State.Flag("locker") ? "Pod locker (empty)" : "Open pod locker";
            li.CanUse = () => !Game.State.Flag("locker");
            li.OnUse = () => { Game.State.Once("locker"); Game.State.scrap += GameConfig.PodLockerScrap; Game.Toast("+" + GameConfig.PodLockerScrap + " scrap"); };
            var log = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "FlightLog", w.PodPos + new Vector3(-1.6f, -0.6f, 1.4f), new Vector3(0.3f, 0.05f, 0.2f), ProceduralMaterials.Emissive(GameConfig.Amber, 2f), true);
            var fi = log.AddComponent<Interactable>();
            fi.Prompt = "Read flight log";
            fi.OnUse = () => Game.Toast("FLIGHT LOG: ...teleporter test 01... bubble... no aging... shuttle launch... surface air 4%. Find an ARK.", 7f);
            // omni-tool in ARK-01
            var tool = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "OmniTool", w.Inside[ZoneId.Ark01] + new Vector3(0, 1f, 2f), new Vector3(0.5f, 0.2f, 0.2f), ProceduralMaterials.Emissive(GameConfig.Cyan, 3f), true);
            tool.AddComponent<Spinner>();
            var ti = tool.AddComponent<Interactable>();
            ti.Prompt = "Take the omni-tool";
            ti.OnUse = () => { Game.State.omniTool = true; tool.SetActive(false); Game.Toast("Omni-tool: hold [LMB] to dig, faster [F] scans"); };
            var laser = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, null, "DigLaser", w.Inside[ZoneId.Ark03] + new Vector3(4f, 1f, -3f), new Vector3(0.15f, 0.4f, 0.15f), ProceduralMaterials.Emissive(GameConfig.Danger, 3f), true);
            var di = laser.AddComponent<Interactable>();
            di.Prompt = "Take LUCID's dig-laser";
            di.OnUse = () => { Game.State.digLaser = true; laser.SetActive(false); Game.Toast("Dig-laser fitted: hard rock is diggable"); };
            // hatches
            w.Hatches[ZoneId.Ark02].Locked = true; w.Hatches[ZoneId.Ark02].LockedReason = "Packed with soil - dig it clear (omni-tool)";
            w.Hatches[ZoneId.Ark03].Locked = true; w.Hatches[ZoneId.Ark03].LockedReason = "Dead blast door - jury-rig the cradle (4 scrap)";
            foreach (var kv in w.Hatches) HatchPanel(kv.Key, kv.Value);
            AirlockPanel(w.AirlockOutside + new Vector3(2.4f, 1.3f, 1.8f), false, "Call lock / cycle OUT side");
            AirlockPanel(w.AirlockChamber + new Vector3(1.9f, 1.3f, 0f), true, "Chamber: [E] cycle IN  [G] cycle OUT");
            AirlockPanel(w.AirlockInside + new Vector3(2.4f, 1.3f, -2f), true, "Enter lock (cycle to base side)");
        }

        void WakeOrbFx()
        {
            orb.GetComponent<Renderer>().sharedMaterial = ProceduralMaterials.Emissive(GameConfig.Cyan, 4f);
            BreathlessWorldBuilder.PointLight(orb.transform, Vector3.zero, GameConfig.Cyan, 1.5f, 5f);
        }

        void HatchPanel(ZoneId id, Door d)
        {
            var it = d.Panel.gameObject.AddComponent<Interactable>();
            it.HoldSeconds = 0f;
            it.PromptFn = () => d.Locked ? d.Label + ": " + d.LockedReason : (d.WantOpen ? "Close " : "Open ") + d.Label;
            it.OnUse = () =>
            {
                if (d.Locked)
                {
                    if (id == ZoneId.Ark02 && Game.State.omniTool) { d.Locked = false; Game.Toast("Hatch dug clear"); }
                    else if (id == ZoneId.Ark03 && Game.Spend(4)) { d.Locked = false; Game.Toast("Blast door cradle jury-rigged"); }
                    else Game.Toast(d.LockedReason);
                    return;
                }
                if (d.WantOpen) d.Close(); else d.TryOpen();
            };
        }

        void AirlockPanel(Vector3 pos, bool toBase, string label)
        {
            var p = BreathlessWorldBuilder.Prim(PrimitiveType.Cube, null, "LockPanel", pos, new Vector3(0.1f, 0.4f, 0.3f), ProceduralMaterials.Emissive(GameConfig.Amber, 2.5f), true);
            var it = p.AddComponent<Interactable>();
            var a = Game.World.Airlock;
            it.PromptFn = () => label + (a.Busy ? "  (cycling...)" : "");
            it.OnUse = () => a.Cycle(toBase, Game.Player);
            it.AltPromptFn = () => "[G] cycle OUT";
            it.OnAlt = () => a.Cycle(false, Game.Player);
        }

        public void BeginNewGame()
        {
            Game.Flow = FlowState.Playing;
            Game.State.scrap = 0;
            if (Game.Settings.cutscenes) StartCoroutine(Opening());
        }

        // ---------------- life support for the player ----------------
        void Update()
        {
            if (InCutscene && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Escape))) skip = true;
            if (!Game.SimRunning) return;
            float dt = Time.deltaTime;
            var p = Game.Player; var s = Game.State;
            bool ok = Game.Atmos.Breathe(p.Zone, GameConfig.PlayerO2Use, dt) && !p.Submerged;
            if (ok) s.suit = Mathf.Min(100f, s.suit + GameConfig.SuitRefillPerSecond * dt);
            else
            {
                float secs = s.emergencyBottle ? GameConfig.SuitSecondsBottle : GameConfig.SuitSecondsBare;
                float mul = (p.Sprinting ? GameConfig.SprintSuitMul : 1f) * (p.Submerged ? GameConfig.SubmergedSuitMul : 1f);
                s.suit -= 100f / secs * mul * dt;
                if (Game.Atmos.Get(p.Zone).CO2Pct > GameConfig.LethalCO2) s.suit -= 2f * dt;
            }
            if (s.suit <= 0f) { Die(p.Submerged ? "You drowned in the dig." : "Your suit ran out of air."); return; }
            if (Game.Atmos.FireLevel > 0f && Input.GetKey(KeyCode.E) && p.Zone == ZoneId.Bunker && Vector3.Distance(p.transform.position, Game.Atmos.FirePos) < 4f && Input.GetKeyDown(KeyCode.E)) Game.Atmos.Douse();
            objAcc += dt;                                    // objective conditions: 5 Hz
            if (objAcc >= GameConfig.SlowStep) { Objectives(objAcc); objAcc = 0f; }
        }

        void Objectives(float dt)
        {
            var p = Game.Player; var s = Game.State;
            bool done = false;
            switch (Objective)
            {
                case 0: done = p.Zone == ZoneId.Bunker; if (done) s.emergencyBottle = false; break;
                case 1: done = s.lucidAwake; break;
                case 2: done = s.Flag("watered"); break;
                case 3: done = Game.Building.Count("gas_pump") > 0; break;
                case 4: done = p.Zone == ZoneId.Ark01; break;
                case 5: done = Game.Crew.CrewCount > 0; break;
                case 6: done = p.Zone == ZoneId.Ark02; break;
                case 7: done = p.Zone == ZoneId.Ark03; break;
                case 8: done = Game.Power.FeedLive; if (done && Game.Settings.cutscenes && s.Once("cs_feed")) StartCoroutine(FirstFeed()); break;
                case 9:
                    var b = Game.Atmos.Get(ZoneId.Bunker);
                    bool hold = Game.Power.FeedLive && Game.Crew.CrewCount >= GameConfig.BreathingRoomCrew && b.O2Pct >= GameConfig.BreathingRoomO2 && b.CO2Pct < GameConfig.BreathingRoomCO2;
                    HoldTimer = Mathf.Clamp(HoldTimer + (hold ? dt : -2f * dt), 0f, GameConfig.BreathingRoomHold);   // lapses bleed back at 2x
                    done = HoldTimer >= GameConfig.BreathingRoomHold;
                    if (done) Win();
                    break;
            }
            if (done && Objective < Steps.Length)
            {
                Objective++;
                Game.Audio.Play("chime", 0.6f);
                if (Objective < Steps.Length && Game.Settings.objectiveStrip) Game.Toast("NEW OBJECTIVE: " + Steps[Objective], 5f);
                SaveSystem.Save();
            }
        }

        public void Die(string why)
        {
            if (Game.State.dead) return;
            Game.State.dead = true; Game.State.deathReason = why; Game.Flow = FlowState.Dead;
            Game.Audio.Play("alarm", 0.8f);
        }

        void Win()
        {
            if (Game.State.won) return;
            Game.State.won = true;
            if (Game.Settings.cutscenes && Game.State.Once("cs_end")) StartCoroutine(Ending());
            else Game.Flow = FlowState.Won;
            Game.Audio.Play("win", 1f);
        }

        public void OnFirstCollar(Survivor s)
        {
            if (Game.Settings.cutscenes && Game.State.Once("cs_collar")) StartCoroutine(FirstCollar(s));
        }

        // ---------------- cutscenes ----------------
        IEnumerator Begin()
        {
            InCutscene = true; skip = false; Game.Flow = FlowState.Cutscene; Game.Player.SetCameraDetached(true);
            for (float t = 0; t < 1f; t += Time.deltaTime * 2f) { Letterbox = t; yield return null; }
            Letterbox = 1f;
        }

        IEnumerator End(FlowState after)
        {
            for (float t = 1; t > 0f; t -= Time.deltaTime * 2f) { Letterbox = t; yield return null; }
            Letterbox = 0f; Subtitle = ""; TitleCard = ""; Fade = 0f;
            Game.Player.SetCameraDetached(false); InCutscene = false; Game.Flow = after;
        }

        IEnumerator Shot(Vector3 fromPos, Vector3 toPos, Vector3 lookFrom, Vector3 lookTo, float seconds, string subtitle)
        {
            Subtitle = subtitle;
            var cam = Game.Player.Cam.transform;
            for (float t = 0; t < seconds && !skip; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                cam.position = Vector3.Lerp(fromPos, toPos, k);
                cam.rotation = Quaternion.LookRotation(Vector3.Lerp(lookFrom, lookTo, k) - cam.position);
                yield return null;
            }
        }

        IEnumerator Opening()
        {
            Game.State.Once("cs_open");
            yield return Begin();
            var w = Game.World;
            var falling = Instantiate(w.Pod.gameObject);
            w.Pod.gameObject.SetActive(false);
            var key = BreathlessWorldBuilder.PointLight(falling.transform, new Vector3(0, 3f, 0), new Color(1f, 0.6f, 0.3f), 12f, 40f);  // key light: keeps the falling pod readable
            key.name = "PodKeyLight";
            Game.Boot.Color.postExposure.Override(0.9f);
            Vector3 sky = w.PodPos + new Vector3(-80f, 70f, -60f);
            for (float t = 0; t < 4f && !skip; t += Time.deltaTime)
            {
                float k = t / 4f; falling.transform.position = Vector3.Lerp(sky, w.PodPos, k * k);
                Subtitle = "ESCAPE POD 01 - re-entry";
                var cam = Game.Player.Cam.transform; cam.position = w.PodPos + new Vector3(18f, 6f, -22f); cam.LookAt(falling.transform.position);
                yield return null;
            }
            Destroy(falling); w.Pod.gameObject.SetActive(true);
            Game.Audio.Play("collapse", 1f);
            Fade = 1f; Subtitle = "";
            yield return new WaitForSeconds(skip ? 0f : 1.2f);
            Game.Boot.Color.postExposure.Override(0.3f);
            var eye = Game.Player.Head.position;
            for (float t = 1; t > 0f; t -= Time.deltaTime * 0.7f) { Fade = t; if (skip) break; Game.Player.Cam.transform.position = eye; Game.Player.Cam.transform.rotation = Quaternion.Euler(-10f, Game.Player.Yaw + 40f, 20f * t); yield return null; }
            Fade = 0f;
            yield return Shot(eye, eye, eye + new Vector3(10f, 0, 3f), new Vector3(0, 4f, 27f), 3f, "LUCID (static): ...suit air low. Strobe ahead. Bunker.");
            TitleCard = "FIND SHELTER";
            for (float t = 0; t < 1.6f && !skip; t += Time.deltaTime) yield return null;
            yield return End(FlowState.Playing);
        }

        IEnumerator FirstCollar(Survivor s)
        {
            yield return Begin();
            var c = s.transform.position + Vector3.up * 1.4f;
            for (float t = 0; t < 5f && !skip; t += Time.deltaTime)
            {
                float a = t * 0.5f; var cam = Game.Player.Cam.transform;
                cam.position = c + new Vector3(Mathf.Sin(a) * 2.2f, 0.3f, Mathf.Cos(a) * 2.2f); cam.LookAt(c);
                Subtitle = t < 2.5f ? "LUCID: The collar takes the edge off. Not forever." : "LUCID: Thirty minutes a charge. Keep it fed, or it remembers what it is.";
                yield return null;
            }
            yield return End(FlowState.Playing);
        }

        IEnumerator FirstFeed()
        {
            yield return Begin();
            var w = Game.World;
            yield return Shot(w.TurbinePos + new Vector3(6f, 3f, -6f), w.TurbinePos + new Vector3(3f, 2.5f, -4f), w.TurbinePos + Vector3.up * 2f, w.TurbinePos + Vector3.up * 2f, 2.5f, "ARK-03 turbine: 480 W");
            for (int i = 0; i < w.Pylons.Length && !skip; i++)
                yield return Shot(w.Pylons[i] + new Vector3(-8f, 6f, -6f), w.Pylons[i] + new Vector3(-6f, 7f, -4f), w.Pylons[i] + Vector3.up * 7f, w.Pylons[i] + Vector3.up * 7f, 0.6f, "Mast " + (i + 1) + " live");
            Subtitle = "ARK-03 FEED";
            yield return End(FlowState.Playing);
        }

        IEnumerator Ending()
        {
            yield return Begin();
            var a = Game.World.AirlockOutside;
            yield return Shot(a + new Vector3(0, 2f, -4f), a + new Vector3(0, 30f, -40f), a + Vector3.up * 2f, a + new Vector3(0, 2f, 15f), 6f, "");
            TitleCard = "BREATHING ROOM";
            for (float t = 0; t < 2.5f && !skip; t += Time.deltaTime) { Fade = t / 2.5f; yield return null; }
            yield return End(FlowState.Won);
        }

        public void WriteSave(SaveData d) { d.objective = Objective; d.holdTimer = HoldTimer; }

        public void ReadSave(SaveData d)
        {
            Objective = Mathf.Clamp(d.objective, 0, Steps.Length); HoldTimer = d.holdTimer;
            if (Game.State.lucidAwake) WakeOrbFx();
            if (Game.State.Flag("ark02open")) Game.World.Hatches[ZoneId.Ark02].Locked = false;
            if (Objective > 6) Game.World.Hatches[ZoneId.Ark02].Locked = false;
            if (Objective > 7) Game.World.Hatches[ZoneId.Ark03].Locked = false;
        }
    }
}
