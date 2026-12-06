using System;
using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// The one input layer every throw goes through. It picks the active source (hands, controller
    /// or Caddie aim-and-flick), applies the forgiveness settings, and launches the disc. Sources
    /// never launch discs themselves, so flight, scoring and the AI caddie see the same data
    /// whichever way the player threw.
    /// </summary>
    public class ThrowInput : MonoBehaviour
    {
        public static ThrowInput Instance { get; private set; }

        [Header("Mode")]
        public ThrowInputMode Mode = ThrowInputMode.Auto;
        public bool RightHanded = true;

        [Header("Sources, in Auto priority order")]
        public ThrowSourceBase[] Sources;

        [Header("Shared")]
        public DiscBag Bag;
        [Tooltip("What aim assist nudges toward, normally the basket.")]
        public Transform AimTarget;

        [Header("Difficulty: putting help near the basket only")]
        public GameDifficulty Difficulty = GameDifficulty.Medium;
        public PuttingHelp EasyPutting = new PuttingHelp { Radius = 10f, Strength = 0.6f };
        public PuttingHelp MediumPutting = new PuttingHelp { Radius = 5f, Strength = 0.3f };
        public PuttingHelp HardPutting = new PuttingHelp { Radius = 0f, Strength = 0f };
        [Tooltip("Height of the basket chains above the AimTarget's origin (m).")]
        public float ChainsHeight = 1.0f;

        [Header("Forgiveness")]
        [Tooltip("Indoor throws are short and slow; scale hand speed so 30 m+ holes are reachable.")]
        [Range(1f, 3f)] public float ArmSpeedScale = 1.7f;
        [Tooltip("Max degrees a throw is nudged toward the target line. 0 = off.")]
        [Range(0f, 15f)] public float AimAssistDegrees = 5f;
        [Tooltip("Hand speeds above this are tracking spikes, not throws (m/s, before scaling).")]
        public float WobbleClampSpeed = 25f;
        [Tooltip("Releases slower than this return to the hand as a practice throw (m/s, before scaling).")]
        public float MinThrowSpeed = 0.8f;

        public ThrowSourceBase ActiveSource { get; private set; }
        public ThrowRelease LastRelease { get; private set; }
        public bool HasThrown { get; private set; }
        public DiscFlight LastDisc { get; private set; }
        public string LastResult { get; private set; } = "No throws yet";
        public int ThrowCount { get; private set; }

        /// <summary>A disc left the hand (not raised for practice throws).</summary>
        public event Action<ThrowRelease, DiscFlight> Thrown;
        /// <summary>The last thrown disc came to rest.</summary>
        public event Action<DiscFlight> Landed;
        public event Action<GameDifficulty> DifficultyChanged;

        const string DifficultyPref = "disx.difficulty";

        public PuttingHelp Putting => Difficulty == GameDifficulty.Easy ? EasyPutting
                                    : Difficulty == GameDifficulty.Medium ? MediumPutting
                                    : HardPutting;

        void Awake()
        {
            Instance = this;
            foreach (var s in Sources) if (s != null) s.Hub = this;
            if (PlayerPrefs.HasKey(DifficultyPref))
                Difficulty = (GameDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(DifficultyPref), 0, 2);
        }

        void Start()
        {
            // Draw the putting-help zone with the Caddie reticle's unlit material.
            Material ringMat = null;
            foreach (var s in Sources)
                if (s is CaddieThrowSource c && c.ReticleRenderer != null) ringMat = c.ReticleRenderer.sharedMaterial;
            if (AimTarget != null) PuttZoneRing.Create(this, ringMat);
        }

        public void SetDifficulty(GameDifficulty d)
        {
            Difficulty = d;
            PlayerPrefs.SetInt(DifficultyPref, (int)d);
            PlayerPrefs.Save();
            Debug.Log($"[DISX] Difficulty -> {d} (putting help {Putting.Strength * 100f:0}% within {Putting.Radius:0} m)");
            DifficultyChanged?.Invoke(d);
        }

        public void CycleDifficulty() => SetDifficulty((GameDifficulty)(((int)Difficulty + 1) % 3));

        /// <summary>Flat distance from a point to the basket, or infinity with no basket.</summary>
        public float DistanceToTarget(Vector3 from) =>
            AimTarget != null ? Vector3.Distance(Flatten(from), Flatten(AimTarget.position)) : float.PositiveInfinity;

        void Update()
        {
            var next = PickSource();
            if (next != ActiveSource)
            {
                if (ActiveSource != null) ActiveSource.SetActive(false);
                ActiveSource = next;
                if (ActiveSource != null) ActiveSource.SetActive(true);
                Debug.Log($"[DISX] Throw input -> {(ActiveSource != null ? ActiveSource.Mode.ToString() : "none")}");
            }
            if (Bag != null) Bag.RightHanded = RightHanded;
        }

        ThrowSourceBase PickSource()
        {
            // Keep a source that is mid-throw even if another becomes available.
            if (ActiveSource != null && ActiveSource.IsBusy) return ActiveSource;
            // Judges play in the PICO Emulator with a mouse: a real swing is impossible there, so
            // Auto means Caddie mode. Hands or Controller can still be picked by hand (M / left Y).
            var mode = Mode == ThrowInputMode.Auto && XRRig.IsEmulator ? ThrowInputMode.Caddie : Mode;
            foreach (var s in Sources)
            {
                if (s == null) continue;
                if (mode != ThrowInputMode.Auto && s.Mode != mode) continue;
                if (s.IsAvailable) return s;
            }
            return null;
        }

        public void CycleMode()
        {
            Mode = (ThrowInputMode)(((int)Mode + 1) % 4);
            Debug.Log($"[DISX] Throw mode set to {Mode}");
        }

        /// <summary>
        /// Called by a source when the disc leaves the hand. <paramref name="release"/> carries the
        /// raw measured velocity; forgiveness is applied here.
        /// </summary>
        public void Submit(ThrowRelease release, DiscFlight disc)
        {
            float rawSpeed = release.RawVelocity.magnitude;
            if (release.IsPractice || rawSpeed < MinThrowSpeed)
            {
                release.IsPractice = true;
                LastResult = $"Practice throw ({release.Source}, {rawSpeed:0.0} m/s): disc returned, not counted";
                Debug.Log("[DISX] " + LastResult);
                if (disc != null) Destroy(disc.gameObject);
                return;
            }

            Vector3 v = release.RawVelocity;
            if (release.Source != ThrowInputMode.Caddie) // Caddie mode already sets its own speed
            {
                if (rawSpeed > WobbleClampSpeed) v = v / rawSpeed * WobbleClampSpeed;
                v *= ArmSpeedScale;
            }
            if (AimTarget != null) v = ThrowMath.AimAssist(v, release.Position, AimTarget.position, AimAssistDegrees);

            var help = Putting;
            if (AimTarget != null && help.Strength > 0f && DistanceToTarget(release.Position) <= help.Radius)
            {
                Vector3 chains = AimTarget.position + Vector3.up * ChainsHeight;
                Vector3 helped = ThrowMath.PuttAssist(v, release.Position, chains, help.Strength, -DiscFlight.Gravity.y);
                if (helped != v) release.PuttAssist = help.Strength;
                v = helped;
            }
            release.Velocity = v;

            LastRelease = release;
            HasThrown = true;
            ThrowCount++;
            LastDisc = disc;
            LastResult = release.ToString();
            Debug.Log($"[DISX] Throw #{ThrowCount}: {release} disc={disc.Spec.Name}");

            disc.Landed += OnDiscLanded;
            disc.Launch(release);
            Thrown?.Invoke(release, disc);
        }

        void OnDiscLanded(DiscFlight disc)
        {
            disc.Landed -= OnDiscLanded;
            string where = AimTarget != null
                ? $", {Vector3.Distance(Flatten(disc.transform.position), Flatten(AimTarget.position)):0.0} m from target"
                : "";
            LastResult = $"{disc.Release.Source} {disc.Release.Type} with {disc.Spec.Name}: " +
                         $"{disc.HorizontalDistance:0.0} m in {disc.FlightTime:0.0} s{where}";
            Debug.Log("[DISX] Landed: " + LastResult);
            Landed?.Invoke(disc);
            Destroy(disc.gameObject, 8f);
        }

        static Vector3 Flatten(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }

    [Serializable]
    public struct PuttingHelp
    {
        [Tooltip("Help only applies when the throw starts this close to the basket (m).")]
        public float Radius;
        [Tooltip("0 = none, 1 = perfect line and pace.")]
        [Range(0f, 1f)] public float Strength;
    }

    /// <summary>Base for anything that can produce a throw.</summary>
    public abstract class ThrowSourceBase : MonoBehaviour
    {
        [NonSerialized] public ThrowInput Hub;
        public abstract ThrowInputMode Mode { get; }
        /// <summary>Can this source be used right now (device tracked, etc.)?</summary>
        public abstract bool IsAvailable { get; }
        /// <summary>Holding a disc or mid-gesture: don't switch away.</summary>
        public virtual bool IsBusy => false;
        public bool IsActiveSource { get; private set; }
        /// <summary>One line for the diagnostics panel.</summary>
        public abstract string Status { get; }

        public void SetActive(bool active)
        {
            IsActiveSource = active;
            OnActiveChanged(active);
        }

        protected virtual void OnActiveChanged(bool active) { }

        protected bool RightHanded => Hub == null || Hub.RightHanded;
        protected XRRig Rig => XRRig.Instance;
    }
}
