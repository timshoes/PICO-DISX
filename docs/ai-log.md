# AI log

The PICO Space Program rules require the submission to list every AI tool and model used,
and the sponsor may ask for prompt logs or chat history. Add an entry for each session.

## Tools and models

| Tool | Model | Used for |
| --- | --- | --- |
| Claude Code | Claude (Anthropic) | Planning, repo setup, Unity C# code |
| PICO CLI agent plugin | n/a | PICO knowledge server and Unity Editor bridge for Claude Code |
| PICO dev knowledge (pico-cli knowledge graph) | n/a | Looked up PICO Emulator limits, hand tracking and passthrough APIs |

## Session log

| Date | Tool | What it did | Link or prompt excerpt |
| --- | --- | --- | --- |
| 2026-12-02 | Claude Code | Read the hackathon rules, wrote the setup plan, created this repo skeleton (.gitignore, Git LFS, docs) | Project thread "Set up Unity PICO competition project" |
| 2026-12-04 | Claude Code | Sprint 1: wrote the ThrowInput layer (hands, controller, Caddie aim-and-flick), disc bag, flight model, passthrough/backdrop fallback, the built-in emulator diagnostics, the scene/settings/build editor script, and the day-one emulator test doc; built the APK and ran it in the PICO Emulator | Project thread "Sprint 1"; prompt: "Start Sprint 1 ... day-one PICO Emulator test ... hand-tracked throw prototype ... Caddie mode ... styled backdrop fallback" |
| 2026-12-04 | Claude Code | (reconstructed from git history) Caddie slingshot drag and sideways throws; webcam hand tracking verified in the emulator (26 joints) | Commits "Caddie mode: slingshot drag ...", "Emulator test: webcam hand tracking passes" |
| 2026-12-06 to 12-09 | Claude Code | (reconstructed) Difficulty levels with putting help; Sprint 2: a basket that catches discs, hole 1 from tee to basket with a score; basket to standard size, putts aim at the chains | Commits "Difficulty levels ...", "Sprint 2 ...", "Basket to standard dimensions ..." |
| 2026-12-14 to 12-16 | Claude Code | (reconstructed) Quest passthrough through Unity's Meta OpenXR package; four rounds of fixes from Tim's Quest 2 tests: pinch grip and reliable release, hand outlines, fly-to-hand, MR ground, tree obstacles, hand-only menu | Commits "Quest passthrough ...", "Hand throw from Tim's Quest test ...", "Second" to "Fourth Quest test ..." |
| 2026-12-27 | Claude Code | (reconstructed) Arrival from the scanned room into a generated valley with a 200-degree reveal; spatial audio synthesised in code; aim by looking; throw feel, open horizon, scorecard, disc bag, free redo, wind | Commits "Arrival and a generated valley ...", "Spatial audio made in code ...", "Throw feel ..." |
| 2026-12-28 | Claude Code | (reconstructed) Release judge; nine connected holes from a course recipe; course rules and a round simulator that plays every hole; scorecard; emulator and Caddie input fixes | Commits "Release judge ...", "Nine connected holes ...", "Course rules and a round simulator", "Round scorecard ..." |
| 2026-12-28 | Claude Code | (reconstructed) Environment passes: scanned CC0 surfaces, colour depth, wind, hoodoos and pines; sequoia limbs and ledged granite; water shallows and foam; generated trees, paths, stones and undergrowth; tap-in at the basket; lane-framing clumps; rock windows in rock fins; 70 to 90 m giant sequoias with still trunks; drive-through sequoia, hole 3 river and great rock window, denser forest (work in progress) | Project thread "Environment round 3"; Tim's comments pinned on the hole snapshots |
| 2026-12-28 | Claude Code | Rendering plan Phase 0, honest baseline: wrote CLAUDE.md with Tim's rules; Ultra tier for the PICO Space Pro (recognised by the "swan" product name the PICO SDK uses), device and GPU logging; foveated rendering on for PICO (eye-tracked on the Space Pro) and Quest; snapshots per tier and seeds 1, 5, 9 with new views (feet, pool edge, up a redwood, toward and away from the sun); found why foliage read its material values as zero (the first frame drawn after building the world in batch mode) and removed the hard-coded constants; development readout and log of frame times, draw calls, triangles, memory and world build time; fixed the drive-through tree colliders that cost 8 extra strokes on hole 4 in the round sim; PICO foveation call now runs only in the PICO build (it failed on Quest); development-only automated tour (enter the valley, turn and walk) for unattended frame-time runs; Quest 2 baseline: 72 fps steady, GPU about 9 ms of 13.9 ms; saved 13 look references from Tim and changed the Phase 1 light to between golden hour and midday | Tim's prompt "Make the PICO-DISX landscape look and feel real", Phase 0 |
