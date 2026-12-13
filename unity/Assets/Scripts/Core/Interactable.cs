using System;
using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// Anything the player can aim at. [E] = primary (optionally a hold), [G] = alt (upgrade / reinforce),
    /// [F] = scan (scan once permanently unlocks a blueprint).
    /// </summary>
    public class Interactable : MonoBehaviour
    {
        public string Prompt = "Use";
        public Func<string> PromptFn;
        public float HoldSeconds;
        public Func<bool> CanUse;
        public Action OnUse;

        public Func<string> AltPromptFn;
        public float AltHoldSeconds = 1.2f;
        public Action OnAlt;

        public string ScanId;
        public string ScanName;

        public string GetPrompt()
        {
            if (PromptFn != null) return PromptFn();
            return Prompt;
        }

        public string GetAltPrompt()
        {
            return AltPromptFn != null ? AltPromptFn() : null;
        }

        public bool Usable()
        {
            return OnUse != null && (CanUse == null || CanUse());
        }

        public static Interactable Find(Collider c)
        {
            if (c == null) return null;
            return c.GetComponentInParent<Interactable>();
        }
    }

    /// <summary>Small helper behaviours shared by many systems.</summary>
    public class FlickerLight : MonoBehaviour
    {
        public Light Target;
        public float BaseIntensity = 2f;
        public float Amount = 0.35f;
        public float Speed = 9f;
        float seed;

        void Start() { seed = UnityEngine.Random.value * 100f; if (Target == null) Target = GetComponent<Light>(); }

        void Update()
        {
            if (Target == null || !Target.enabled) return;
            float n = Mathf.PerlinNoise(seed, Time.time * Speed);
            Target.intensity = BaseIntensity * (1f - Amount + n * Amount * 2f);
        }
    }

    public class Strobe : MonoBehaviour
    {
        public Light Target;
        public float Period = 1.4f;
        public float On = 0.18f;
        public float Intensity = 6f;
        public Renderer Lens;

        void Update()
        {
            bool lit = (Time.time % Period) < On;
            if (Target != null) Target.intensity = lit ? Intensity : 0f;
            if (Lens != null) Lens.enabled = lit;
        }
    }

    public class Spinner : MonoBehaviour
    {
        public Vector3 Axis = Vector3.up;
        public float DegreesPerSecond = 30f;
        public bool Running = true;

        void Update()
        {
            if (Running) transform.Rotate(Axis, DegreesPerSecond * Time.deltaTime, Space.Self);
        }
    }

    public class Bobber : MonoBehaviour
    {
        public float Height = 0.08f;
        public float Speed = 1.6f;
        Vector3 basePos;

        void Start() { basePos = transform.localPosition; }

        void Update()
        {
            transform.localPosition = basePos + Vector3.up * Mathf.Sin(Time.time * Speed) * Height;
        }
    }
}
