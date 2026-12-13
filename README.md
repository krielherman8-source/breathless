# Breathless

**Current version: v0.5.1 (Unity port, optimized)** (pre-release; builds stay on v0.x and v1.0 is reserved for the official release).

First-person survival game (Subnautica-style view, Oxygen Not Included-style systems). Oxygen management is the core. A new game starts at a crashed escape pod with the objective FIND SHELTER, and the objective chain ends at BREATHING ROOM.

- `index.html` — the whole game (Three.js, `lib/three.module.js`). Serve this folder with `python3 -m http.server <port>` (for example 8766) and open `http://localhost:<port>/`.
- `DESIGN.md` — design brief, user rules and per-slice build log.
- `play/` — screenshots, selftest results and test scripts. Run selftests with `?selftest` (CDP runner `play/run_selftest.mjs`). `?playthrough` runs the scripted new-game → ending playthrough; `?playthrough&labor` does the same with crew labour instead of scrap top-ups. `play/run_deathflow.mjs` checks the death screen's continue and new-game paths.
- `.backup/` — snapshots of index.html before each slice.

## Version history
Older builds were labelled "prototype X.Y" or "vX.Y". Read them as **v0.X.Y**: prototype 0.1-0.9 = v0.0.x, 1.x = v0.1.x, 2.x (to 2.9.1) = v0.2.x, and v3.0-v3.3 = v0.3.0-v0.3.3. Builds since then are v0.3.4, v0.3.5, v0.3.6, v0.3.7, v0.3.8 (Cell 4 landfill methane power) v0.3.9 (crew-labour pacing with a bench queue) v0.4.0 (crew routes between sealed zones) and v0.4.1 (current, cave-ins, shoring and dig breaches). Old saves still load. The full table is in `DESIGN.md`.

## v0.4.1: cave-ins, shoring and breaches (slice 43)
- **Rock stress**: a soft roof spanning more than 2 cells from a wall or support builds stress (0.02/s per extra cell). Dust appears at about 15 s, a creak and one LUCID line at about 30 s, and the roof falls at about 50 s (span 3). It is never random, and rock roofs never fall.
- **Cave-in**: a 3×3 footprint refills as rubble. Whoever is under it loses 30 % suit reserve or (crew) goes DOWN. Pipes and hoses pinch until dug clear, and cables stay broken until repaired. Crew re-plan around the fall or refuse cleanly.
- **Shoring prop**: costs 2 scrap and holds radius 1. +3 scrap upgrades it to T2 (header beam and braces, radius 2, 6→12 parts).
- **Rubble**: re-digs at 0.6× the time for scrap or ore.
- **Breaches**: digging into ARK-01's east hull opens a hole that equalises air with the drift pocket and hisses. ARK-01 drains in about 70 s, or 10 % as fast under rubble. Patch it by holding [E] (wall patch: 4 scrap, 1.5 s; bare scrap: 3 scrap, 4 s). LUCID gives one hint before the first breach.
- **Saves**: rubble, props, breaches and stress are saved. Old saves grandfather their existing spans.
- **Judgement calls**:
  - Breaches only happen where a hull exists.
  - Occupants are hurt rather than entombed.
  - Tells stay missable.
  - Nothing is free.
- **Tests**: selftest slice43. Full selftest 3×: 206/1 (the expected `slice8.A_noLink.remoteOk`). Playthroughs won: normal at 736 s (econ 824 s) and `&labor` at 1098 s (econ 1111 s), both with 0 collapses. Screenshots: `play/v041_s43_cavein.png`, `play/v041_s43_prop.png` and `play/v041_s43_breach.png`.

## v0.4.0: crew routes (slice 42)
- **Routes**: collared survivors (the crew) follow a zone and door graph across the base, the airlock, the surface lanes and ARK-01/02/03. There is a walk grid per zone (A* around colliders), and portals are the airlock doors and ARK hatches. On FOLLOW, crew walk through doors with you and ride the airlock with you. No more warping.
- **Doors**: crew cycle the airlock and hatches themselves. They wait for the cycle, the lock never has both doors open, and a crew member never cycles you outside. Bodies in the chamber ride along and don't block the lock.
- **Air**: a crew member crosses the surface only if its reserve covers the leg (×1.15 + 3 s). Otherwise the order is refused with a reason ("can't reach ARK-02: no air (needs 32s, has 6s)", "ARK-03 hatch sealed") and the job stays as it was. On the lane it turns back to the nearest refuge if its air won't last.
- **Orders to other zones**: `[Z]` on the LUCID or monitor crew panel picks the site (HERE, BASE, ARK-01/02/03). For example, LABOR @ ARK-02 walks the crew member to the ARK-02 bench.
- **Save/load mid-trip**: the trip goal is saved, and on load the crew member re-plans from where it stands.
- **Judgement calls**:
  - Crew lock cycles are quiet and still cost lock air.
  - Refusals go to the monitor log only, so they stay missable.
  - ARK air is finite (a worker in ARK-02 uses it up).
  - Two crew going opposite ways take turns in roster order.
  - Same-room moves keep the old steering.
  - Nothing became free.
- **Tests**: selftest slice42 (door cycling, airlock safety, cross-zone order, save mid-path). Full selftest 3×: 196/1 (the expected `slice8.A_noLink.remoteOk`). Playthroughs won: normal at 827 s and `&labor` at 1118 s. Screenshots: `play/v040_s42_airlock.png` and `play/v040_s42_route.png`.

### v0.4.2 — cutscenes
Four skippable in-engine cutscenes (pod crash + wake-up, first collar, first ARK-03 feed, BREATHING ROOM ending). Once per save, [Space]/[Esc] to skip, Settings → Cutscenes to turn off; auto-skipped in selftest/playthrough. See DESIGN.md › v0.4.2.

## v0.5.0 (Unity Port)
The game now also exists as a native Unity 6 LTS project in `unity/` (URP, classic Input Manager), built for smooth desktop frame rates. The browser build (`index.html`) stays as the v0.4.2 reference.
- **Open it:** see `unity/HOW_TO_OPEN_IN_UNITY.md`. Open `Assets/Scenes/MainScene.unity` and press Play. **Breathless > Build Windows x64 (.exe)** makes a standalone build.
- **Scene:** one `BreathlessBootstrap` object builds everything at runtime: procedural PBR textures (albedo, normal, metallic/smoothness), fog, sun plus point and spot lights, emissive strips, cyan/red holograms, and URP Bloom, ACES tonemapping, vignette and colour grading. There are no external texture or audio files.
- **Systems ported:** crash pod start and FIND SHELTER, the two-door airlock interlock, zone air (O2/CO2/CH4) with breathing, the plant and filters, rich-air fire and the regulator, and pipes with the 20/30/75 % overload bands. Also ported: the sump with the hose reel and reservoirs; generator, landfill wellheads T1–T3, flare, turbine and the 7-pylon ARK-03 feed; and scan-to-unlock building with T1–T5 add-ons, the 4-job bench queue and labour scrap. Then feral survivors with cages, collars, docks and zone-graph pathing that refuses trips without enough air; cave-ins, shoring and the ARK-01 hull breach; the 10-step objective chain and BREATHING ROOM; 4 skippable cutscenes; procedural audio buses; the OnGUI HUD and settings; and JSON save with export and import.
- **Judgement calls:**
  - The workbench T5 add-on is the lathe, as in the built game; the "automated gantry" from the port brief is not used.
  - Digging is on the left mouse button in Unity (it was hold-[V] in the browser build).
  - Some browser-build depth is simplified in this first port: no conveyors, drill, refinery, LUCID torso or control room, and liquids pool as one level per dig rather than cell by cell. These are queued for the next v0.5.x passes.
  - Saves are a new JSON format, so browser saves do not carry over. Rows missing from a save load as stable, and saves without stability data grandfather existing spans.
- **Verification:** every script was compiled with the .NET 8 SDK against the UnityEngine 2021.3 reference assemblies plus URP and UnityEditor stubs, with warnings treated as errors: 0 errors and 0 warnings for both the runtime-only and the editor builds. Scene and meta GUIDs are cross-checked. It has not yet been opened in a real Unity editor (there is none on the build box).


## v0.5.1 (Unity Optimization Pass)
Performance only: nothing you see, hear or play changed. Graphics stay AAA, with the same textures, lights, fog, shadows and post-processing, and the High / Ultra / Ultra+ presets are unchanged. Numbers below are expectations from the code changes, not measurements: there is no Unity editor on the build box, so Granite's new FPS counter is the real test.
- **Draw calls:**
  - All motionless world meshes (bunker, airlock shell, ARK hulls, bluff, lane posts, boulders, landfill props) are combined with `StaticBatchingUtility.Combine`, grouped by material. Doors, hatches, the pod, the strobe lens, diggable cells, crew and machines stay separate. Colliders are untouched.
  - Every procedural material has GPU instancing on, and the SRP Batcher is forced on.
  - The 58k-vertex terrain is now 36 chunks (40x40 quads) with seamless analytic normals and tangents, so off-screen chunks are culled. It is built once and never rebuilt.
  - Expected: hundreds of separate world draws become a few dozen batches.
- **Shadows:** tiny decorative parts (strips, stripes, screens, lamps, holograms, particles) no longer cast shadows. Terrain, structures, the pod, crew and machines keep full shadows.
- **Lights:**
  - A new `LightCuller` runs 4x per second and switches off any light further than range + 45 m from the camera.
  - Bright lights (burning pod, strobes, floods) use range + 120 m so they never pop.
  - Interior lights of a zone you are not in use range + 12 m.
  - A point or spot light has a hard range and the dusk fog swallows anything past about 200 m, so this is visually lossless. The Sun and visor light are never culled.
  - URP per-object light cap is 6 / 8 / 8 on High / Ultra / Ultra+. This deviates from the suggested 4 / 6 / 8 on purpose: a cap of 4 would visibly change the bunker's lighting mood.
- **Camera:** clears to the dusk fog colour when the procedural skybox shader is unavailable, so the sky never flashes black.
- **Simulation tick rates:**
  - Run at 10 Hz: atmosphere flow, pipe flow and wear, power balance, crew decisions, bench labour and the craft queue.
  - Run at 5 Hz: rock stability and objective checks.
  - Stay every frame: player movement, mouse look, crew movement (smooth per-frame follow of the 10 Hz target), doors, cutscenes, audio, hologram scroll.
- **Per-frame allocations removed:**
  - The pipe update's shared-material `SetColor` call on every segment.
  - The power update's `new List` plus a lambda sort every frame (now a cached, sorted list).
  - String-concatenated link keys and a once-flag key that were built every frame in atmosphere, pipes and crew.
  - The build-ghost's per-frame `GetComponentsInChildren`, string key, `Array.IndexOf` boxing and reason strings.
  - Closures in the crew's cage check.
  - `PlayClipAtPoint`, which spawned a GameObject per sound (now a fixed pool of 18 audio sources).
- **Crew fix found along the way:** a refused order no longer re-plans and re-logs every frame. It waits 5 s.
- **HUD:** OnGUI runs several times per frame, so every label is now a cached string rebuilt about every 0.15 s from Update. Non-interactive drawing happens only on the Repaint pass, and the settings, craft and help text are cached.
- **Aim ray:** the interaction raycast runs on alternate frames (every frame in build mode or while digging), and the aimed-at component lookup is cached by collider.
- **Physics:** moving doors and crew colliders now have kinematic Rigidbodies, so moving them does not rebuild the static collision tree. Fixed timestep is 30 Hz because nothing uses rigid-body simulation.
- **Load time:** procedural textures are painted on all CPU cores (`Parallel.For`), and the CPU copy is dropped after upload (half the RAM, same pixels).
- **Editor:** URP asset creation sets the SRP Batcher and light cap, and `Repair URP Setup` only saves assets when something actually changed.
- **New:** Show FPS in Settings (and **F3**), on by default. It shows smoothed FPS, ms per frame and lights active/total.
- **Verification:** strict .NET 8 compile of every script against the UnityEngine 2021.3 reference assemblies plus URP and UnityEditor stubs, warnings as errors: 0 errors and 0 warnings both with and without `UNITY_EDITOR`.
