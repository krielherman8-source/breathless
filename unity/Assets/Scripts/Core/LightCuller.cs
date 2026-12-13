using System.Collections.Generic;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// Toggles Light.enabled four times a second based on distance and zone. A point or spot light has a hard
    /// range, so a light that is further than range + margin from the camera cannot touch anything visible
    /// (the dusk fog has already swallowed it). Bright lights (the burning pod, strobes, floods) get a much
    /// bigger margin so they never pop. Interior lights of a zone the player is not in only keep a small margin.
    /// The Sun and the visor light are never tracked, so they always stay on.
    /// </summary>
    public class LightCuller : MonoBehaviour
    {
        class Entry { public Light light; public Transform t; public float range; public float margin; }
        static readonly List<Entry> entries = new List<Entry>();
        float timer;

        public static int Total { get { return entries.Count; } }
        public static int Active { get; private set; }

        public static void Clear() { entries.Clear(); Active = 0; }

        public static void Track(Light l)
        {
            if (l == null || l.type == LightType.Directional) return;
            entries.Add(new Entry { light = l, t = l.transform, range = l.range, margin = l.intensity >= 3f ? GameConfig.LightMarginFar : GameConfig.LightMarginNear });
        }

        void Update()
        {
            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = GameConfig.LightCullInterval;
            Cull();
        }

        void Cull()
        {
            if (Game.Player == null || Game.Player.Cam == null || Game.World == null) return;
            Vector3 cp = Game.Player.Cam.transform.position;
            ZoneId pz = Game.World.ZoneAt(cp);
            int on = 0;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (e.light == null) { entries.RemoveAt(i); continue; }
                Vector3 lp = e.t.position;
                float limit = e.range + e.margin;
                ZoneId lz = Game.World.ZoneAt(lp);
                if (lz != ZoneId.Surface && lz != pz) limit = e.range + GameConfig.LightMarginInterior;
                bool want = (lp - cp).sqrMagnitude < limit * limit;
                if (e.light.enabled != want) e.light.enabled = want;
                if (want) on++;
            }
            Active = on;
        }
    }
}
