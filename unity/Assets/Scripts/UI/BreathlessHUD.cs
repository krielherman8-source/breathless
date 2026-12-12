using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>OnGUI HUD: bars, objective strip, prompts, build menu with T1-T5 picker, craft/job board, monitor
    /// log, settings (High/Ultra/Ultra+, sensitivity, FOV, volumes, cutscenes, save export/import), help, title,
    /// death and win screens, cutscene letterbox/subtitles/fades.</summary>
    public class BreathlessHUD : MonoBehaviour
    {
        class ToastMsg { public string text; public float until; }
        readonly List<ToastMsg> toasts = new List<ToastMsg>();
        bool help, settings, craft, log;
        string importMsg = "";
        GUIStyle label, big, title, box, small;
        Texture2D white;

        public bool CursorNeeded { get { return settings || craft || (Game.Flow == FlowState.Won && !keepPlaying) || Game.Flow != FlowState.Playing && Game.Flow != FlowState.Won; } }

        public void Init()
        {
            white = Texture2D.whiteTexture;
        }

        public void Toast(string text, float seconds) { toasts.Add(new ToastMsg { text = text, until = Time.time + seconds }); if (toasts.Count > 4) toasts.RemoveAt(0); }

        public void OpenCraft() { craft = true; }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.H)) help = !help;
            if (Input.GetKeyDown(KeyCode.L)) log = !log;
            if (Input.GetKeyDown(KeyCode.Escape) && !Game.Story.InCutscene)
            {
                if (craft) craft = false;
                else if (Game.Flow == FlowState.Playing || Game.Flow == FlowState.Won) { settings = !settings; }
            }
            Time.timeScale = settings && Game.Flow == FlowState.Playing ? 0f : 1f;
        }

        void Styles()
        {
            if (label != null) return;
            int s = Mathf.Max(12, Screen.height / 52);
            label = new GUIStyle(GUI.skin.label) { fontSize = s, richText = true };
            label.normal.textColor = new Color(0.85f, 0.97f, 1f);
            small = new GUIStyle(label) { fontSize = Mathf.Max(10, s - 3) };
            big = new GUIStyle(label) { fontSize = s * 2, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            title = new GUIStyle(big) { fontSize = s * 4 };
            box = new GUIStyle(GUI.skin.box);
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void Bar(float x, float y, string name, float v, float max, Color c, string text)
        {
            Fill(new Rect(x, y, 220, 18), new Color(0, 0, 0, 0.55f));
            Fill(new Rect(x + 2, y + 2, 216 * Mathf.Clamp01(v / max), 14), c);
            GUI.Label(new Rect(x + 226, y - 3, 320, 24), name + " " + text, small);
        }

        void OnGUI()
        {
            Styles();
            var st = Game.Story;
            if (Game.Flow == FlowState.Title) { TitleScreen(); return; }
            if (st.Letterbox > 0f || st.Fade > 0f) Cinematic(st);
            if (Game.Flow == FlowState.Cutscene) return;
            if (Game.Flow == FlowState.Dead) { DeathScreen(); return; }
            Hud();
            if (Game.Flow == FlowState.Won && !settings) WinCard();
            if (settings) Settings();
            if (craft) Craft();
            if (help) Help();
        }

        void Cinematic(ObjectiveAndCutsceneSystem st)
        {
            float h = Screen.height * 0.12f * st.Letterbox;
            Fill(new Rect(0, 0, Screen.width, h), Color.black); Fill(new Rect(0, Screen.height - h, Screen.width, h), Color.black);
            if (st.Fade > 0f) Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, st.Fade));
            if (!string.IsNullOrEmpty(st.Subtitle)) GUI.Label(new Rect(0, Screen.height - h - 60, Screen.width, 50), st.Subtitle, big);
            if (!string.IsNullOrEmpty(st.TitleCard)) GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 100), st.TitleCard, title);
            GUI.Label(new Rect(Screen.width - 220, 10, 210, 30), "[Space]/[Esc] skip", small);
        }

        void Hud()
        {
            var p = Game.Player; var s = Game.State; var z = Game.Atmos.Get(p.Zone);
            Bar(20, 20, "SUIT", s.suit, 100, s.suit < 25 ? GameConfig.Danger : GameConfig.Cyan, s.suit.ToString("0") + "%" + (s.emergencyBottle ? " (pod bottle)" : ""));
            Bar(20, 44, "O2", z.O2Pct, 30, z.O2Pct < 16 ? GameConfig.Danger : new Color(0.4f, 0.9f, 1f), z.O2Pct.ToString("0.0") + "%  " + GameConfig.ZoneName(p.Zone));
            Bar(20, 68, "CO2", z.CO2Pct, 6, z.CO2Pct > 2.5f ? GameConfig.Amber : new Color(0.7f, 0.7f, 0.7f), z.CO2Pct.ToString("0.00") + "%");
            Bar(20, 92, "POWER", Game.Power.Supply, Mathf.Max(1f, Game.Power.Demand), Game.Power.FeedLive ? GameConfig.Cyan : GameConfig.Amber, Game.Power.Supply.ToString("0") + " / " + Game.Power.Demand.ToString("0") + " W" + (Game.Power.FeedLive ? "  ARK-03 FEED" : ""));
            GUI.Label(new Rect(20, 116, 700, 24), "Scrap " + s.scrap + "   Ore " + s.ore + "   Briquettes " + s.briquettes + "   Collars " + s.collars + "   Patches " + s.wallPatches + "   Hose " + s.hoseReels + "   Chips " + s.controlChips, small);
            if (Game.Settings.objectiveStrip)
            {
                string t = st().ObjectiveText + (st().Objective == 9 ? "   " + st().HoldTimer.ToString("0") + " / 300 s" : "");
                Fill(new Rect(Screen.width / 2 - 360, 12, 720, 30), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(Screen.width / 2 - 350, 14, 700, 28), t, label);
            }
            float ty = 60;
            toasts.RemoveAll(m => Time.time > m.until);
            foreach (var m in toasts) { GUI.Label(new Rect(Screen.width / 2 - 350, ty, 700, 26), m.text, label); ty += 26; }
            // crosshair + prompt + hold ring
            Fill(new Rect(Screen.width / 2 - 2, Screen.height / 2 - 2, 4, 4), new Color(1, 1, 1, 0.8f));
            if (p.Aimed != null && !Game.Building.BuildMode)
            {
                string pr = p.Aimed.GetPrompt(); string alt = p.Aimed.GetAltPrompt();
                GUI.Label(new Rect(Screen.width / 2 + 20, Screen.height / 2 + 10, 700, 26), (p.Aimed.Usable() ? "[E] " : "") + pr, label);
                if (alt != null) GUI.Label(new Rect(Screen.width / 2 + 20, Screen.height / 2 + 36, 600, 26), alt, small);
            }
            float hold = Mathf.Max(p.HoldProgress, Game.Dig.DigProgress);
            if (hold > 0f) { Fill(new Rect(Screen.width / 2 - 60, Screen.height / 2 + 70, 120, 6), new Color(0, 0, 0, 0.5f)); Fill(new Rect(Screen.width / 2 - 60, Screen.height / 2 + 70, 120 * hold, 6), GameConfig.Cyan); }
            if (Game.Building.BuildMode) BuildMenu();
            if (log) MonitorLog();
            GUI.Label(new Rect(20, Screen.height - 30, 600, 24), "[H] help   [L] monitor log   [B] build   [Esc] settings   v" + GameConfig.Version, small);
        }

        static ObjectiveAndCutsceneSystem st() { return Game.Story; }

        void BuildMenu()
        {
            var b = Game.Building;
            float x = Screen.width - 380, y = 160;
            Fill(new Rect(x - 10, y - 10, 370, 40 + b.Placeables.Count * 24 + 70), new Color(0, 0.05f, 0.08f, 0.7f));
            GUI.Label(new Rect(x, y - 6, 360, 24), "BUILD  (wheel: object, 1-5: tier, R rotate, LMB place)", small);
            for (int i = 0; i < b.Placeables.Count; i++)
            {
                var bp = b.Placeables[i]; int un = b.UnlockedTier(bp);
                string line = (i == b.Selected ? "> " : "  ") + bp.Name + (un == 0 ? "  (scan to unlock)" : "  " + b.CostUpTo(bp, b.SelectedTier) + " scrap");
                var o = GUI.color; GUI.color = un == 0 ? new Color(1, 1, 1, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x, y + 20 + i * 24, 350, 22), line, small)) b.Selected = i;
                GUI.color = o;
            }
            var sel = b.Placeables[b.Selected]; int unlocked = b.UnlockedTier(sel);
            float ty = y + 30 + b.Placeables.Count * 24;
            for (int t = 1; t <= 5; t++)
            {
                bool ok = t <= sel.MaxTier && t <= unlocked;
                GUI.enabled = ok;   // locked tiers greyed out
                if (GUI.Toggle(new Rect(x + (t - 1) * 68, ty, 64, 24), b.SelectedTier == t, "T" + t, "Button")) b.SelectedTier = t;
                GUI.enabled = true;
            }
            GUI.Label(new Rect(x, ty + 28, 350, 24), b.GhostValid ? "<color=#40F0FF>VALID - click to place</color>" : "<color=#FF4030>" + b.GhostReason + "</color>", small);
        }

        void MonitorLog()
        {
            float x = 20, y = 150;
            Fill(new Rect(x - 6, y - 6, 560, 20 + 14 * 20), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(x, y - 4, 540, 22), "MONITOR / LUCID LOG", small);
            int start = Mathf.Max(0, Game.MonitorLog.Count - 13);
            for (int i = start; i < Game.MonitorLog.Count; i++)
            {
                var l = Game.MonitorLog[i];
                GUI.Label(new Rect(x, y + 18 + (i - start) * 20, 540, 22), (l.lucid ? "<color=#40F0FF>" : "") + Mathf.FloorToInt(l.time / 60f) + ":" + ((int)l.time % 60).ToString("00") + "  " + l.text + (l.lucid ? "</color>" : ""), small);
            }
        }

        void Craft()
        {
            var b = Game.Building;
            var r = new Rect(Screen.width / 2 - 330, Screen.height / 2 - 230, 660, 460);
            Fill(r, new Color(0, 0.04f, 0.07f, 0.9f));
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label("WORKBENCH T" + b.Bench.Tier + "  -  queue " + b.Queue.Count + "/" + GameConfig.CraftQueueSize, label);
            foreach (var rc in b.Recipes)
            {
                bool locked = rc.Unlock != null && !Game.State.unlocked.Contains(rc.Unlock) || b.Bench.Tier < rc.BenchTier;
                GUI.enabled = !locked;
                if (GUILayout.Button(rc.Name + "   " + (rc.Scrap > 0 ? rc.Scrap + " scrap " : "") + (rc.Ore > 0 ? rc.Ore + " ore " : "") + rc.Seconds + " s" + (locked ? "  (locked)" : ""))) b.Enqueue(rc);
                GUI.enabled = true;
            }
            GUILayout.Space(8);
            GUILayout.Label("JOB BOARD   labour " + b.Labourers + "   rate " + (b.LabourRate * 60f).ToString("0.0") + " scrap/min", small);
            for (int i = 0; i < b.Queue.Count; i++)
            {
                var j = b.Queue[i]; float eta = b.Eta(j);
                GUILayout.BeginHorizontal();
                GUILayout.Label((i + 1) + ". " + j.R.Name + "  paid " + j.Paid + "/" + j.R.Scrap + "  " + (j.Progress * 100f).ToString("0") + "%  ETA " + (float.IsInfinity(eta) ? "needs scrap or labour" : eta.ToString("0") + " s"), small);
                if (GUILayout.Button("Cancel", GUILayout.Width(80))) b.Cancel(i);
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("Close [Esc]")) craft = false;
            GUILayout.EndArea();
        }

        void Settings()
        {
            var s = Game.Settings;
            var r = new Rect(Screen.width / 2 - 300, Screen.height / 2 - 260, 600, 520);
            Fill(r, new Color(0, 0.03f, 0.06f, 0.92f));
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, r.width - 40, r.height - 28));
            GUILayout.Label("PAUSED - SETTINGS", label);
            GUILayout.Label("Mouse sensitivity " + s.sensitivity.ToString("0.0"), small); s.sensitivity = GUILayout.HorizontalSlider(s.sensitivity, 0.3f, 6f);
            s.invertY = GUILayout.Toggle(s.invertY, "Invert Y");
            GUILayout.Label("FOV " + s.fov.ToString("0"), small); s.fov = GUILayout.HorizontalSlider(s.fov, 60f, 100f);
            GUILayout.Label("Master " + (s.master * 100).ToString("0") + "%", small); s.master = GUILayout.HorizontalSlider(s.master, 0f, 1f);
            GUILayout.Label("Effects " + (s.effects * 100).ToString("0") + "%", small); s.effects = GUILayout.HorizontalSlider(s.effects, 0f, 1f);
            GUILayout.Label("Ambience " + (s.ambience * 100).ToString("0") + "%", small); s.ambience = GUILayout.HorizontalSlider(s.ambience, 0f, 1f);
            s.objectiveStrip = GUILayout.Toggle(s.objectiveStrip, "Objective strip");
            s.cutscenes = GUILayout.Toggle(s.cutscenes, "Cutscenes");
            GUILayout.Label("Graphics (only goes up from High):", small);
            GUILayout.BeginHorizontal();
            for (int q = 0; q < 3; q++)
                if (GUILayout.Toggle(s.quality == q, GameConfig.PresetName((QualityPreset)q), "Button") && s.quality != q) { s.quality = q; BreathlessBootstrap.ApplyQuality((QualityPreset)q); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save [F5]")) Toast(SaveSystem.Save() ? "Saved" : "Save failed", 2f);
            if (GUILayout.Button("Export save")) importMsg = "Exported to " + SaveSystem.Export() + " (and clipboard)";
            if (GUILayout.Button("Import save")) importMsg = SaveSystem.Import();
            GUILayout.EndHorizontal();
            if (importMsg != "") GUILayout.Label(importMsg, small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Resume")) { settings = false; s.Store(); }
            if (GUILayout.Button("New game")) { s.Store(); Game.Boot.NewGame(); }
            if (GUILayout.Button("Quit")) { s.Store(); Application.Quit(); }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void Help()
        {
            var r = new Rect(Screen.width / 2 - 330, 90, 660, 430);
            Fill(r, new Color(0, 0, 0, 0.82f));
            GUI.Label(new Rect(r.x + 16, r.y + 10, r.width - 32, r.height - 20),
                "<b>BREATHLESS v" + GameConfig.Version + " - HELP</b>\n" +
                "WASD move, Shift sprint, Space jump, mouse look\n[E] use (some are holds)   [G] bolt on next tier / reinforce   [F] hold to scan (scan once = blueprint forever)\n" +
                "[LMB] dig (omni-tool)   [B] build mode: wheel object, 1-5 tier, R rotate, LMB place (cyan valid, red not)\n" +
                "[Q] carry a sedated survivor   [R] hold to hand-charge a crew collar   [Z] on crew: change work site\n" +
                "[L] monitor log (warnings are quiet - check it)   [F5] save  [F9] load   [Esc] settings\n\n" +
                "Air: suit drains outside breathable air. Plants make O2, a gas pump scrubs CO2 (filters wear).\n" +
                "Pipes: 20-30% over rating cracks slowly, 30%+ fails faster, 75%+ bursts. [G] reinforce.\n" +
                "Crew: trap with a snare cage, fit a collar in the calm window, charge every ~30 min.\n" +
                "Digging: spans wider than 2 cells from a wall/prop creak, then cave in. Place shoring props.\n" +
                "ARK-01 east hull: digging it opens a breach - hold [E] to patch.\n" +
                "Goal: ARK-03 feed live, 2+ crew, base O2 >= 19%, CO2 < 2% for 300 s: BREATHING ROOM.\n\n" +
                "Current: " + Game.Story.ObjectiveText, small);
        }

        void TitleScreen()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 120), "BREATHLESS", title);
            GUI.Label(new Rect(0, Screen.height * 0.22f + 100, Screen.width, 40), "v" + GameConfig.Version + "  -  Infinity Gaming Studios", label);
            float x = Screen.width / 2 - 120, y = Screen.height * 0.5f;
            if (GUI.Button(new Rect(x, y, 240, 44), "New game")) { Game.Story.BeginNewGame(); }
            GUI.enabled = SaveSystem.HasSave;
            if (GUI.Button(new Rect(x, y + 54, 240, 44), "Continue")) SaveSystem.LoadAndRestart();
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y + 108, 240, 44), "Quit")) Application.Quit();
        }

        void DeathScreen()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.15f, 0, 0, 0.8f));
            GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 80), Game.State.deathReason, big);
            float x = Screen.width / 2 - 120, y = Screen.height * 0.5f;
            GUI.enabled = SaveSystem.HasSave;
            if (GUI.Button(new Rect(x, y, 240, 44), "Continue from last save")) SaveSystem.LoadAndRestart();
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y + 54, 240, 44), "New game")) Game.Boot.NewGame();
        }

        bool keepPlaying;

        void WinCard()
        {
            if (keepPlaying) return;
            var s = Game.State;
            var r = new Rect(Screen.width / 2 - 260, Screen.height / 2 - 150, 520, 300);
            Fill(r, new Color(0, 0.05f, 0.08f, 0.9f));
            GUI.Label(new Rect(r.x, r.y + 20, r.width, 60), "BREATHING ROOM", big);
            GUI.Label(new Rect(r.x + 30, r.y + 90, r.width - 60, 140), "Time " + Mathf.FloorToInt(s.playTime / 60) + " min\nCrew " + Game.Crew.CrewCount + "\nCrises " + s.crises + "   Relapses " + s.relapses, label);
            if (GUI.Button(new Rect(r.x + 160, r.y + 240, 200, 40), "Keep playing")) keepPlaying = true;
        }
    }
}
