using UnityEngine;

namespace Breathless
{
    /// <summary>
    /// First-person controller: WASD + sprint + jump + mouse look, [E] interact (holds), [G] upgrade/reinforce,
    /// [F] omni-tool scan, [LMB] dig, [B] build mode, [Q] carry, [R] hand-charge, [H] help, [Esc] pause.
    /// Includes a stuck-nudge safety (the v0.3.1.1 pod-stuck lesson).
    /// </summary>
    public class FirstPersonController : MonoBehaviour
    {
        public Camera Cam;
        public Transform Head;
        public ZoneId Zone { get; private set; }
        public float Yaw, Pitch;
        public Interactable Aimed;
        public RaycastHit AimHit;
        public bool HasAimHit;
        public float HoldProgress;     // 0..1 for the current [E]/[G]/[F] hold
        public string HoldLabel = "";
        public float LiquidDepth;
        CharacterController cc;
        Vector3 velocity;
        Vector3 lastGood;
        float stuckTimer, goodTimer, holdTime, bob, lungeCooldown;
        int holdKind; // 0 none, 1 E, 2 G, 3 F
        Interactable holdTarget;
        Collider aimCol; Interactable aimInteractable; int aimFrame;

        public Camera Init(Vector3 spawn, float yaw)
        {
            cc = gameObject.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.45f; cc.slopeLimit = 50f;
            Head = new GameObject("Head").transform;
            Head.SetParent(transform, false);
            Head.localPosition = new Vector3(0, 1.65f, 0);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(Head, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.nearClipPlane = 0.05f; Cam.farClipPlane = 900f; Cam.fieldOfView = Game.Settings.fov; Cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();
            var visor = new GameObject("VisorLight").AddComponent<Light>();
            visor.transform.SetParent(Head, false); visor.type = LightType.Spot; visor.range = 14f; visor.spotAngle = 70f; visor.intensity = 1.6f; visor.color = new Color(0.9f, 0.95f, 1f);
            Teleport(spawn, yaw);
            return Cam;
        }

        public void Teleport(Vector3 p, float yaw)
        {
            if (cc != null) cc.enabled = false;
            transform.position = p;
            Yaw = yaw; Pitch = 0f;
            lastGood = p;
            if (cc != null) cc.enabled = true;
            transform.rotation = Quaternion.Euler(0, Yaw, 0);
        }

        public void SetCameraDetached(bool detached)
        {
            if (detached) Cam.transform.SetParent(null, true);
            else { Cam.transform.SetParent(Head, false); Cam.transform.localPosition = Vector3.zero; Cam.transform.localRotation = Quaternion.identity; }
        }

        void Update()
        {
            Zone = Game.World.ZoneAt(transform.position + Vector3.up * 1f);
            bool playing = Game.SimRunning;
            bool freeCursor = !playing || Game.Hud.CursorNeeded;
            var wantLock = freeCursor ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != wantLock) Cursor.lockState = wantLock;
            if (Cursor.visible != freeCursor) Cursor.visible = freeCursor;
            if (freeCursor) { HoldProgress = 0; return; }
            Look();
            Move();
            Interact();
            StuckSafety();
            lungeCooldown -= Time.deltaTime;
        }

        void Look()
        {
            float s = Game.Settings.sensitivity;
            Yaw += Input.GetAxis("Mouse X") * s;
            Pitch += Input.GetAxis("Mouse Y") * s * (Game.Settings.invertY ? 1f : -1f);
            Pitch = Mathf.Clamp(Pitch, -85f, 85f);
            transform.rotation = Quaternion.Euler(0, Yaw, 0);
            Head.localRotation = Quaternion.Euler(Pitch, 0, 0);
        }

        void Move()
        {
            LiquidDepth = Zone == ZoneId.Mine ? Game.Dig.LiquidDepth : 0f;
            var input = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
            input = Vector3.ClampMagnitude(input, 1f);
            bool sprint = Input.GetKey(KeyCode.LeftShift) && input.z > 0.1f;
            float speed = sprint ? 6.8f : 4.2f;
            speed *= Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(LiquidDepth / 1.2f));
            Sprinting = sprint && input.sqrMagnitude > 0.01f;
            var wish = transform.TransformDirection(input) * speed;
            velocity.x = Mathf.Lerp(velocity.x, wish.x, Time.deltaTime * 12f);
            velocity.z = Mathf.Lerp(velocity.z, wish.z, Time.deltaTime * 12f);
            if (cc.isGrounded)
            {
                velocity.y = -2f;
                if (Input.GetButtonDown("Jump")) velocity.y = 5.2f;
            }
            velocity.y -= 18f * Time.deltaTime;
            cc.Move(velocity * Time.deltaTime);
            bob += new Vector2(velocity.x, velocity.z).magnitude * Time.deltaTime * 2.2f;
            Head.localPosition = new Vector3(0, 1.65f + Mathf.Sin(bob) * 0.035f, 0);
        }

        public bool Sprinting { get; private set; }
        public bool Submerged { get { return LiquidDepth >= GameConfig.SubmergedDepth; } }

        void Interact()
        {
            // the aim ray is cheap, but it does not need to run every frame unless something is using it right now
            aimFrame++;
            if (Game.Building.BuildMode || Input.GetMouseButton(0) || (aimFrame & 1) == 0)
            {
                HasAimHit = Physics.Raycast(Cam.transform.position, Cam.transform.forward, out AimHit, 4f, ~0, QueryTriggerInteraction.Ignore);
                Collider col = HasAimHit ? AimHit.collider : null;
                if (col != aimCol) { aimCol = col; aimInteractable = Interactable.Find(col); }
                Aimed = aimInteractable;
            }
            if (Game.Building.BuildMode) { HoldProgress = 0; return; }

            int kind = 0; Interactable target = Aimed; float need = 0f;
            if (Input.GetKey(KeyCode.E) && target != null && target.Usable()) { kind = 1; need = target.HoldSeconds; }
            else if (Input.GetKey(KeyCode.G) && target != null && target.OnAlt != null && target.GetAltPrompt() != null) { kind = 2; need = target.AltHoldSeconds; }
            else if (Input.GetKey(KeyCode.F)) { kind = 3; need = Game.State.omniTool ? 0.7f : 1.4f; }

            if (kind != holdKind || target != holdTarget) { holdTime = 0f; holdKind = kind; holdTarget = target; }
            if (kind == 1 && need <= 0f)
            {
                if (Input.GetKeyDown(KeyCode.E)) target.OnUse();
                HoldProgress = 0; return;
            }
            if (kind != 0)
            {
                holdTime += Time.deltaTime;
                HoldProgress = Mathf.Clamp01(holdTime / Mathf.Max(0.01f, need));
                HoldLabel = kind == 1 ? target.GetPrompt() : kind == 2 ? target.GetAltPrompt() : "Scanning";
                if (holdTime >= need)
                {
                    if (kind == 1) target.OnUse();
                    else if (kind == 2) target.OnAlt();
                    else Game.Building.Scan(target, HasAimHit ? AimHit.point : transform.position);
                    holdTime = -0.35f; // small debounce so a held key does not chain-fire
                }
            }
            else HoldProgress = 0f;

            if (Input.GetMouseButton(0) && HasAimHit) Game.Dig.DigAt(AimHit.collider, Time.deltaTime);
            else Game.Dig.ReleaseDig();
            if (Input.GetKeyDown(KeyCode.Q)) Game.Crew.ToggleCarry();
            if (Input.GetKey(KeyCode.R)) Game.Crew.HandCharge(Aimed, Time.deltaTime);
        }

        void StuckSafety()
        {
            bool wantsMove = Mathf.Abs(Input.GetAxisRaw("Horizontal")) + Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.5f;
            float moved = new Vector2(cc.velocity.x, cc.velocity.z).magnitude;
            if (cc.isGrounded && moved > 0.5f) { goodTimer += Time.deltaTime; if (goodTimer > 0.5f) { lastGood = transform.position; goodTimer = 0; } }
            if (wantsMove && moved < 0.05f) stuckTimer += Time.deltaTime; else stuckTimer = 0f;
            if (stuckTimer > 1.6f)
            {
                stuckTimer = 0f;
                cc.enabled = false;
                transform.position += Vector3.up * 0.6f + (lastGood - transform.position).normalized * 0.4f;
                cc.enabled = true;
            }
            if (transform.position.y < -25f) Teleport(lastGood + Vector3.up, Yaw);
        }

        /// <summary>Hostile feral lunge or cave-in damage, as a fraction of the suit reserve.</summary>
        public void Hurt(float suitPercent, string reason)
        {
            if (reason == "lunge") { if (lungeCooldown > 0f) return; lungeCooldown = GameConfig.HostileCooldown; }
            Game.State.suit = Mathf.Max(0f, Game.State.suit - suitPercent);
            Game.Audio.Play("hurt", 0.8f);
            if (Game.State.suit <= 0f) Game.Story.Die(reason == "lunge" ? "A feral tore your suit open." : "Your suit ran dry under the rubble.");
        }

        public void PushTo(Vector3 p)
        {
            cc.enabled = false; transform.position = p + Vector3.up * 0.1f; cc.enabled = true;
        }
    }
}
