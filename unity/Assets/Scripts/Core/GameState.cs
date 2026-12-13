using System;
using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>Player-facing settings, persisted separately from saves (PlayerPrefs "breathless_settings_v1").</summary>
    [Serializable]
    public class GameSettings
    {
        public float sensitivity = 2.0f;
        public bool invertY;
        public float fov = 75f;
        public float master = 0.9f;
        public float effects = 0.9f;
        public float ambience = 0.7f;
        public bool objectiveStrip = true;
        public int quality; // QualityPreset
        public bool cutscenes = true;
        public bool showFps = true;

        const string Key = "breathless_settings_v1";

        public static GameSettings Load()
        {
            var s = new GameSettings();
            if (PlayerPrefs.HasKey(Key))
            {
                try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key), s); } catch (Exception) { s = new GameSettings(); }
            }
            s.fov = Mathf.Clamp(s.fov, 60f, 100f);
            s.quality = Mathf.Clamp(s.quality, 0, 2);
            return s;
        }

        public void Store()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }

    /// <summary>Inventory, progress flags and counters for one run.</summary>
    public class GameState
    {
        public int scrap;
        public int ore;
        public int briquettes;
        public int collars;
        public int wallPatches;
        public int hoseReels;
        public int controlChips;
        public int filters;
        public int seedlings;
        public float suit = 100f;
        public bool emergencyBottle = true;
        public bool lucidAwake;
        public bool omniTool;
        public bool digLaser;
        public bool dead;
        public bool won;
        public string deathReason = "";
        public float playTime;
        public int crises;
        public int relapses;
        public readonly HashSet<string> unlocked = new HashSet<string>();
        public readonly HashSet<string> flags = new HashSet<string>();

        public bool Flag(string f) { return flags.Contains(f); }
        /// <summary>Returns true the first time only (one-shot, missable hints).</summary>
        public bool Once(string f) { return flags.Add(f); }
    }

    public struct LogLine
    {
        public float time;
        public string text;
        public bool lucid;
    }

    public interface ISaveable
    {
        void WriteSave(SaveData d);
        void ReadSave(SaveData d);
    }

    /// <summary>Service locator for the running systems. Reset on every scene (re)load.</summary>
    public static class Game
    {
        public static GameState State;
        public static GameSettings Settings;
        public static BreathlessBootstrap Boot;
        public static WorldRefs World;
        public static AtmosphereSystem Atmos;
        public static PipeNetwork Pipes;
        public static PowerAndLandfillSystem Power;
        public static BuildingSystem Building;
        public static SurvivorSystem Crew;
        public static DiggingAndStabilitySystem Dig;
        public static ObjectiveAndCutsceneSystem Story;
        public static ProceduralAudioSystem Audio;
        public static BreathlessHUD Hud;
        public static FirstPersonController Player;
        public static FlowState Flow = FlowState.Title;
        public static readonly List<ISaveable> Saveables = new List<ISaveable>();
        public static readonly List<LogLine> MonitorLog = new List<LogLine>();

        /// <summary>The simulation runs in normal play and in free play after the win.</summary>
        public static bool SimRunning { get { return Flow == FlowState.Playing || Flow == FlowState.Won; } }

        public static void Reset()
        {
            State = new GameState();
            Saveables.Clear();
            MonitorLog.Clear();
            Flow = FlowState.Title;
        }

        /// <summary>Quiet, missable line: goes to the monitor log only (no toast, no beep).</summary>
        public static void Log(string text, bool lucid = false)
        {
            MonitorLog.Add(new LogLine { time = State != null ? State.playTime : 0f, text = text, lucid = lucid });
            if (MonitorLog.Count > 60) MonitorLog.RemoveAt(0);
        }

        /// <summary>Visible toast (used for direct feedback to the player's own actions).</summary>
        public static void Toast(string text, float seconds = 3.5f)
        {
            if (Hud != null) Hud.Toast(text, seconds);
        }

        public static bool CanAfford(int scrap, int ore = 0)
        {
            return State.scrap >= scrap && State.ore >= ore;
        }

        public static bool Spend(int scrap, int ore = 0)
        {
            if (!CanAfford(scrap, ore)) { Toast("Not enough materials (need " + scrap + " scrap" + (ore > 0 ? ", " + ore + " ore" : "") + ")"); return false; }
            State.scrap -= scrap;
            State.ore -= ore;
            return true;
        }

        public static string NewUid()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 12);
        }
    }
}
