using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DiscGolf.Diagnostics
{
    /// <summary>
    /// Development builds only, and only when a "disx_bisect" file sits in the app's files folder
    /// (pushed with adb): once the world is up, switches one part of the picture off at a time for a
    /// few seconds and logs the average frame time of each step as "[DISX] Bisect:". Finds what makes
    /// a headset slow without a rebuild per guess. The player only needs to wear the headset.
    /// </summary>
    public class DisxBisect : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Debug.isDebugBuild || Application.isEditor) return;
            if (!System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "disx_bisect"))) return;
            var go = new GameObject("Disx Bisect");
            DontDestroyOnLoad(go);
            go.AddComponent<DisxBisect>();
        }

        const float Settle = 1f, Measure = 3f;
        ProfilerRecorder _tris, _draws;
        readonly FrameTiming[] _ft = new FrameTiming[1];

        void OnEnable()
        {
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        }
        void OnDisable() { _tris.Dispose(); _draws.Dispose(); }

        IEnumerator Start()
        {
            // Wait for the landscape, then for the build hitches to pass.
            while (FindShader("DiscGolf/Landscape").Count < 20) yield return new WaitForSeconds(1f);
            Debug.Log("[DISX] Bisect: world is up, starting in 8 s");
            yield return new WaitForSeconds(8f);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            bool lite0 = Shader.IsKeywordEnabled(DiscGolf.World.DisxLook.LiteKeyword);
            Debug.Log($"[DISX] Bisect: lite ground is {(lite0 ? "on" : "off")} for this tier");
            System.Action lite = () => DiscGolf.World.DisxLook.SetLiteGround(true);
            System.Action back = () => DiscGolf.World.DisxLook.SetLiteGround(lite0);
            for (int round = 0; round < 2; round++)
            {
                yield return Step("as shipped", null, null);
                yield return Step("full ground", () => DiscGolf.World.DisxLook.SetLiteGround(false), back);
                yield return Step("lite ground", lite, back);
                if (urp != null)
                {
                    float rs = urp.renderScale, sd = urp.shadowDistance; int ms = urp.msaaSampleCount;
                    yield return Step("lite + scale 0.9", () => { lite(); urp.renderScale = 0.9f; }, () => { back(); urp.renderScale = rs; });
                    yield return Step("lite + scale 0.8", () => { lite(); urp.renderScale = 0.8f; }, () => { back(); urp.renderScale = rs; });
                    yield return Step("lite + shadows 30 m", () => { lite(); urp.shadowDistance = 30f; }, () => { back(); urp.shadowDistance = sd; });
                    yield return Step("lite + MSAA 2x", () => { lite(); urp.msaaSampleCount = 2; }, () => { back(); urp.msaaSampleCount = ms; });
                }
                yield return Hide("landscape off", "DiscGolf/Landscape");
            }
            Debug.Log("[DISX] Bisect: done");
        }

        IEnumerator Hide(string label, params string[] shaders)
        {
            var list = new List<Renderer>();
            foreach (var s in shaders) list.AddRange(FindShader(s));
            var was = new bool[list.Count];
            yield return Step($"{label} ({list.Count} renderers)",
                () => { for (int i = 0; i < list.Count; i++) { was[i] = list[i].enabled; list[i].enabled = false; } },
                () => { for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = was[i]; });
        }

        IEnumerator Step(string label, System.Action on, System.Action off)
        {
            on?.Invoke();
            yield return new WaitForSeconds(Settle);
            float sum = 0f, worst = 0f, gpu = 0f; int n = 0, gn = 0; double tris = 0, draws = 0;
            float end = Time.realtimeSinceStartup + Measure;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime * 1000f;
                sum += dt; worst = Mathf.Max(worst, dt); n++;
                tris += _tris.LastValue; draws += _draws.LastValue;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _ft) > 0 && _ft[0].gpuFrameTime > 0) { gpu += (float)_ft[0].gpuFrameTime; gn++; }
            }
            off?.Invoke();
            n = Mathf.Max(n, 1);
            Debug.Log($"[DISX] Bisect: {label}: frame {sum / n:F1} ms (worst {worst:F0}), gpu {(gn > 0 ? (gpu / gn).ToString("F1") : "na")} ms, draws {draws / n:F0}, tris {tris / n / 1000:F0}k");
        }

        static List<Renderer> FindShader(string shader)
        {
            var list = new List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m != null && m.shader != null && m.shader.name == shader && r.enabled) list.Add(r);
            }
            return list;
        }
    }
}
