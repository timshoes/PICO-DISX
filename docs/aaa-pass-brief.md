# AAA visual pass, 30 Dec 2026: shared brief for every helper

Read CLAUDE.md in the repo root first; its rules hold (generated in code, nothing imported,
recipe-driven, mobile VR: single-pass multiview, 4x MSAA, no full-screen post, no depth/opaque
texture copies, no SSR, tone mapping inside shaders, no shimmer). Targets: Quest 2 at 72 Hz
(Light tier), Quest 3 / PICO 4 (Full), PICO Space Pro (Ultra). Every seed must look good.

Tim (a designer, not a programmer) sent a long "make it AAA" checklist of rendering techniques.
Use it as a checklist against OUR engine: build what a mobile VR headset can run, get the same
look a cheaper way where the real technique cannot run (no ray tracing, no screen-space effects,
no post stack), and skip what adds nothing to a calm, sunlit disc golf landscape. "Don't make it
too bloated": prefer a few ALU in an existing shader over a new pass, a texture or a new system.

## How to work
- Edit ONLY the files your area owns (listed in your task). Other helpers are editing other files
  in the same folder at the same time. If you need something in a file you don't own, don't edit
  it: say so in your report.
- Shared hooks already exist:
  - `WorldRecipe` is now `partial`. Put your new recipe fields in your own file
    `Scripts/World/WorldRecipe.<Area>.cs` (`public partial class WorldRecipe` in namespace
    DiscGolf.World, [Serializable] is on the main part). Each field: plain, JSON-friendly, with a
    [Tooltip], a default, and a clamp in a `Clamp<Area>()` method you write there.
  - `DisxLook` (Scripts/World/DisxLook.cs) calls `static partial void <Area>(WorldRecipe r)` once
    the sky is set up. Implement it in `Scripts/World/DisxLook.<Area>.cs` (`public static partial
    class DisxLook`): clamp your fields and set your shader globals there with Shader.SetGlobal*.
  - `LandscapeCommon.hlsl` (do not edit; the lighting helper owns it) now has
    `half DisxCloudShade(float3 positionWS)`: multiply the sun light by it for drifting cloud
    shadows. Globals `_DisxCloudShadow` (strength) and `_DisxCloudDrift` (m/s) are set by the
    lighting part.
- Do NOT run Unity, builds or the emulator: only one Unity may run at a time on this 16 GB PC and
  the lead runs the batch checks (compile, snapshots of seeds 1/5/9, tests, APKs). So be careful:
  your C# and HLSL must compile first time. Match the existing shader structure (CBUFFER, multiview
  macros UNITY_VERTEX_OUTPUT_STEREO etc., half precision). Keep the SRP Batcher compatible (all
  material properties inside the UnityPerMaterial CBUFFER, identical in every pass).
- Keep Light tier cheap: gate expensive bits on a shader keyword or a global the tier sets, or make
  them scale with a global you set to 0 on Light. Never add per-pixel loops.
- Trunks and limbs stay still in wind; only needles, leaves, grass, flowers and water move.
- Comments in the code: short, plain, say why. No model names anywhere.
- No git commits: the lead commits.

## Your report (final message)
1. Files changed, and for each a one-line what and why.
2. The checklist items from Tim's list in your area, each marked IN (what you built), CHEAPER
   (what look you got another way), ALREADY (the engine had it) or SKIPPED (one-line reason).
3. Anything the lead must wire or check (e.g. a value to set on a tier, a file you needed).
4. Your estimate of GPU cost on Quest 2 (e.g. "+6 ALU per grass pixel").
