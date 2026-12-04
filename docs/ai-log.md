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
