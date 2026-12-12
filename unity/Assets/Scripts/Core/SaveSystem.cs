using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Breathless
{
    [Serializable] public class ZoneSave { public int id; public float o2, co2, ch4, water, brine, oil; }
    [Serializable] public class BuiltSave { public string uid, id; public int tier; public float px, py, pz, ry, f0, f1; public int i0; }
    [Serializable] public class SegSave { public string owner; public int index, tier; public float health; public bool burst, pinched; }
    [Serializable] public class SurvivorSave { public int index, state, job, site, zone, goalZone; public float px, py, pz, charge, reserve; public bool hostile, hasTrip; public string name; }
    [Serializable] public class CraftJobSave { public string recipe; public float progress; public int paid; }

    /// <summary>One flat, versioned save row set. Missing rows (old saves) load as defaults: everything stable.</summary>
    [Serializable]
    public class SaveData
    {
        public int schema = GameConfig.SaveSchema;
        public string version = GameConfig.Version;
        public string savedAt = "";
        public float px, py, pz, yaw, pitch, suit = 100f;
        public bool bottle = true, lucidAwake, omniTool, digLaser, won;
        public int scrap, ore, briquettes, collars, wallPatches, hoseReels, controlChips, filters, seedlings, crises, relapses;
        public float playTime;
        public List<string> unlocked = new List<string>();
        public List<string> flags = new List<string>();
        public List<ZoneSave> zones = new List<ZoneSave>();
        public float plantWater, plantHealth, fireLevel, fireRamp;
        public List<BuiltSave> built = new List<BuiltSave>();
        public List<SegSave> segments = new List<SegSave>();
        public List<SurvivorSave> survivors = new List<SurvivorSave>();
        public List<CraftJobSave> craft = new List<CraftJobSave>();
        public int benchTier = 1;
        public float generatorJoules, landfillLitres = GameConfig.LandfillFieldLitres;
        public bool turbineRunning, bearingsFreed, chipSeated, exportSleeved;
        public int[] pylonTiers;
        public string mineCells = "", driftCells = "";
        public bool hasStability;           // false on pre-v0.4.1 saves -> existing spans grandfathered
        public List<float> stress = new List<float>();
        public List<int> breaches = new List<int>();
        public List<float> reservoirs = new List<float>();
        public int objective;
        public float holdTimer;
    }

    public static class SaveSystem
    {
        public static SaveData Pending;
        public static string Dir { get { return Application.persistentDataPath; } }
        public static string SavePath { get { return Path.Combine(Dir, "breathless_save_v1.json"); } }
        public static string ImportPath { get { return Path.Combine(Dir, "Breathless_import.json"); } }
        public static bool HasSave { get { return File.Exists(SavePath); } }

        public static SaveData Capture()
        {
            var d = new SaveData { savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), hasStability = true };
            var s = Game.State;
            d.suit = s.suit; d.bottle = s.emergencyBottle; d.lucidAwake = s.lucidAwake; d.omniTool = s.omniTool; d.digLaser = s.digLaser; d.won = s.won;
            d.scrap = s.scrap; d.ore = s.ore; d.briquettes = s.briquettes; d.collars = s.collars; d.wallPatches = s.wallPatches;
            d.hoseReels = s.hoseReels; d.controlChips = s.controlChips; d.filters = s.filters; d.seedlings = s.seedlings;
            d.crises = s.crises; d.relapses = s.relapses; d.playTime = s.playTime;
            d.unlocked.AddRange(s.unlocked); d.flags.AddRange(s.flags);
            foreach (var sv in Game.Saveables) sv.WriteSave(d);
            return d;
        }

        public static void Apply(SaveData d)
        {
            var s = Game.State;
            s.suit = d.suit; s.emergencyBottle = d.bottle; s.lucidAwake = d.lucidAwake; s.omniTool = d.omniTool; s.digLaser = d.digLaser; s.won = d.won;
            s.scrap = d.scrap; s.ore = d.ore; s.briquettes = d.briquettes; s.collars = d.collars; s.wallPatches = d.wallPatches;
            s.hoseReels = d.hoseReels; s.controlChips = d.controlChips; s.filters = d.filters; s.seedlings = d.seedlings;
            s.crises = d.crises; s.relapses = d.relapses; s.playTime = d.playTime;
            if (d.unlocked != null) foreach (var u in d.unlocked) s.unlocked.Add(u);
            if (d.flags != null) foreach (var f in d.flags) s.flags.Add(f);
            foreach (var sv in Game.Saveables) sv.ReadSave(d);
        }

        public static bool Save()
        {
            if (Game.State == null || Game.State.dead) return false; // death never overwrites the last save
            try
            {
                File.WriteAllText(SavePath, JsonUtility.ToJson(Capture(), true));
                return true;
            }
            catch (Exception e) { Debug.LogWarning("Save failed: " + e.Message); return false; }
        }

        public static SaveData Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var d = JsonUtility.FromJson<SaveData>(json);
                if (d == null || d.schema < 1 || d.schema > GameConfig.SaveSchema) return null;
                return d;
            }
            catch (Exception) { return null; }
        }

        public static void LoadAndRestart()
        {
            if (!HasSave) { Game.Toast("No save yet"); return; }
            var d = Parse(File.ReadAllText(SavePath));
            if (d == null) { Game.Toast("Save file is damaged"); return; }
            Pending = d;
            Game.Boot.Restart();
        }

        /// <summary>Writes a timestamped export file and copies the save string to the clipboard.</summary>
        public static string Export()
        {
            string json = JsonUtility.ToJson(Capture(), true);
            string path = Path.Combine(Dir, "Breathless_export_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
            File.WriteAllText(path, json);
            GUIUtility.systemCopyBuffer = json;
            return path;
        }

        /// <summary>Imports Breathless_import.json (or the clipboard), validates it, parks the old save as .bak, then reloads.</summary>
        public static string Import()
        {
            string json = File.Exists(ImportPath) ? File.ReadAllText(ImportPath) : GUIUtility.systemCopyBuffer;
            var d = Parse(json);
            if (d == null) return "Import failed: put a save in " + ImportPath + " or copy one to the clipboard.";
            if (HasSave) File.Copy(SavePath, SavePath + ".bak", true);
            File.WriteAllText(SavePath, json);
            Pending = d;
            Game.Boot.Restart();
            return "Imported";
        }
    }
}
