using UnityEngine;

namespace Breathless
{
    /// <summary>Sealed volumes the air model tracks. Surface is the thin outdoor air (an infinite sink).</summary>
    public enum ZoneId { Surface = 0, Airlock = 1, Bunker = 2, Ark01 = 3, Ark02 = 4, Ark03 = 5, Mine = 6 }

    /// <summary>Quality presets only ever go UP from the High baseline (Granite: "Keep the graphics AAA").</summary>
    public enum QualityPreset { High = 0, Ultra = 1, UltraPlus = 2 }

    public enum AudioBus { Effects = 0, Ambience = 1 }

    public enum FlowState { Title, Playing, Paused, Cutscene, Dead, Won }

    /// <summary>
    /// Every balance number in one place. Values are carried over from the v0.4.2 browser build
    /// (see DESIGN.md / GAME_BIBLE.md) so the Unity port plays the same.
    /// </summary>
    public static class GameConfig
    {
        public const string Version = "0.5.1";
        public const int SaveSchema = 1;

        // ---------- Breathing (litres of O2 per second) ----------
        public const float PlayerO2Use = 1.0f;
        public const float SurvivorO2Rest = 0.90f;
        public const float LaborBreathMul = 1.35f;
        public const float TendBreathMul = 1.10f;
        public const float PlantO2 = 1.9f;            // one mature plant covers you + one resting survivor exactly
        public const float PlanterO2 = 1.9f;          // crafted O2 planter (6 scrap)
        public const float PlantWaterUse = 0.05f;     // litres per second from the base tank
        public const float BreathableMinO2 = 16f;     // percent
        public const float BreathableMaxCO2 = 5f;     // percent
        public const float SurfaceO2 = 4f;            // thin outdoor air
        public const float SurfaceCO2 = 0.6f;
        public const float StaleCO2Note = 1.5f;       // first quiet LUCID line
        public const float HeadacheCO2 = 2.5f;        // vignette + breathing gets heavier
        public const float LethalCO2 = 8f;

        // ---------- Suit ----------
        public const float SuitSecondsBare = 36f;     // full reserve on the surface without the pod bottle
        public const float SuitSecondsBottle = 85f;   // pod emergency bottle stretches it until shelter is sealed
        public const float SuitRefillPerSecond = 8f;  // percent per second in breathable air
        public const float SprintSuitMul = 1.3f;
        public const float SubmergedSuitMul = 2.6f;
        public const float SubmergedDepth = 1.55f;

        // ---------- Zone volumes (litres) ----------
        public const float AirlockVolume = 400f;
        public const float BunkerVolume = 6000f;
        public const float Ark01Volume = 5000f;
        public const float Ark02Volume = 6000f;
        public const float Ark03Volume = 8000f;
        public const float MineBaseVolume = 600f;
        public const float MineVolumePerCell = 120f;
        public const float DoorConductance = 0.35f;   // fraction-per-second equalisation through an open door
        public const float AirlockCycleSeconds = 2.5f;

        // ---------- Pipes: overload = (flow - max) / max ----------
        public static readonly float[] PipeMaxFlow = { 1.0f, 1.4f, 2.0f, 2.8f, 4.0f };   // T1..T5
        public static readonly float[] PumpFlow = { 0.8f, 1.25f, 1.7f, 2.3f, 3.2f };     // T2 pump on a T1 pipe = 25% over: slow crack
        public const float PipeTolerance = 0.15f;     // +/-15% per segment, fixed at creation, so the weakest lets go first
        public const float BandSafe = 0.20f;          // 0-20% safe
        public const float BandCrack = 0.30f;         // 20-30% slow crack with growing leak
        public const float BandBurst = 0.75f;         // 30-75% fails faster (40 -> 8 s), 75%+ bursts in ~3 s
        public const float CrackSecondsAt20 = 900f;
        public const float CrackSecondsAt30 = 180f;
        public const float FastFailAt30 = 40f;
        public const float FastFailAt75 = 8f;
        public const float BurstSeconds = 3f;
        public const float FilterLitres = 300f;       // per cartridge
        public const float FilterLowFlowAt = 0.30f;   // below 30% wear the flow drops
        public const float PumpWatts = 40f;
        public static readonly float[] HoseMaxFlow = { 1.3f, 1.8f, 2.4f, 3.0f, 3.6f };   // T1 hose on full sump flow = 23% over: ~12 min
        public const float SumpFlow = 1.6f;
        public const float SumpBaseWatts = 4f;
        public const float SumpPumpWatts = 120f;
        public const float HoseReelMetres = 25f;

        // ---------- Rich air / fire ----------
        public const float RichO2LineAt = 30f;
        public const float FireRampSeconds = 600f;
        public const float FireStartMinO2 = 15f;
        public const float FireGrowAbove = 24f;
        public const float FireStarveBelow = 17f;
        public const float DouseSeconds = 2.5f;
        public static readonly float[] RegulatorSetpoints = { 23f, 25f, 28f };

        // ---------- Power ----------
        public const float GeneratorWatts = 200f;
        public const float ManifoldWatts = 350f;
        public const float BriquetteJoules = 30000f;  // 150 s at full output
        public const int HopperSize = 3;
        public const float GeneratorO2Burn = 0.35f;   // room O2 -> CO2 while it runs
        public const float TurbineWatts = 480f;
        public const float TurbineHallBurn = 0.95f;   // ARK-03 hall O2 per second while the turbine runs
        public static readonly float[] WellheadFlow = { 0.5f, 0.9f, 1.4f };              // T1 / T2+blower / T3+laterals
        public const float MethaneJoulesPerLitre = 250f;  // 0.5 L/s -> 125 W
        public const float LandfillFieldLitres = 9000f;
        public const float CrudeJoulesPerLitre = 9000f;
        public const int PylonCount = 7;

        // ---------- Crew / feral survivors ----------
        public const float CollarSeconds = 1800f;     // 30 real minutes, drains only while awake
        public const float DockChargeRate = 15f;      // collar-seconds per second (empty to full in 2 min)
        public const float HandChargeRate = 6f;
        public const float DockWattsCharging = 60f;
        public const float DockWattsIdle = 2f;
        public const float CollarAmber = 0.25f;
        public const float CollarRed = 0.10f;
        public const float RedWorkMul = 0.72f;
        public const float DockSeekBelow = 0.30f;
        public const float SkittishRadius = 5.5f;
        public const float HostileLungeSuit = 14f;
        public const float HostileCooldown = 3.2f;
        public const float BaitRadius = 9f;
        public static readonly float[] CageThrash = { 6f, 4f };
        public static readonly float[] CageCalm = { 14f, 22f };
        public const float CollarFitSeconds = 2.2f;
        public const float CrewWalkSpeed = 2.4f;
        public const float CrewAirReserve = 60f;      // seconds of outdoor air a survivor can hold
        public const float CrossingMargin = 1.15f;
        public const float CrossingPad = 3f;
        public const float CrewMaxWadeDepth = 0.35f;

        // ---------- Labour and crafting ----------
        public const float LabourSecondsPerScrap = 20f;
        public const float LabourTierBonus = 0.10f;
        public const float LabourExtraWorkerBonus = 0.25f;
        public const int MaxLabourWorkers = 4;
        public const int CraftQueueSize = 4;

        // ---------- Mining / stability ----------
        public const float CellSize = 1.5f;
        public const float CellHeight = 3.2f;
        public const int SafeSpan = 2;
        public const float StressPerCell = 0.02f;     // per second per cell of span past 2
        public const float StressRelax = 0.05f;
        public const float DustAt = 0.30f;            // ~15 s at span 3
        public const float CreakAt = 0.60f;           // ~30 s
        public const float CollapseAt = 1.0f;         // ~50 s
        public const float CollapseSuitLoss = 30f;
        public const float RubbleDigMul = 0.6f;
        public const float DigSoil = 1.2f;
        public const float DigOre = 2.0f;
        public const float DigRock = 5f;
        public const float DigHull = 3f;
        public const int PropRadiusT1 = 1;
        public const int PropRadiusT2 = 2;
        public const int PropCost = 2;
        public const int PropUpgradeCost = 3;
        public const int WallPatchCost = 4;
        public const int BareScrapPatchCost = 3;
        public const float WallPatchSeconds = 1.5f;
        public const float BareScrapPatchSeconds = 4f;
        public const float BreachTau = 23f;           // ARK-01 drains in ~70 s through an open breach

        // ---------- Objectives / economy ----------
        public const float BreathingRoomHold = 300f;
        public const float BreathingRoomO2 = 19f;
        public const float BreathingRoomCO2 = 2f;
        public const int BreathingRoomCrew = 2;
        public const int PodLockerScrap = 4;
        public const int CacheStrips = 3;
        public const int CacheStripScrap = 2;
        public const int LandfillPayoff = 8;
        public const float AutosaveSeconds = 60f;

        // ---------- Performance (v0.5.1): simulation tick rates and culling. None of these change what you see. ----------
        public const float LogicStep = 0.1f;          // 10 Hz: atmosphere, pipes, power, crew AI, bench labour
        public const float SlowStep = 0.2f;           // 5 Hz: rock stability, objective checks
        public const float HudRefresh = 0.15f;        // cached HUD strings
        public const float LightCullInterval = 0.25f;
        public const float LightMarginNear = 45f;     // beyond range + 45 m a light cannot reach anything visible through the fog
        public const float LightMarginFar = 120f;     // bright lights (fires, strobes, floods) keep a big margin so they never pop
        public const float LightMarginInterior = 12f; // interior lights of a zone you are not standing in
        public static readonly int[] MaxAdditionalLights = { 6, 8, 8 };   // High / Ultra / Ultra+ (URP per-object cap is 8)

        public static float PresetRenderScale(QualityPreset p)
        {
            switch (p) { case QualityPreset.UltraPlus: return 1.5f; case QualityPreset.Ultra: return 1.25f; default: return 1f; }
        }

        public static string PresetName(QualityPreset p)
        {
            switch (p) { case QualityPreset.UltraPlus: return "Ultra+"; case QualityPreset.Ultra: return "Ultra"; default: return "High"; }
        }

        public static string ZoneName(ZoneId z)
        {
            switch (z)
            {
                case ZoneId.Airlock: return "AIRLOCK";
                case ZoneId.Bunker: return "BUNKER 1";
                case ZoneId.Ark01: return "ARK-01";
                case ZoneId.Ark02: return "ARK-02";
                case ZoneId.Ark03: return "ARK-03";
                case ZoneId.Mine: return "WET BLUFF DIG";
                default: return "SURFACE";
            }
        }

        public static Color Cyan => new Color(0.25f, 0.95f, 1f);
        public static Color Danger => new Color(1f, 0.22f, 0.18f);
        public static Color Amber => new Color(1f, 0.68f, 0.18f);
    }
}
