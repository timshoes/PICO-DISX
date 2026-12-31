# PICO-DISX: rules for every session

PICO-DISX is a VR disc golf game: Unity 6000.3.25f1, URP 17.3, OpenXR, PICO SDK, with Meta Quest
support from the same project. The landscape is generated from code at run time
(`DiscGolf/Assets/_Project/Scripts/World/*`). Tim, the owner, is a designer, not a programmer:
do the builds, installs, wiring and checks yourself, and report in plain language with pictures.

Hackathon deadline: 1 February 2027, 12:00 pm PT. Keep the game shippable after every phase.

## The place we are making

One continuous landscape, nine holes, walked from first tee to last basket. Yosemite meets the
Arizona desert in a clear, bright light between golden hour and midday (Tim, 28 Dec 2026: "some
shadows, some sun rays, but not too saturated with gold"; references in `docs/look-refs`): deep blue
sky with white clouds, natural greens, sunlit granite walls with cool blue shade, swirling red
slickrock, giant redwoods with light falling between them, long grass moving in waves, wildflowers,
still pools holding the sky, waterfalls with drifting mist and a rainbow. Quiet, spacious, warm and
alive. Realistic, not stylised. The areas flow into one another: realistically rendered but not bound
by real geography (Tim: "realistic, but doesn't have to be natural ... a beautiful, supernatural
landscape that gives the player a calm experience"). Later courses may keep to one area (nine holes
in the redwoods, nine in the desert), so the recipe should allow that; don't build it yet. Rare
wildlife comes in Phase 5. The hole 6 slot canyon is the bar everything else must meet.

## Rules that hold throughout

- **Improve the existing engine.** Do not replace it or start a second one.
- **Generated, not imported.** No new third-party models, textures, terrain or vegetation packs.
  The nine existing CC0 scans may stay, be repacked or shrink. New textures are made in code.
  Environment assets in the APK must not grow beyond their size on 28 December 2026.
- **Recipe-driven.** Every new look setting (rock style, grass height, flower density, water colour,
  tree mix and so on) is a plain, JSON-friendly field on `WorldRecipe`, `HoleRecipe` or a biome
  recipe, with a default and a clamped safe range. The same recipe and seed always give the same
  world. (An AI will later write courses from players' requests; don't build that now.)
- **Every seed must look good**, not only seed 1. Check seeds 1, 5 and 9 at least.
- **Play is protected.** `HeightAt`, the colliders and what the player sees must agree. Keep
  fairways clear, tees and baskets level, and the water and relief rules working. Self Test, Swing
  Test and Round Sim must pass after every phase.
- **Trunks and limbs stay still in the wind.** Only needles, leaves, grass, flowers and water move.
- **Right for mobile VR.** Correct in both eyes with single-pass (multiview) rendering and 4x MSAA.
  Avoid full-screen post-processing, opaque-texture and depth-texture copies, screen-space
  reflections, real-time planar reflections and large stacks of transparent layers. Tone mapping is
  done inside the shaders. Any exception: measure it and ask Tim first.
- **No shimmer, popping or crawling edges.** In a headset these break the illusion faster than low detail.

## Devices and tiers (`Scripts/World/DeviceQuality.cs`)

| Tier | Devices | Goal |
| --- | --- | --- |
| Ultra | PICO Space Pro | Hero version: 90 Hz, eye-tracked foveation |
| Full | Quest 3 / 3S, PICO 4 family | Same world, less density and distance |
| Light | Quest 2, PICO Emulator | Same world, clearly reduced; steady 72 Hz |

- The Space Pro is recognised the way PICO's SDK does it (`PXR_PerformancePack`): product name
  starting with "swan" (code name Project Swan). Fallback: Adreno 8xx GPU. Every launch logs the
  device and GPU strings. The emulator stays on Light.
- Don't render at the Space Pro's full panel resolution; use foveation and tune render scale.
- We have no Space Pro to test on. Never claim its performance is proven: say "measured on Quest 2"
  or "estimated". The PICO Emulator proves things run; it says nothing about frame rate.

## Performance limits (starting targets; correct them from measurements and tell Tim)

- Light: steady 72 Hz on Quest 2. Full: steady 72 Hz, aiming for 90. Ultra: 90 Hz with at least
  20 percent GPU time spare (planned).
- World generation must not stall the headset; stay within twice the Quest 2 build time measured
  in Phase 0.
- When something is too slow, cut in this order: distant density, shadow distance, render scale,
  near density. Keep the light, the grass at the player's feet and the water until last.

## How work is done

- Work in phases (see the rendering plan in `docs/rendering-plan.md` if present, or Tim's prompt of
  28 December 2026). Finish a phase, prove it, commit it, then stop and show Tim before the next.
- Proving a phase:
  1. Self Test, Swing Test and Round Sim pass; no compile errors or broken materials.
  2. Same snapshots before and after, side by side in `Builds/Review/phase-N/`.
  3. Look at the images critically: for each view name the three things that look most fake, fix
     them, take the pictures again. At least two rounds before showing Tim.
  4. Build a fresh APK and check its timestamp is newer than the last code change.
  5. If a Quest 2 is connected: install, run, record frame times while walking and turning. If
     not, say performance is untested.
  6. Commit the working state. Never revert or discard work without asking Tim.
  7. Add an entry to `docs/ai-log.md` (the hackathon requires an AI-usage log).
- If something breaks, diagnose from the real code and logs first, then make one fix at a time.

## Practical notes

- Batch helper: `unity.sh <Method> <log>` in the session scratchpad runs Unity in batch mode; logs
  go to `DiscGolf/Logs/<log>.log`. One batch at a time. "EmitExceptionAsError" lines in every log
  are harmless; grep for `error CS`.
- Batch methods: `DiscGolf.EditorTools.DiscGolfSetup.BuildThrowLabScene`, `.BuildPico`, `.BuildQuest`;
  `DiscGolf.EditorTools.DiscGolfSnapshot.Shots` (env `DISX_TIER`, `DISX_SEEDS`, `DISX_HOLES`; output
  `Builds/Snapshots/<tier>/seed<N>/`); `DiscGolf.EditorTools.DiscGolfRoundSim.Rounds` (env
  `DISX_SEEDS`, `DISX_TRACE`); `DiscGolf.EditorTools.DiscGolfSelfTest.PuttSweep` (expect every "quick press" putt
  IN and about 71 putts caught); `DiscGolf.EditorTools.DiscGolfFlightTest.Run` (flight physics, all PASS;
  `tools/flightlab/make.sh` builds the keyboard practice field for a PC); `DiscGolf.EditorTools.DiscGolfSwingTest.SwingSweep`.
- `DiscGolf.EditorTools.DiscGolfPractice.BuildQuest` builds the practice field ("DISX Throwing", its own app id; output
  `Builds/PICO-DISX-practice-quest.apk`): flat ground, for judging throws without the landscape. Its log stays on the headset as `practice-log.txt`.
- Development builds show CPU/GPU frame time, draw calls, triangles, memory and world build time at
  the top of the diagnostics panel and log them every 10 s as `[DISX] Perf:`.
- The C: drive is nearly full: keep installs and caches on D:. Ask Tim before each install.
- The PC has 16 GB RAM: stop the PICO emulator before Unity builds. Keep the emulator muted.
- Commits: no model names or IDs in repository files, commit messages or PR text.
