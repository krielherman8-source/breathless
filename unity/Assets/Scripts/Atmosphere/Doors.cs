using UnityEngine;

namespace Breathless
{
    /// <summary>A sliding door or hatch between two air zones. While open, the zones equalise.</summary>
    public class Door : MonoBehaviour
    {
        public ZoneId A;
        public ZoneId B;
        public Transform Panel;
        public Vector3 ClosedLocal;
        public Vector3 OpenLocal;
        public float Speed = 1.4f;
        public bool WantOpen;
        public bool Locked;
        public string LockedReason = "Sealed";
        public string Label = "Hatch";
        float t;

        public bool IsOpen { get { return t > 0.98f; } }
        public bool IsClosed { get { return t < 0.02f; } }
        public float Openness { get { return t; } }

        public void SetInstant(bool open)
        {
            WantOpen = open;
            t = open ? 1f : 0f;
            Apply();
        }

        public bool TryOpen()
        {
            if (Locked) return false;
            WantOpen = true;
            return true;
        }

        public void Close() { WantOpen = false; }

        void Update()
        {
            float target = WantOpen && !Locked ? 1f : 0f;
            if (Mathf.Approximately(t, target)) return;
            float prev = t;
            t = Mathf.MoveTowards(t, target, Time.deltaTime * Speed);
            if (!Mathf.Approximately(prev, t)) Apply();
        }

        void Apply()
        {
            if (Panel == null) return;
            float s = t * t * (3f - 2f * t);
            Panel.localPosition = Vector3.Lerp(ClosedLocal, OpenLocal, s);
        }
    }

    /// <summary>
    /// Two-door airlock. A correct cycle never opens the base straight to the outdoors: the controller
    /// refuses to open one door unless the other is fully closed. Cycle-out vents the chamber to the
    /// surface; cycle-in pressurises it from the base (a small O2 cost).
    /// </summary>
    public class AirlockController : MonoBehaviour
    {
        public Door Inner;   // bunker side
        public Door Outer;   // surface side
        public enum Phase { Idle, Closing, Cycling }
        public Phase Current = Phase.Idle;
        public bool TargetBaseSide = true;
        public object Reservation;
        float timer;

        public bool Busy { get { return Current != Phase.Idle; } }
        public bool InnerOpen { get { return Inner != null && !Inner.IsClosed; } }
        public bool OuterOpen { get { return Outer != null && !Outer.IsClosed; } }
        public bool OpenToBase { get { return Current == Phase.Idle && Inner.IsOpen && Outer.IsClosed; } }
        public bool OpenToSurface { get { return Current == Phase.Idle && Outer.IsOpen && Inner.IsClosed; } }

        /// <summary>Request the lock to end up open on one side. Safe: both doors close first.</summary>
        public bool Cycle(bool toBase, object who)
        {
            if (Busy) return false;
            if (Reservation != null && who != Reservation) return false;
            if (toBase && OpenToBase) return true;
            if (!toBase && OpenToSurface) return true;
            TargetBaseSide = toBase;
            Inner.Close();
            Outer.Close();
            Current = Phase.Closing;
            if (Game.Audio != null) Game.Audio.PlayAt("cycle", transform.position, who is FirstPersonController ? 0.8f : 0.25f);
            return true;
        }

        void Update()
        {
            if (Current == Phase.Closing)
            {
                if (Inner.IsClosed && Outer.IsClosed) { Current = Phase.Cycling; timer = GameConfig.AirlockCycleSeconds; }
            }
            else if (Current == Phase.Cycling)
            {
                timer -= Time.deltaTime;
                if (timer <= 0f)
                {
                    if (Game.Atmos != null)
                    {
                        if (TargetBaseSide) Game.Atmos.PressuriseFrom(ZoneId.Airlock, ZoneId.Bunker);
                        else Game.Atmos.VentToSurface(ZoneId.Airlock);
                    }
                    // Interlock: open only the requested door and only when the other one is shut.
                    if (TargetBaseSide && Outer.IsClosed) Inner.TryOpen();
                    if (!TargetBaseSide && Inner.IsClosed) Outer.TryOpen();
                    Current = Phase.Idle;
                }
            }
            // Hard interlock (belt and braces): never both open.
            if (Inner.WantOpen && Outer.WantOpen)
            {
                if (TargetBaseSide) Outer.Close(); else Inner.Close();
            }
        }
    }
}
