using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>One sealed air volume. Gas amounts in litres; percentages = amount / volume.</summary>
    public class AirZone
    {
        public ZoneId Id;
        public float Volume;
        public float O2, CO2, CH4;
        public bool Infinite;
        public float O2Pct { get { return O2 / Volume * 100f; } }
        public float CO2Pct { get { return CO2 / Volume * 100f; } }
        public float CH4Pct { get { return CH4 / Volume * 100f; } }
        public bool Breathable { get { return O2Pct >= GameConfig.BreathableMinO2 && CO2Pct < GameConfig.BreathableMaxCO2 && CH4Pct < 30f; } }

        public void SetPct(float o2, float co2) { O2 = o2 / 100f * Volume; CO2 = co2 / 100f * Volume; }

        public void Resize(float v)
        {
            float k = v / Volume; O2 *= k; CO2 *= k; CH4 *= k; Volume = v;
        }
    }

    /// <summary>
    /// Zone air pockets (Surface/Airlock/Bunker/ARK-01/02/03/Mine), breathing for player and crew, the
    /// oxygen plant, planters, generator burn, open-door equalisation, rich-air fire risk + regulator, and
    /// the quiet-buildup warnings that go to the monitor log only (missable on purpose).
    /// </summary>
    public class AtmosphereSystem : MonoBehaviour, ISaveable
    {
        readonly AirZone[] zones = new AirZone[7];
        struct Link { public ZoneId a, b; public float k; }
        readonly List<Link> links = new List<Link>();   // breaches and other holes (no string keys, no per-tick allocations)
        float acc;
        public float PlantWater = 40f;      // litres in the base tank
        public float PlantHealth = 1f;
        public int Planters;
        public int Regulators;
        public int RegulatorSetpoint = 1;
        public float FireLevel;             // 0 = no fire, grows to 1
        public float FireRamp;              // seconds of sustained rich air with a spark source
        public Vector3 FirePos;
        GameObject plant;
        ParticleSystem fireFx;
        Light fireLight;
        float noteTimer;

        public void Init()
        {
            Add(ZoneId.Surface, 1e9f, GameConfig.SurfaceO2, GameConfig.SurfaceCO2).Infinite = true;
            Add(ZoneId.Airlock, GameConfig.AirlockVolume, GameConfig.SurfaceO2, GameConfig.SurfaceCO2);
            Add(ZoneId.Bunker, GameConfig.BunkerVolume, 18.6f, 1.1f);     // stale after decades sealed: fine... for now
            Add(ZoneId.Ark01, GameConfig.Ark01Volume, 20.4f, 0.6f);
            Add(ZoneId.Ark02, GameConfig.Ark02Volume, 19.2f, 1.4f);
            Add(ZoneId.Ark03, GameConfig.Ark03Volume, 20.9f, 0.4f);
            Add(ZoneId.Mine, GameConfig.MineBaseVolume, 18.6f, 1.1f);
            Game.Saveables.Add(this);
            var w = Game.World;
            // Oxygen plant (needs water) + base water tank
            plant = new GameObject("OxygenPlant");
            plant.transform.position = w.PlantPos;
            BreathlessWorldBuilder.Box(plant.transform, "Planter", new Vector3(0, 0.35f, 0), new Vector3(1.4f, 0.7f, 1.4f), ProceduralMaterials.Get("metal"));
            for (int i = 0; i < 7; i++)
                BreathlessWorldBuilder.Prim(PrimitiveType.Sphere, plant.transform, "Leaf", new Vector3(Mathf.Sin(i) * 0.35f, 1.0f + i * 0.09f, Mathf.Cos(i * 1.7f) * 0.35f), new Vector3(0.5f, 0.12f, 0.25f), ProceduralMaterials.Get("plant"), false, new Vector3(20f, i * 51f, 10f));
            BreathlessWorldBuilder.PointLight(plant.transform, new Vector3(0, 2.2f, 0), new Color(0.6f, 1f, 0.6f), 1.2f, 4f);
            var pi = plant.GetComponentInChildren<Collider>().gameObject.AddComponent<Interactable>();
            pi.ScanId = "o2_planter"; pi.ScanName = "Oxygen plant";
            pi.PromptFn = () => "Water the oxygen plant (" + PlantWater.ToString("0") + " L in tank, health " + (PlantHealth * 100f).ToString("0") + "%)";
            pi.HoldSeconds = 1f;
            pi.OnUse = () => { if (PlantWater > 0.5f) { PlantHealth = Mathf.Min(1f, PlantHealth + 0.35f); Game.State.Once("watered"); Game.Audio.Play("drip", 0.6f); } else Game.Toast("The base tank is dry. Pump water from the bluff with a sump."); };
            var tank = BreathlessWorldBuilder.Prim(PrimitiveType.Cylinder, null, "WaterTank", w.TankPos + new Vector3(0, 1f, 0), new Vector3(1.1f, 1f, 1.1f), ProceduralMaterials.Get("metal"), true);
            var ti = tank.AddComponent<Interactable>();
            ti.PromptFn = () => "Base water tank: " + PlantWater.ToString("0.0") + " L";
            fireFx = BreathlessWorldBuilder.Particles(transform, Vector3.zero, new Color(1f, 0.55f, 0.15f, 0.9f), 0f, 0.9f, 1.4f, 0.7f, -0.25f, 0.6f);
            fireLight = BreathlessWorldBuilder.PointLight(fireFx.transform, Vector3.up, new Color(1f, 0.5f, 0.1f), 0f, 9f);
        }

        AirZone Add(ZoneId id, float vol, float o2, float co2)
        {
            var z = new AirZone { Id = id, Volume = vol };
            z.SetPct(o2, co2);
            zones[(int)id] = z;
            return z;
        }

        public AirZone Get(ZoneId id) { return zones[(int)id]; }

        public bool Breathable(ZoneId id) { return zones[(int)id].Breathable; }

        /// <summary>Consume O2 and exhale CO2 in a zone. Returns false if the air there is not breathable.</summary>
        public bool Breathe(ZoneId id, float o2PerSecond, float dt)
        {
            var z = zones[(int)id];
            bool ok = z.Breathable;
            if (!z.Infinite && ok)
            {
                float used = Mathf.Min(z.O2, o2PerSecond * dt);
                z.O2 -= used; z.CO2 += used;
            }
            return ok;
        }

        public void AddGas(ZoneId id, float o2, float co2, float ch4 = 0f)
        {
            var z = zones[(int)id];
            if (z.Infinite) return;
            z.O2 = Mathf.Max(0f, z.O2 + o2); z.CO2 = Mathf.Max(0f, z.CO2 + co2); z.CH4 = Mathf.Max(0f, z.CH4 + ch4);
        }

        public void PressuriseFrom(ZoneId chamber, ZoneId source)
        {
            var c = zones[(int)chamber]; var s = zones[(int)source];
            float o2 = s.O2Pct / 100f * c.Volume, co2 = s.CO2Pct / 100f * c.Volume;
            s.O2 -= Mathf.Max(0f, o2 - c.O2); s.CO2 -= Mathf.Max(0f, co2 - c.CO2);
            c.O2 = o2; c.CO2 = co2;
        }

        public void VentToSurface(ZoneId chamber) { zones[(int)chamber].SetPct(GameConfig.SurfaceO2, GameConfig.SurfaceCO2); zones[(int)chamber].CH4 = 0; }

        /// <summary>Breaches and other non-door holes register here (conductance per second).</summary>
        public void SetLink(ZoneId a, ZoneId b, float k)
        {
            links.RemoveAll(l => (l.a == a && l.b == b) || (l.a == b && l.b == a));
            if (k > 0f) links.Add(new Link { a = a, b = b, k = k });
        }

        void Equalise(ZoneId a, ZoneId b, float k, float dt)
        {
            var A = zones[(int)a]; var B = zones[(int)b];
            float f = Mathf.Clamp01(k * dt);
            EqualiseGas(A, B, f, 0); EqualiseGas(A, B, f, 1); EqualiseGas(A, B, f, 2);
        }

        static void EqualiseGas(AirZone A, AirZone B, float f, int g)
        {
            float pa = g == 0 ? A.O2Pct : g == 1 ? A.CO2Pct : A.CH4Pct, pb = g == 0 ? B.O2Pct : g == 1 ? B.CO2Pct : B.CH4Pct;
            float smallV = Mathf.Min(A.Infinite ? 1e9f : A.Volume, B.Infinite ? 1e9f : B.Volume);
            float move = (pa - pb) / 100f * smallV * f * 0.5f;
            if (!A.Infinite) { if (g == 0) A.O2 -= move; else if (g == 1) A.CO2 -= move; else A.CH4 -= move; }
            if (!B.Infinite) { if (g == 0) B.O2 += move; else if (g == 1) B.CO2 += move; else B.CH4 += move; }
        }

        void Update()
        {
            if (!Game.SimRunning) return;
            acc += Time.deltaTime;                       // gas flow does not need 144 Hz: step it at 10 Hz
            if (acc < GameConfig.LogicStep) return;
            float dt = acc; acc = 0f;
            Step(dt);
        }

        void Step(float dt)
        {
            var w = Game.World;
            // doors and hatches
            Equalise(ZoneId.Bunker, ZoneId.Airlock, GameConfig.DoorConductance * w.Airlock.Inner.Openness, dt);
            Equalise(ZoneId.Airlock, ZoneId.Surface, GameConfig.DoorConductance * w.Airlock.Outer.Openness, dt);
            foreach (var kv in w.Hatches) Equalise(kv.Value.A, kv.Value.B, GameConfig.DoorConductance * kv.Value.Openness, dt);
            for (int i = 0; i < links.Count; i++) Equalise(links[i].a, links[i].b, links[i].k, dt);
            // the mine volume grows as you dig
            zones[(int)ZoneId.Mine].Resize(GameConfig.MineBaseVolume + GameConfig.MineVolumePerCell * Game.Dig.DugCellCount);
            // plant + planters
            PlantWater = Mathf.Max(0f, PlantWater - GameConfig.PlantWaterUse * dt);
            PlantHealth = Mathf.Clamp01(PlantHealth + (PlantWater > 0.5f ? 0.002f : -0.004f) * dt);
            float plantOut = GameConfig.PlantO2 * Mathf.Clamp01(PlantHealth * 1.4f - 0.2f) + GameConfig.PlanterO2 * Planters * (PlantWater > 0.5f ? 1f : 0.3f);
            var bunker = zones[(int)ZoneId.Bunker];
            float absorbed = Mathf.Min(bunker.CO2, plantOut * dt);
            bunker.CO2 -= absorbed; bunker.O2 += plantOut * dt;
            // passive leakage: old seals let the bunker and ARK air creep toward the surface (slow)
            Equalise(ZoneId.Bunker, ZoneId.Surface, 0.00012f, dt);
            Equalise(ZoneId.Ark02, ZoneId.Surface, 0.00008f, dt);
            // modest ARK-03 life support
            zones[(int)ZoneId.Ark03].O2 += 0.2f * dt;
            UpdateRegulatorAndFire(dt);
            QuietWarnings(dt);
        }

        void UpdateRegulatorAndFire(float dt)
        {
            var b = zones[(int)ZoneId.Bunker];
            float sp = GameConfig.RegulatorSetpoints[Mathf.Clamp(RegulatorSetpoint, 0, 2)];
            if (Regulators > 0 && b.O2Pct > sp) b.O2 -= Mathf.Min(b.O2 - sp / 100f * b.Volume, 2.5f * Regulators * dt);
            if (b.O2Pct > GameConfig.RichO2LineAt && Game.State.Once("richair")) Game.Log("LUCID: The air tastes sharp. Metallic. That's a lot of oxygen.", true);
            bool spark = Game.Power.SparkSource || Game.Pipes.SparkSource;
            if (b.O2Pct > GameConfig.RichO2LineAt && spark) FireRamp += dt; else FireRamp = Mathf.Max(0f, FireRamp - dt * 0.5f);
            if (FireLevel <= 0f && FireRamp > GameConfig.FireRampSeconds && b.O2Pct > GameConfig.FireStartMinO2)
            {
                FireLevel = 0.15f; FirePos = Game.World.GeneratorPos + new Vector3(-1f, 0.4f, 1f); Game.State.crises++;
                Game.Audio.Play("alarm", 0.6f);
            }
            if (FireLevel > 0f)
            {
                float o2 = b.O2Pct;
                FireLevel += (o2 > GameConfig.FireGrowAbove ? 0.02f : o2 < GameConfig.FireStarveBelow ? -0.05f : 0.004f) * dt;
                FireLevel = Mathf.Clamp01(FireLevel);
                float burn = 2f * FireLevel * dt; b.O2 = Mathf.Max(0, b.O2 - burn); b.CO2 += burn;
                if (Game.Player.Zone == ZoneId.Bunker && Vector3.Distance(Game.Player.transform.position, FirePos) < 2f + FireLevel * 3f) Game.State.suit -= 3f * FireLevel * dt;
            }
            fireFx.transform.position = FirePos;
            var em = fireFx.emission; em.rateOverTime = FireLevel * 120f;
            fireLight.intensity = FireLevel * 10f;
        }

        public bool Douse()
        {
            if (FireLevel <= 0f) return false;
            FireLevel = Mathf.Max(0f, FireLevel - 0.6f); PlantWater = Mathf.Max(0f, PlantWater - 15f);
            if (FireLevel <= 0f) { FireRamp = 0f; Game.Toast("Fire out"); }
            return true;
        }

        void QuietWarnings(float dt)
        {
            noteTimer -= dt;
            if (noteTimer > 0f) return;
            noteTimer = 20f;
            var b = zones[(int)ZoneId.Bunker];
            if (b.CO2Pct > GameConfig.StaleCO2Note && Game.State.Once("co2stale")) Game.Log("Monitor: CO2 " + b.CO2Pct.ToString("0.0") + "% and climbing.");
            if (b.CO2Pct > GameConfig.HeadacheCO2 && Game.State.Once("co2head")) Game.Log("LUCID: You're breathing faster. That's the CO2, not you.", true);
            if (b.O2Pct < 18f && Game.State.Once("o2low")) Game.Log("Monitor: base O2 under 18%.");
            if (PlantWater < 8f && Game.State.Once("tanklow")) Game.Log("Monitor: water tank low.");
            if (PlantHealth < 0.4f && Game.State.Once("plantwilt")) Game.Log("Monitor: oxygen plant wilting.");
        }

        public void WriteSave(SaveData d)
        {
            foreach (var z in zones) if (z != null && !z.Infinite) d.zones.Add(new ZoneSave { id = (int)z.Id, o2 = z.O2Pct, co2 = z.CO2Pct, ch4 = z.CH4Pct });
            d.plantWater = PlantWater; d.plantHealth = PlantHealth; d.fireLevel = FireLevel; d.fireRamp = FireRamp;
        }

        public void ReadSave(SaveData d)
        {
            foreach (var s in d.zones) { if (s.id < 0 || s.id >= zones.Length || zones[s.id] == null) continue; var z = zones[s.id]; z.SetPct(s.o2, s.co2); z.CH4 = s.ch4 / 100f * z.Volume; }
            PlantWater = d.plantWater; PlantHealth = d.plantHealth; FireLevel = d.fireLevel; FireRamp = d.fireRamp;
            if (FireLevel > 0f) FirePos = Game.World.GeneratorPos + new Vector3(-1f, 0.4f, 1f);
        }
    }
}
