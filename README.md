# PICO-DISX

A VR disc golf game for PICO (and Meta Quest), built by Ruscella Immersive for the
[PICO Space Program "Build with AI"](https://pico-space-program.devpost.com/) hackathon.

- **Track:** Unity
- **Categories:** Best Use of Agentic Workflow, Best Use of Frontier Models
- **Submission deadline:** February 1, 2027, 12:00 pm PT

## Repository layout

```text
PICO-DISX/
├── DiscGolf/              Unity project (open this folder in Unity Hub)
│   ├── Assets/
│   │   ├── _Project/      our scenes, scripts, prefabs, materials, audio
│   │   └── ThirdParty/    imported asset packs, kept separate
│   ├── Packages/          PICO Unity SDK + XR packages (manifest.json)
│   └── ProjectSettings/
├── docs/
│   ├── ai-log.md          AI tools, models and key prompts (required for judging)
│   └── build.md           build-and-run steps for judges
├── .gitattributes         Git LFS rules + Unity YAML merge settings
└── .gitignore             Unity ignore rules
```

The `DiscGolf/` Unity project is created from PICO's OpenXR template
([Pico-Developer/PICO-Unity-Project-Templates](https://github.com/Pico-Developer/PICO-Unity-Project-Templates)).

## Toolchain

| Tool | Version |
| --- | --- |
| Unity Editor | 6000.3.25f1 (matches PICO templates; confirm with `pico-cli setup`) |
| PICO CLI | `@picoxr/pico-cli` 1.0.0 (Node.js 20+) |
| PICO Unity SDK | `com.bytedance.pico.xr` via PICO-Unity-SDK |
| XR provider | Unity OpenXR (keeps Meta Quest builds possible) |
| Test target | PICO Emulator (`pico-cli emulator start`) |

## First-time setup (Windows)

1. Install [Git LFS](https://git-lfs.com/) and run `git lfs install` once.
2. Install Node.js 20+, then `npm install -g @picoxr/pico-cli`.
3. `pico-cli setup --platform unity --agent-tool claude-code`, then `pico-cli doctor`.
4. Clone this repo and open `DiscGolf/` in Unity Hub.
5. Set Editor > Project Settings > Editor > Asset Serialization to **Force Text** (template default).

See [docs/build.md](docs/build.md) to build and run in the emulator.

## License

To be chosen before submission (the rules require a license shown in the repo's About section).
