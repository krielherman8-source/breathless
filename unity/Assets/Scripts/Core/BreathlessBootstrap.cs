using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Breathless
{
    /// <summary>
    /// The only component in MainScene. Builds the whole game at runtime: materials, world, lighting,
    /// URP post-processing, player, systems, HUD and audio; then shows the title or resumes a save.
    /// </summary>
    public class BreathlessBootstrap : MonoBehaviour
    {
        public static bool StartNewOnLoad;
        public Camera MainCamera;
        public Volume PostVolume;
        public Vignette Vignette;
        public ColorAdjustments Color;
        float autosave, fxTimer;
        static int appliedQuality = -1;

        void Awake()
        {
            Game.Reset();
            LightCuller.Clear();
            Game.Boot = this;
            Game.Settings = GameSettings.Load();
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Physics.autoSyncTransforms = false;          // nothing moves a collider and then raycasts it in the same frame
            Time.fixedDeltaTime = 1f / 30f;              // no rigidbodies to simulate: CharacterController runs in Update
            appliedQuality = -1;
            ApplyQuality((QualityPreset)Game.Settings.quality);

            ProceduralMaterials.Init((QualityPreset)Game.Settings.quality);
            Game.World = BreathlessWorldBuilder.Build(new GameObject("World").transform);
            SetupPostProcessing();

            gameObject.AddComponent<LightCuller>();
            Game.Audio = gameObject.AddComponent<ProceduralAudioSystem>();
            Game.Atmos = gameObject.AddComponent<AtmosphereSystem>();
            Game.Power = gameObject.AddComponent<PowerAndLandfillSystem>();
            Game.Pipes = gameObject.AddComponent<PipeNetwork>();
            Game.Building = gameObject.AddComponent<BuildingSystem>();
            Game.Dig = gameObject.AddComponent<DiggingAndStabilitySystem>();
            Game.Crew = gameObject.AddComponent<SurvivorSystem>();
            Game.Story = gameObject.AddComponent<ObjectiveAndCutsceneSystem>();
            Game.Hud = gameObject.AddComponent<BreathlessHUD>();

            var player = new GameObject("Player");
            Game.Player = player.AddComponent<FirstPersonController>();
            MainCamera = Game.Player.Init(Game.World.PlayerSpawn, Game.World.SpawnYaw);
            // never flash black if the procedural skybox shader is unavailable: clear to the dusk horizon colour instead
            MainCamera.clearFlags = RenderSettings.skybox == null ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            MainCamera.backgroundColor = RenderSettings.fogColor;
            var camData = MainCamera.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;

            Game.Audio.Init();
            Game.Atmos.Init();
            Game.Power.Init();
            Game.Pipes.Init();
            Game.Building.Init();
            Game.Dig.Init();
            Game.Crew.Init();
            Game.Story.Init();
            Game.Hud.Init();

            if (SaveSystem.Pending != null)
            {
                var d = SaveSystem.Pending;
                SaveSystem.Pending = null;
                SaveSystem.Apply(d);
                Game.Player.Teleport(new Vector3(d.px, d.py, d.pz), d.yaw);
                Game.Flow = Game.State.won ? FlowState.Won : FlowState.Playing;
                Game.Toast("Save loaded");
            }
            else if (StartNewOnLoad)
            {
                StartNewOnLoad = false;
                Game.Story.BeginNewGame();
            }
            else Game.Flow = FlowState.Title;
        }

        void SetupPostProcessing()
        {
            var go = new GameObject("URP Post Volume");
            PostVolume = go.AddComponent<Volume>();
            PostVolume.isGlobal = true;
            PostVolume.priority = 1f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            PostVolume.sharedProfile = profile;
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.85f);
            bloom.threshold.Override(0.95f);
            bloom.scatter.Override(0.72f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            Vignette = profile.Add<Vignette>(true);
            Vignette.intensity.Override(0.26f);
            Vignette.smoothness.Override(0.45f);
            Vignette.color.Override(UnityEngine.Color.black);
            Color = profile.Add<ColorAdjustments>(true);
            Color.postExposure.Override(0.3f);
            Color.contrast.Override(14f);
            Color.saturation.Override(-4f);
        }

        /// <summary>Quality presets only raise the picture: render scale, shadow distance, MSAA, anisotropy.</summary>
        public static void ApplyQuality(QualityPreset p)
        {
            int idx = (int)p;
            if (idx == appliedQuality) return;           // only on a real change: never per frame
            appliedQuality = idx;
            if (idx < QualitySettings.names.Length) QualitySettings.SetQualityLevel(idx, true);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.lodBias = 2f + idx;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = GameConfig.PresetRenderScale(p);
                urp.shadowDistance = p == QualityPreset.High ? 120f : (p == QualityPreset.Ultra ? 170f : 230f);
                urp.shadowCascadeCount = 4;
                urp.msaaSampleCount = p == QualityPreset.UltraPlus ? 8 : 4;
                urp.supportsHDR = true;
                urp.useSRPBatcher = true;
                urp.maxAdditionalLightsCount = GameConfig.MaxAdditionalLights[idx];
            }
        }

        void Update()
        {
            if (Game.SimRunning)
            {
                Game.State.playTime += Time.deltaTime;
                autosave += Time.deltaTime;
                if (autosave > GameConfig.AutosaveSeconds) { autosave = 0f; SaveSystem.Save(); }
            }
            if (Input.GetKeyDown(KeyCode.F5) && Game.SimRunning) { if (SaveSystem.Save()) Game.Toast("Saved"); }
            if (Input.GetKeyDown(KeyCode.F9)) SaveSystem.LoadAndRestart();
            if (MainCamera != null && Game.Flow != FlowState.Cutscene && !Mathf.Approximately(MainCamera.fieldOfView, Game.Settings.fov)) MainCamera.fieldOfView = Game.Settings.fov;
            fxTimer += Time.unscaledDeltaTime;
            if (fxTimer >= 0.1f) { fxTimer = 0f; UpdateScreenFx(); }
        }

        void UpdateScreenFx()
        {
            if (Vignette == null || Game.Atmos == null || Game.Player == null) return;
            float co2 = Game.Atmos.Get(Game.Player.Zone).CO2Pct;
            float suitLow = Mathf.InverseLerp(30f, 0f, Game.State.suit);
            float headache = Mathf.InverseLerp(GameConfig.HeadacheCO2, GameConfig.LethalCO2, co2);
            Vignette.intensity.Override(0.26f + 0.3f * Mathf.Max(headache, suitLow));
            Vignette.color.Override(UnityEngine.Color.Lerp(UnityEngine.Color.black, new UnityEngine.Color(0.45f, 0f, 0f), suitLow));
        }

        void OnApplicationPause(bool paused) { if (paused && Game.SimRunning) SaveSystem.Save(); }
        void OnApplicationQuit() { if (Game.SimRunning) SaveSystem.Save(); }

        public void Restart() { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }

        public void NewGame()
        {
            SaveSystem.Pending = null;
            StartNewOnLoad = true;
            Restart();
        }
    }
}
