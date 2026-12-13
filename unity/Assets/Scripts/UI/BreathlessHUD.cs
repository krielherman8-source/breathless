using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// OnGUI HUD: bars, objective strip, prompts, build menu with T1-T5 picker, craft/job board, monitor log, settings
    /// (High/Ultra/Ultra+, sensitivity, FOV, volumes, cutscenes, FPS counter, save export/import), help, title, death and
    /// win screens, cutscene letterbox/subtitles/fades.
    /// v0.5.1: OnGUI runs several times per frame, so it never builds strings. Every label is a cached string rebuilt
    /// from Update() about every 0.15 s (or when the thing aimed at changes), and non-interactive drawing happens only
    /// on the Repaint pass.
    /// </summary>
    public class BreathlessHUD : MonoBehaviour
    {
        class ToastMsg { public string text; public float until; }
        class CachedLabel
        {
            readonly string pre, fmt, post; float v = float.NaN; string s = "";
            public CachedLabel(string pre, string fmt, string post = "") { this.pre = pre; this.fmt = fmt; this.post = post; }
            public string Get(float x) { if (x != v) { v = x; s = pre + x.ToString(fmt) + post; } return s; }
        }

        readonly List<ToastMsg> toasts = new List<ToastMsg>();
        bool help, settings, craft, log;
        string importMsg = "";
        GUIStyle label, big, title, box, small;
        Texture2D white;
        float refreshTimer = 99f;
        Interactable lastAimed;
        float lastTimeScale = 1f;
        bool keepPlaying;

        // ---- per-frame floats (no allocation) ----
        float suitV, o2V, co2V, supplyV, demandV;
        bool feedLive;

        // ---- cached strings ----
        string suitTxt = "", o2Txt = "", co2Txt = "", powerTxt = "", resTxt = "", objTxt = "", promptTxt = "", altTxt = "";
        string bottomTxt, titleVer, winTxt = "", helpTxt, helpNow = "";
        string buildHeader = "BUILD  (wheel: object, 1-5: tier, R rotate, LMB place)";
        string[] buildLines = new string[0];
        string[] tierLbl = { "T1", "T2", "T3", "T4", "T5" };
        string buildStatus = "";
        string lastBuildReason = null; bool lastBuildValid;
        string[] logLines = new string[14]; int logCount;
        string craftHeader = "", jobHeader = "";
        string[] craftRecipeLbl = new string[0]; bool[] craftLocked = new bool[0];
        string[] craftJobLbl = new string[0];
        readonly CachedLabel lblSens = new CachedLabel("Mouse sensitivity ", "0.0");
        readonly CachedLabel lblFov = new CachedLabel("FOV ", "0");
        readonly CachedLabel lblMaster = new CachedLabel("Master ", "0", "%");
        readonly CachedLabel lblFx = new CachedLabel("Effects ", "0", "%");
        readonly CachedLabel lblAmb = new CachedLabel("Ambience ", "0", "%");

        // ---- FPS counter ----
        float smoothDt = 0.016f, fpsTimer;
        string fpsTxt = "";

        public bool CursorNeeded { get { return settings || craft || (Game.Flow == FlowState.Won && !keepPlaying) || Game.Flow != FlowState.Playing && Game.Flow != FlowState.Won; } }

        public void Init()
        {
            white = Texture2D.whiteTexture;
            bottomTxt = "[H] help   [L] monitor log   [B] build   [Esc] settings   [F3] FPS   v" + GameConfig.Version;
            titleVer = "v" + GameConfig.Version + "  -  Infinity Gaming Studios";
            helpTxt =
                "<b>BREATHLESS v" + GameConfig.Version + " - HELP</b>\n" +
                "WASD move, Shift sprint, Space jump, mouse look\n[E] use (some are holds)   [G] bolt on next tier / reinforce   [F] hold to scan (scan once = blueprint forever)\n" +
                "[LMB] dig (omni-tool)   [B] build mode: wheel object, 1-5 tier, R rotate, LMB place (cyan valid, red not)\n" +
                "[Q] carry a sedated survivor   [R] hold to hand-charge a crew collar   [Z] on crew: change work site\n" +
                "[L] monitor log (warnings are quiet - check it)   [F5] save  [F9] load   [F3] FPS   [Esc] settings\n\n" +
                "Air: suit drains outside breathable air. Plants make O2, a gas pump scrubs CO2 (filters wear).\n" +
                "Pipes: 20-30% over rating cracks slowly, 30%+ fails faster, 75%+ bursts. [G] reinforce.\n" +
                "Crew: trap with a snare cage, fit a collar in the calm window, charge every ~30 min.\n" +
                "Digging: spans wider than 2 cells from a wall/prop creak, then cave in. Place shoring props.\n" +
                "ARK-01 east hull: digging it opens a breach - hold [E] to patch.\n" +
                "Goal: ARK-03 feed live, 2+ crew, base O2 >= 19%, CO2 < 2%";
        }

        public void Toast(string text, float seconds) { toasts.Add(new ToastMsg { text = text, until = Time.time + seconds }); if (toasts.Count > 4) toasts.RemoveAt(0); }

        public void OpenCraft() { craft = true; RefreshCraft(); }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.H)) help = !help;
            if (Input.GetKeyDown(KeyCode.L)) { log = !log; refreshTimer = 99f; }
            if (Input.GetKeyDown(KeyCode.F3) && Game.Settings != null) { Game.Settings.showFps = !Game.Settings.showFps; Game.Settings.Store(); }
            if (Input.GetKeyDown(KeyCode.Escape) && !Game.Story.InCutscene)
            {
                if (craft) craft = false;
                else if (Game.Flow == FlowState.Playing || Game.Flow == FlowState.Won) { settings = !settings; }
            }
            float ts = settings && Game.Flow == FlowState.Playing ? 0f : 1f;
            if (ts != lastTimeScale) { lastTimeScale = ts; Time.timeScale = ts; }

            // FPS: smoothed frame time, string rebuilt 4 times a second
            smoothDt = Mathf.Lerp(smoothDt, Time.unscaledDeltaTime, 0.05f);
            fpsTimer -= Time.unscaledDeltaTime;
            if (fpsTimer <= 0f)
            {
                fpsTimer = 0.25f;
                fpsTxt = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, smoothDt)) + " FPS   " + (smoothDt * 1000f).ToString("0.0") + " ms   lights " + LightCuller.Active + "/" + LightCuller.Total;
            }

            if (toasts.Count > 0) toasts.RemoveAll(m => Time.time > m.until);
            if (Game.Player == null || Game.Atmos == null || Game.State == null) return;
            var p = Game.Player; var z = Game.Atmos.Get(p.Zone);
            suitV = Game.State.suit; o2V = z.O2Pct; co2V = z.CO2Pct; supplyV = Game.Power.Supply; demandV = Game.Power.Demand; feedLive = Game.Power.FeedLive;
            refreshTimer += Time.unscaledDeltaTime;
            if (p.Aimed != lastAimed) { lastAimed = p.Aimed; refreshTimer = 99f; }
            if (refreshTimer >= GameConfig.HudRefresh) { refreshTimer = 0f; Refresh(); }
        }

        /// <summary>Rebuilds every cached HUD string. Runs ~6 times a second, never inside OnGUI.</summary>
        void Refresh()
        {
            var p = Game.Player; var s = Game.State; var z = Game.Atmos.Get(p.Zone); var st = Game.Story;
            suitTxt = "SUIT " + s.suit.ToString("0") + "%" + (s.emergencyBottle ? " (pod bottle)" : "");
            o2Txt = "O2 " + z.O2Pct.ToString("0.0") + "%  " + GameConfig.ZoneName(p.Zone);
            co2Txt = "CO2 " + z.CO2Pct.ToString("0.00") + "%";
            powerTxt = "POWER " + supplyV.ToString("0") + " / " + demandV.ToString("0") + " W" + (feedLive ? "  ARK-03 FEED" : "");
            resTxt = "Scrap " + s.scrap + "   Ore " + s.ore + "   Briquettes " + s.briquettes + "   Collars " + s.collars + "   Patches " + s.wallPatches + "   Hose " + s.hoseReels + "   Chips " + s.controlChips;
            objTxt = st.ObjectiveText + (st.Objective == 9 ? "   " + st.HoldTimer.ToString("0") + " / 300 s" : "");
            if (p.Aimed != null && !Game.Building.BuildMode)
            {
                promptTxt = (p.Aimed.Usable() ? "[E] " : "") + p.Aimed.GetPrompt();
                altTxt = p.Aimed.GetAltPrompt() ?? "";
            }
            else { promptTxt = ""; altTxt = ""; }
            if (Game.Building.BuildMode) RefreshBuild();
            if (log) RefreshLog();
            if (craft) RefreshCraft();
            if (help) helpNow = "\n\nCurrent: " + st.ObjectiveText;
            if (Game.Flow == FlowState.Won) winTxt = "Time " + Mathf.FloorToInt(s.playTime / 60) + " min\nCrew " + Game.Crew.CrewCount + "\nCrises " + s.crises + "   Relapses " + s.relapses;
        }

        void RefreshBuild()
        {
            var b = Game.Building;
            if (buildLines.Length != b.Placeables.Count) buildLines = new string[b.Placeables.Count];
            for (int i = 0; i < b.Placeables.Count; i++)
            {
                var bp = b.Placeables[i]; int un = b.UnlockedTier(bp);
                buildLines[i] = (i == b.Selected ? "> " : "  ") + bp.Name + (un == 0 ? "  (scan to unlock)" : "  " + b.CostUpTo(bp, b.SelectedTier) + " scrap");
            }
            if (!ReferenceEquals(b.GhostReason, lastBuildReason) || b.GhostValid != lastBuildValid || buildStatus == "")
            {
                lastBuildReason = b.GhostReason; lastBuildValid = b.GhostValid;
                buildStatus = b.GhostValid ? "<color=#40F0FF>VALID - click to place</color>" : "<color=#FF4030>" + b.GhostReason + "</color>";
            }
        }

        void RefreshLog()
        {
            int start = Mathf.Max(0, Game.MonitorLog.Count - 13);
            logCount = Game.MonitorLog.Count - start;
            for (int i = start; i < Game.MonitorLog.Count; i++)
            {
                var l = Game.MonitorLog[i];
                logLines[i - start] = (l.lucid ? "<color=#40F0FF>" : "") + Mathf.FloorToInt(l.time / 60f) + ":" + ((int)l.time % 60).ToString("00") + "  " + l.text + (l.lucid ? "</color>" : "");
            }
        }

        void RefreshCraft()
        {
            var b = Game.Building;
            craftHeader = "WORKBENCH T" + b.Bench.Tier + "  -  queue " + b.Queue.Count + "/" + GameConfig.CraftQueueSize;
            if (craftRecipeLbl.Length != b.Recipes.Count) { craftRecipeLbl = new string[b.Recipes.Count]; craftLocked = new bool[b.Recipes.Count]; }
            for (int i = 0; i < b.Recipes.Count; i++)
            {
                var rc = b.Recipes[i];
                bool locked = rc.Unlock != null && !Game.State.unlocked.Contains(rc.Unlock) || b.Bench.Tier < rc.BenchTier;
                craftLocked[i] = locked;
                craftRecipeLbl[i] = rc.Name + "   " + (rc.Scrap > 0 ? rc.Scrap + " scrap " : "") + (rc.Ore > 0 ? rc.Ore + " ore " : "") + rc.Seconds + " s" + (locked ? "  (locked)" : "");
            }
            jobHeader = "JOB BOARD   labour " + b.Labourers + "   rate " + (b.LabourRate * 60f).ToString("0.0") + " scrap/min";
            if (craftJobLbl.Length != b.Queue.Count) craftJobLbl = new string[b.Queue.Count];
            for (int i = 0; i < b.Queue.Count; i++)
            {
                var j = b.Queue[i]; float eta = b.Eta(j);
                craftJobLbl[i] = (i + 1) + ". " + j.R.Name + "  paid " + j.Paid + "/" + j.R.Scrap + "  " + (j.Progress * 100f).ToString("0") + "%  ETA " + (float.IsInfinity(eta) ? "needs scrap or labour" : eta.ToString("0") + " s");
            }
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

        void Bar(float x, float y, string text, float v, float max, Color c)
        {
            Fill(new Rect(x, y, 220, 18), new Color(0, 0, 0, 0.55f));
            Fill(new Rect(x + 2, y + 2, 216 * Mathf.Clamp01(v / max), 14), c);
            GUI.Label(new Rect(x + 226, y - 3, 360, 24), text, small);
        }

        void OnGUI()
        {
            Styles();
            var st = Game.Story;
            bool repaint = Event.current.type == EventType.Repaint;
            if (Game.Flow == FlowState.Title) { if (repaint) TitleBackdrop(); TitleButtons(); DrawFps(repaint); return; }
            if (repaint && (st.Letterbox > 0f || st.Fade > 0f)) Cinematic(st);
            if (Game.Flow == FlowState.Cutscene) { DrawFps(repaint); return; }
            if (Game.Flow == FlowState.Dead) { if (repaint) DeathBackdrop(); DeathButtons(); return; }
            if (repaint) Hud();
            if (Game.Building.BuildMode) BuildMenu();       // has buttons: needs every event type
            if (Game.Flow == FlowState.Won && !settings) WinCard(repaint);
            if (settings) Settings();
            if (craft) Craft();
            if (help && repaint) Help();
            DrawFps(repaint);
        }

        void DrawFps(bool repaint)
        {
            if (!repaint || Game.Settings == null || !Game.Settings.showFps) return;
            Fill(new Rect(Screen.width - 330, 8, 322, 22), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(Screen.width - 324, 8, 316, 24), fpsTxt, small);
        }

        void Cinematic(ObjectiveAndCutsceneSystem st)
        {
            float h = Screen.height * 0.12f * st.Letterbox;
            Fill(new Rect(0, 0, Screen.width, h), Color.black); Fill(new Rect(0, Screen.height - h, Screen.width, h), Color.black);
            if (st.Fade > 0f) Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, st.Fade));
            if (!string.IsNullOrEmpty(st.Subtitle)) GUI.Label(new Rect(0, Screen.height - h - 60, Screen.width, 50), st.Subtitle, big);
            if (!string.IsNullOrEmpty(st.TitleCard)) GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 100), st.TitleCard, title);
            GUI.Label(new Rect(Screen.width - 220, 40, 210, 30), "[Space]/[Esc] skip", small);
        }

        void Hud()
        {
            var p = Game.Player;
            Bar(20, 20, suitTxt, suitV, 100, suitV < 25 ? GameConfig.Danger : GameConfig.Cyan);
            Bar(20, 44, o2Txt, o2V, 30, o2V < 16 ? GameConfig.Danger : new Color(0.4f, 0.9f, 1f));
            Bar(20, 68, co2Txt, co2V, 6, co2V > 2.5f ? GameConfig.Amber : new Color(0.7f, 0.7f, 0.7f));
            Bar(20, 92, powerTxt, supplyV, Mathf.Max(1f, demandV), feedLive ? GameConfig.Cyan : GameConfig.Amber);
            GUI.Label(new Rect(20, 116, 760, 24), resTxt, small);
            if (Game.Settings.objectiveStrip)
            {
                Fill(new Rect(Screen.width / 2 - 360, 12, 720, 30), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(Screen.width / 2 - 350, 14, 700, 28), objTxt, label);
            }
            float ty = 60;
            for (int i = 0; i < toasts.Count; i++) { GUI.Label(new Rect(Screen.width / 2 - 350, ty, 700, 26), toasts[i].text, label); ty += 26; }
            // crosshair + prompt + hold ring
            Fill(new Rect(Screen.width / 2 - 2, Screen.height / 2 - 2, 4, 4), new Color(1, 1, 1, 0.8f));
            if (promptTxt.Length > 0)
            {
                GUI.Label(new Rect(Screen.width / 2 + 20, Screen.height / 2 + 10, 700, 26), promptTxt, label);
                if (altTxt.Length > 0) GUI.Label(new Rect(Screen.width / 2 + 20, Screen.height / 2 + 36, 600, 26), altTxt, small);
            }
            float hold = Mathf.Max(p.HoldProgress, Game.Dig.DigProgress);
            if (hold > 0f) { Fill(new Rect(Screen.width / 2 - 60, Screen.height / 2 + 70, 120, 6), new Color(0, 0, 0, 0.5f)); Fill(new Rect(Screen.width / 2 - 60, Screen.height / 2 + 70, 120 * hold, 6), GameConfig.Cyan); }
            if (log) MonitorLog();
            GUI.Label(new Rect(20, Screen.height - 30, 700, 24), bottomTxt, small);
        }

        void BuildMenu()
        {
            var b = Game.Building;
            if (buildLines.Length != b.Placeables.Count) return;   // refreshed next Update
            float x = Screen.width - 380, y = 160;
            if (Event.current.type == EventType.Repaint) Fill(new Rect(x - 10, y - 10, 370, 40 + b.Placeables.Count * 24 + 70), new Color(0, 0.05f, 0.08f, 0.7f));
            GUI.Label(new Rect(x, y - 6, 360, 24), buildHeader, small);
            for (int i = 0; i < b.Placeables.Count; i++)
            {
                var bp = b.Placeables[i]; int un = b.UnlockedTier(bp);
                var o = GUI.color; GUI.color = un == 0 ? new Color(1, 1, 1, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x, y + 20 + i * 24, 350, 22), buildLines[i], small)) b.Selected = i;
                GUI.color = o;
            }
            var sel = b.Placeables[b.Selected]; int unlocked = b.UnlockedTier(sel);
            float ty = y + 30 + b.Placeables.Count * 24;
            for (int t = 1; t <= 5; t++)
            {
                bool ok = t <= sel.MaxTier && t <= unlocked;
                GUI.enabled = ok;   // locked tiers greyed out
                if (GUI.Toggle(new Rect(x + (t - 1) * 68, ty, 64, 24), b.SelectedTier == t, tierLbl[t - 1], "Button")) b.SelectedTier = t;
                GUI.enabled = true;
            }
            GUI.Label(new Rect(x, ty + 28, 350, 24), buildStatus, small);
        }

        void MonitorLog()
        {
            float x = 20, y = 150;
            Fill(new Rect(x - 6, y - 6, 560, 20 + 14 * 20), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(x, y - 4, 540, 22), "MONITOR / LUCID LOG", small);
            for (int i = 0; i < logCount; i++) GUI.Label(new Rect(x, y + 18 + i * 20, 540, 22), logLines[i], small);
        }

        void Craft()
        {
            var b = Game.Building;
            if (craftRecipeLbl.Length != b.Recipes.Count) return;
            var r = new Rect(Screen.width / 2 - 330, Screen.height / 2 - 230, 660, 460);
            if (Event.current.type == EventType.Repaint) Fill(r, new Color(0, 0.04f, 0.07f, 0.9f));
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24));
            GUILayout.Label(craftHeader, label);
            for (int i = 0; i < craftRecipeLbl.Length; i++)
            {
                GUI.enabled = !craftLocked[i];
                if (GUILayout.Button(craftRecipeLbl[i])) { b.Enqueue(b.Recipes[i]); refreshTimer = 99f; }
                GUI.enabled = true;
            }
            GUILayout.Space(8);
            GUILayout.Label(jobHeader, small);
            for (int i = 0; i < craftJobLbl.Length; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(craftJobLbl[i], small);
                if (GUILayout.Button("Cancel", GUILayout.Width(80))) { b.Cancel(i); refreshTimer = 99f; }
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("Close [Esc]")) craft = false;
            GUILayout.EndArea();
        }

        void Settings()
        {
            var s = Game.Settings;
            var r = new Rect(Screen.width / 2 - 300, Screen.height / 2 - 270, 600, 540);
            if (Event.current.type == EventType.Repaint) Fill(r, new Color(0, 0.03f, 0.06f, 0.92f));
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, r.width - 40, r.height - 28));
            GUILayout.Label("PAUSED - SETTINGS", label);
            GUILayout.Label(lblSens.Get(s.sensitivity), small); s.sensitivity = GUILayout.HorizontalSlider(s.sensitivity, 0.3f, 6f);
            s.invertY = GUILayout.Toggle(s.invertY, "Invert Y");
            GUILayout.Label(lblFov.Get(s.fov), small); s.fov = GUILayout.HorizontalSlider(s.fov, 60f, 100f);
            GUILayout.Label(lblMaster.Get(s.master * 100f), small); s.master = GUILayout.HorizontalSlider(s.master, 0f, 1f);
            GUILayout.Label(lblFx.Get(s.effects * 100f), small); s.effects = GUILayout.HorizontalSlider(s.effects, 0f, 1f);
            GUILayout.Label(lblAmb.Get(s.ambience * 100f), small); s.ambience = GUILayout.HorizontalSlider(s.ambience, 0f, 1f);
            s.objectiveStrip = GUILayout.Toggle(s.objectiveStrip, "Objective strip");
            s.cutscenes = GUILayout.Toggle(s.cutscenes, "Cutscenes");
            s.showFps = GUILayout.Toggle(s.showFps, "Show FPS counter [F3]");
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
            var r = new Rect(Screen.width / 2 - 330, 90, 660, 440);
            Fill(r, new Color(0, 0, 0, 0.82f));
            GUI.Label(new Rect(r.x + 16, r.y + 10, r.width - 32, r.height - 20), helpTxt + helpNow, small);
        }

        void TitleBackdrop()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 120), "BREATHLESS", title);
            GUI.Label(new Rect(0, Screen.height * 0.22f + 100, Screen.width, 40), titleVer, label);
        }

        void TitleButtons()
        {
            float x = Screen.width / 2 - 120, y = Screen.height * 0.5f;
            if (GUI.Button(new Rect(x, y, 240, 44), "New game")) { Game.Story.BeginNewGame(); }
            GUI.enabled = SaveSystem.HasSave;
            if (GUI.Button(new Rect(x, y + 54, 240, 44), "Continue")) SaveSystem.LoadAndRestart();
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y + 108, 240, 44), "Quit")) Application.Quit();
        }

        void DeathBackdrop()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.15f, 0, 0, 0.8f));
            GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 80), Game.State.deathReason, big);
        }

        void DeathButtons()
        {
            float x = Screen.width / 2 - 120, y = Screen.height * 0.5f;
            GUI.enabled = SaveSystem.HasSave;
            if (GUI.Button(new Rect(x, y, 240, 44), "Continue from last save")) SaveSystem.LoadAndRestart();
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y + 54, 240, 44), "New game")) Game.Boot.NewGame();
        }

        void WinCard(bool repaint)
        {
            if (keepPlaying) return;
            var r = new Rect(Screen.width / 2 - 260, Screen.height / 2 - 150, 520, 300);
            if (repaint)
            {
                Fill(r, new Color(0, 0.05f, 0.08f, 0.9f));
                GUI.Label(new Rect(r.x, r.y + 20, r.width, 60), "BREATHING ROOM", big);
                GUI.Label(new Rect(r.x + 30, r.y + 90, r.width - 60, 140), winTxt, label);
            }
            if (GUI.Button(new Rect(r.x + 160, r.y + 240, 200, 40), "Keep playing")) keepPlaying = true;
        }
    }
}
