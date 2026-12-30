using DiscGolf.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DiscGolf.Diagnostics
{
    /// <summary>
    /// Development builds only: CPU and GPU frame time, draw calls, triangles, memory and world
    /// build time. Shown at the top of the diagnostics panel (last second) and logged every 10
    /// seconds as one "[DISX] Perf: key=value ..." line covering the whole 10 s, so a run on a
    /// Quest 2 can be compared before and after a change straight from logcat.
    /// Frame times come from FrameTimingManager (the build turns on frame timing stats); draw calls
    /// and triangles from the render counters, which only development builds have.
    /// "late" counts frames that took more than 1.5 refresh intervals: the headset showed an old
    /// picture for at least one refresh (what a player feels as a stutter).
    /// </summary>
    public class PerfMonitor : MonoBehaviour
    {
        public static string Summary { get; private set; } = "";

        ProfilerRecorder _draws, _tris, _setPass, _mem, _gfxMem;
        readonly FrameTiming[] _timings = new FrameTiming[1];

        // The last second, for the panel.
        float _cpuSum, _gpuSum, _cpuMax, _gpuMax, _dtMax; int _n, _slow;
        float _nextSummary, _nextLog;
        float _cpu, _gpu, _cpuPeak, _gpuPeak, _dtPeak, _slowShare;

        // The 10-second window, for the log. Frame times are kept so the log can give percentiles.
        readonly float[] _frames = new float[2048];
        int _wN, _wLate, _wGpuN;
        float _wCpu, _wMain, _wRender, _wGpu, _wCpuMax, _wGpuMax, _wDtMax, _wStart = -1f;
        double _wDraws, _wSetPass, _wTris;
        long _wDrawsMax, _wTrisMax;
        bool _loggedSetup;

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
            float hz = TargetHz();
            bool late = dt > 1000f / Mathf.Max(60f, hz) * 1.5f;
            if (_wStart < 0f) _wStart = Time.unscaledTime;
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                float cpu = (float)_timings[0].cpuFrameTime, gpu = (float)_timings[0].gpuFrameTime;
                _cpuSum += cpu; _gpuSum += gpu; _cpuMax = Mathf.Max(_cpuMax, cpu); _gpuMax = Mathf.Max(_gpuMax, gpu);
                _wCpu += cpu; _wCpuMax = Mathf.Max(_wCpuMax, cpu);
                _wMain += (float)_timings[0].cpuMainThreadFrameTime; _wRender += (float)_timings[0].cpuRenderThreadFrameTime;
                if (gpu > 0f) { _wGpu += gpu; _wGpuMax = Mathf.Max(_wGpuMax, gpu); _wGpuN++; }
            }
            _dtMax = Mathf.Max(_dtMax, dt);
            if (late) { _slow++; _wLate++; }
            _n++;

            if (_wN < _frames.Length) _frames[_wN] = dt;
            _wN++;
            _wDtMax = Mathf.Max(_wDtMax, dt);
            long draws = _draws.LastValue, tris = _tris.LastValue;
            _wDraws += draws; _wSetPass += _setPass.LastValue; _wTris += tris;
            if (draws > _wDrawsMax) _wDrawsMax = draws;
            if (tris > _wTrisMax) _wTrisMax = tris;

            if (Time.unscaledTime >= _nextSummary && _n > 0)
            {
                _nextSummary = Time.unscaledTime + 1f;
                _cpu = _cpuSum / _n; _gpu = _gpuSum / _n; _cpuPeak = _cpuMax; _gpuPeak = _gpuMax; _dtPeak = _dtMax;
                _slowShare = _slow / (float)_n;
                _cpuSum = _gpuSum = _cpuMax = _gpuMax = _dtMax = 0f; _n = _slow = 0;
                var world = WorldGenerator.Instance;
                string gpuText = _gpuPeak > 0f ? _gpu.ToString("0.0") + " ms (peak " + _gpuPeak.ToString("0.0") + ")" : "n/a here (Quest: see VrApi App= in logcat)";
                Summary = $"{DeviceQuality.Current} tier, {hz:0} Hz target\n" +
                          $"CPU {_cpu:0.0} ms (peak {_cpuPeak:0.0})  GPU {gpuText}  worst frame {_dtPeak:0.0} ms, {_slowShare * 100f:0}% late\n" +
                          $"draws {_draws.LastValue}  set-pass {_setPass.LastValue}  triangles {_tris.LastValue / 1000}k\n" +
                          $"memory {_mem.LastValue / (1024 * 1024)} MB (graphics {_gfxMem.LastValue / (1024 * 1024)} MB)" +
                          (world != null ? $"  world built in {world.LastBuildSeconds:0.0} s" : "");
            }
            if (Time.unscaledTime >= _nextLog && _wN > 30)
            {
                _nextLog = Time.unscaledTime + 10f;
                LogWindow(hz);
            }
        }

        /// <summary>One line for the last ~10 s, in key=value form so two runs are easy to compare.</summary>
        void LogWindow(float hz)
        {
            if (!_loggedSetup) { _loggedSetup = true; Debug.Log("[DISX] Perf: setup " + Setup()); }
            int kept = Mathf.Min(_wN, _frames.Length);
            System.Array.Sort(_frames, 0, kept);
            float P(float q) => _frames[Mathf.Clamp(Mathf.FloorToInt(kept * q), 0, kept - 1)];
            float secs = Mathf.Max(0.001f, Time.unscaledTime - _wStart);
            float n = _wN;
            var world = WorldGenerator.Instance;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string gpu = _wGpuN > 0 ? (_wGpu / _wGpuN).ToString("0.0", inv) : "na";
            string gpuMax = _wGpuN > 0 ? _wGpuMax.ToString("0.0", inv) : "na";
            Debug.Log(string.Format(inv,
                "[DISX] Perf: tier={0} hz={1:0} fps={2:0.0} late={3:0.0}% worst={4:0.0} p50={5:0.0} p95={6:0.0} p99={7:0.0} " +
                "cpu={8:0.0} cpuMax={9:0.0} main={10:0.0} render={11:0.0} gpu={12} gpuMax={13} " +
                "draws={14:0} drawsMax={15} setpass={16:0} tris={17:0}k trisMax={18}k mem={19}MB gfx={20}MB build={21:0.0}s",
                DeviceQuality.Current, hz, n / secs, _wLate * 100f / n, _wDtMax, P(0.5f), P(0.95f), P(0.99f),
                _wCpu / n, _wCpuMax, _wMain / n, _wRender / n, gpu, gpuMax,
                _wDraws / n, _wDrawsMax, _wSetPass / n, _wTris / n / 1000.0, _wTrisMax / 1000,
                _mem.LastValue / (1024 * 1024), _gfxMem.LastValue / (1024 * 1024), world != null ? world.LastBuildSeconds : 0f));
            _wN = _wLate = _wGpuN = 0;
            _wCpu = _wMain = _wRender = _wGpu = _wCpuMax = _wGpuMax = _wDtMax = 0f;
            _wDraws = _wSetPass = _wTris = 0;
            _wDrawsMax = _wTrisMax = 0;
            _wStart = Time.unscaledTime;
        }

        /// <summary>The settings that decide image quality and cost, logged once so each run says what it measured.</summary>
        static string Setup()
        {
            string s = $"device '{SystemInfo.deviceModel}' GPU '{SystemInfo.graphicsDeviceName}' API {SystemInfo.graphicsDeviceType}";
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                s += $", scale {urp.renderScale:0.00}, MSAA {urp.msaaSampleCount}x, HDR {(urp.supportsHDR ? "on" : "off")}, shadows {urp.shadowDistance:0} m {urp.mainLightShadowmapResolution} px";
            s += $", eye texture {UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight}";
            return s;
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
