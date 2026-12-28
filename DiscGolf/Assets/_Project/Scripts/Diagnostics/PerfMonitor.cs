using DiscGolf.World;
using Unity.Profiling;
using UnityEngine;

namespace DiscGolf.Diagnostics
{
    /// <summary>
    /// Development builds only: CPU and GPU frame time, draw calls, triangles, memory and world
    /// build time. Shown at the top of the diagnostics panel and logged every 10 seconds as
    /// "[DISX] Perf: ...", so frame times can be read from logcat while walking and turning.
    /// Frame times come from FrameTimingManager (the build turns on frame timing stats); draw calls
    /// and triangles from the render counters, which only development builds have.
    /// </summary>
    public class PerfMonitor : MonoBehaviour
    {
        public static string Summary { get; private set; } = "";

        ProfilerRecorder _draws, _tris, _setPass, _mem, _gfxMem;
        readonly FrameTiming[] _timings = new FrameTiming[1];
        float _cpuSum, _gpuSum, _cpuMax, _gpuMax, _dtMax; int _n, _slow;
        float _nextSummary, _nextLog;
        float _cpu, _gpu, _cpuPeak, _gpuPeak, _dtPeak, _slowShare;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Debug.isDebugBuild || Application.isEditor) return;
            var go = new GameObject("Perf Monitor");
            DontDestroyOnLoad(go);
            go.AddComponent<PerfMonitor>();
        }

        void OnEnable()
        {
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            _gfxMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
        }

        void OnDisable()
        {
            _draws.Dispose(); _tris.Dispose(); _setPass.Dispose(); _mem.Dispose(); _gfxMem.Dispose();
        }

        Transform _tourRig; Vector3 _tourStart; float _tourT = -1f;

        /// <summary>
        /// Automated performance run (a disx_autoplay file put in the app's files folder by adb): once
        /// play starts, the rig turns slowly all the way round and walks up and down the first fairway,
        /// so frame times cover walking and turning without anyone in the headset.
        /// </summary>
        void Tour()
        {
            if (_tourT < 0f)
            {
                if (Time.frameCount % 60 != 0) return;
                if (!System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "disx_autoplay"))) return;
                var arrival = FindAnyObjectByType<DiscGolf.Course.ArrivalFlow>();
                if (arrival == null || arrival.Current != DiscGolf.Course.ArrivalFlow.Stage.Playing) return;
                var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
                if (origin == null) return;
                _tourRig = origin.transform; _tourStart = _tourRig.position; _tourT = 0f;
                Debug.Log("[DISX] Perf: automated tour started (turning 20 degrees a second, walking 25 m up and back)");
                return;
            }
            _tourT += Time.deltaTime;
            _tourRig.rotation = Quaternion.Euler(0f, _tourT * 20f, 0f);
            _tourRig.position = _tourStart + Vector3.forward * (Mathf.Sin(_tourT * 0.12f) * 25f);
        }

        void Update()
        {
            Tour();
            FrameTimingManager.CaptureFrameTimings();
            float dt = Time.unscaledDeltaTime * 1000f;
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                float cpu = (float)_timings[0].cpuFrameTime, gpu = (float)_timings[0].gpuFrameTime;
                _cpuSum += cpu; _gpuSum += gpu; _cpuMax = Mathf.Max(_cpuMax, cpu); _gpuMax = Mathf.Max(_gpuMax, gpu);
            }
            _dtMax = Mathf.Max(_dtMax, dt);
            float target = 1000f / Mathf.Max(60f, TargetHz());
            if (dt > target * 1.5f) _slow++;
            _n++;

            if (Time.unscaledTime >= _nextSummary && _n > 0)
            {
                _nextSummary = Time.unscaledTime + 1f;
                _cpu = _cpuSum / _n; _gpu = _gpuSum / _n; _cpuPeak = _cpuMax; _gpuPeak = _gpuMax; _dtPeak = _dtMax;
                _slowShare = _slow / (float)_n;
                _cpuSum = _gpuSum = _cpuMax = _gpuMax = _dtMax = 0f; _n = _slow = 0;
                var world = WorldGenerator.Instance;
                string gpuText = _gpuPeak > 0f ? _gpu.ToString("0.0") + " ms (peak " + _gpuPeak.ToString("0.0") + ")" : "n/a here (Quest: see VrApi App= in logcat)";
                Summary = $"{DeviceQuality.Current} tier, {TargetHz():0} Hz target\n" +
                          $"CPU {_cpu:0.0} ms (peak {_cpuPeak:0.0})  GPU {gpuText}  worst frame {_dtPeak:0.0} ms, {_slowShare * 100f:0}% late\n" +
                          $"draws {_draws.LastValue}  set-pass {_setPass.LastValue}  triangles {_tris.LastValue / 1000}k\n" +
                          $"memory {_mem.LastValue / (1024 * 1024)} MB (graphics {_gfxMem.LastValue / (1024 * 1024)} MB)" +
                          (world != null ? $"  world built in {world.LastBuildSeconds:0.0} s" : "");
            }
            if (Time.unscaledTime >= _nextLog && Summary.Length > 0)
            {
                _nextLog = Time.unscaledTime + 10f;
                Debug.Log("[DISX] Perf: " + Summary.Replace("\n", " | "));
            }
        }

        static float TargetHz()
        {
            float hz = 0f;
            try { if (UnityEngine.XR.XRDevice.refreshRate > 1f) hz = UnityEngine.XR.XRDevice.refreshRate; } catch { }
            if (hz <= 1f) hz = (float)Screen.currentResolution.refreshRateRatio.value;
            return hz > 1f ? hz : 72f;
        }
    }
}
