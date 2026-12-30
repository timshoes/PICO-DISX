using System;
using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// The one input layer every throw goes through. It picks the active source (hands, controller
    /// or Caddie aim-and-flick), applies the optional calibration (neutral by default), and launches the disc. Sources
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
        [Tooltip("What aim assist nudges toward, normally the basket (eye-gaze aiming moves it to where you look).")]
        public Transform AimTarget;
        /// <summary>The basket itself, whatever aim assist is nudging toward (set from AimTarget at start).</summary>
        public Transform Basket;

        [Header("Options (all neutral by default: the disc does what the hand did)")]
        [Tooltip("Optional calibration for players with little room to swing. 1 = your real hand speed.")]
        [Range(0.5f, 3f)] public float PowerCalibration = 1f;
        [Tooltip("Optional calibration of spin. 1 = as measured.")]
        [Range(0.5f, 2f)] public float SpinCalibration = 1f;
        [Tooltip("Optional: max degrees a throw is nudged toward the target. 0 = off.")]
        [Range(0f, 15f)] public float AimAssist = 0f;
        [Tooltip("Optional: a strong swing lets go of the disc by itself at its fastest point.")]
        public bool SelfRelease = false;
        [Tooltip("Releases slower than this return to the hand as a practice throw (m/s, before scaling).")]
        public float MinThrowSpeed = 0.8f;

        public ThrowSourceBase ActiveSource { get; private set; }
        public ThrowRelease LastRelease { get; private set; }
        public bool HasThrown { get; private set; }
        public DiscFlight LastDisc { get; private set; }
        public string LastResult { get; private set; } = "No throws yet";
        public int ThrowCount { get; private set; }

        /// <summary>
        /// While set, no new throw can start (the hole flow sets it from release until the player
        /// is at the lie). <see cref="LockReason"/> says why, for the panel and the aim line.
        /// </summary>
        public bool ThrowsLocked { get; private set; }
        public string LockReason { get; private set; } = "";

        public void LockThrows(string reason) { ThrowsLocked = true; LockReason = reason; }
        public void UnlockThrows() { ThrowsLocked = false; LockReason = ""; }

        /// <summary>A disc left the hand (not raised for practice throws).</summary>
        public event Action<ThrowRelease, DiscFlight> Thrown;
        /// <summary>The last thrown disc came to rest.</summary>
        public event Action<DiscFlight> Landed;

        void Awake()
        {
            Instance = this;
            if (Basket == null) Basket = AimTarget;
            foreach (var s in Sources) if (s != null) s.Hub = this;
            if (GetComponent<ThrowReadout>() == null) gameObject.AddComponent<ThrowReadout>();
        }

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

        /// <summary>Something the player should know about a throw that did not count (shown in the readout).</summary>
        public event System.Action<string> Notice;
        public void Tell(string message)
        {
            LastResult = message;
            Debug.Log("[DISX] " + message);
            Notice?.Invoke(message);
        }

        /// <summary>
        /// Called by a source when the disc leaves the hand. <paramref name="release"/> carries the
        /// raw measured velocity; optional calibration is applied here.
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
                // Putts always stay as thrown. A faster throw spins faster too, as a real one would.
                float power = release.Type == ThrowType.Putt ? 1f : PowerCalibration;
                v *= power;
                release.SpinRps *= power * SpinCalibration;
            }
            // Caddie aims exactly where the player pointed; only real swings get the nudge.
            if (AimTarget != null && release.Source != ThrowInputMode.Caddie) v = ThrowMath.AimAssist(v, release.Position, AimTarget.position, AimAssist);
            release.Velocity = v;

            LastRelease = release;
            HasThrown = true;
            ThrowCount++;
            LastDisc = disc;
            LastResult = release.ToString();
            Debug.Log($"[DISX] Throw #{ThrowCount}: {release} disc={disc.Spec.Name}");

            disc.Landed += OnDiscLanded;
            if (!_onCourse.Contains(disc)) _onCourse.Add(disc);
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
            // The disc stays where it landed (it marks the lie) until it is picked up, or a new
            // disc is taken from the bag and this one goes back in.
            if (disc.InBasket) _basketDiscs.Add(disc);
            else { if (LieDisc != null && LieDisc != disc) Destroy(LieDisc.gameObject); LieDisc = disc; }
            Landed?.Invoke(disc);
        }

        readonly List<DiscFlight> _basketDiscs = new List<DiscFlight>();

        /// <summary>The disc lying at the player's lie, waiting to be picked up.</summary>
        public DiscFlight LieDisc { get; private set; }

        /// <summary>The player picked the lie disc up: it is in the hand now.</summary>
        public void PickUpLieDisc()
        {
            if (LieDisc == null) return;
            LieDisc.transform.SetParent(null, true);
            LieDisc.SetHeld();
            _onCourse.Remove(LieDisc);
            LieDisc = null;
        }

        /// <summary>A new disc came out of the bag (or the hole restarted): the lie disc goes back in.</summary>
        public void ReturnLieDiscToBag()
        {
            if (LieDisc != null) Destroy(LieDisc.gameObject);
            LieDisc = null;
            // Also any earlier disc that never settled (rolled away, stuck): only basket discs stay.
            for (int i = _onCourse.Count - 1; i >= 0; i--)
            {
                var d = _onCourse[i];
                if (d == null) { _onCourse.RemoveAt(i); continue; }
                if (d.InBasket || d.Current == DiscFlight.State.Flying) continue;
                Destroy(d.gameObject);
                _onCourse.RemoveAt(i);
            }
        }

        readonly List<DiscFlight> _onCourse = new List<DiscFlight>();

        /// <summary>
        /// Is this disc out of the bag right now: in a hand, in the air, or on the ground? The bag
        /// doesn't offer a disc that is out (one of each disc, like a real bag).
        /// </summary>
        public bool IsDiscOut(DiscSpec spec)
        {
            if (spec == null) return false;
            if (LieDisc != null && LieDisc.Spec == spec) return true;
            foreach (var d in _onCourse) if (d != null && !d.InBasket && d.Spec == spec) return true;
            if (Sources != null) foreach (var s in Sources) if (s != null && s.HeldDisc != null && s.HeldDisc.Spec == spec) return true;
            return false;
        }

        /// <summary>A tap-in: the disc in the hand goes in the basket (it is not thrown).</summary>
        public void ClearHandsForTapIn()
        {
            if (Sources == null) return;
            foreach (var s in Sources)
            {
                if (s == null) continue;
                var d = s.HeldDisc;
                s.ClearHand();
                if (d != null) Destroy(d.gameObject);
            }
        }

        /// <summary>Clear every disc on the course, for a new hole.</summary>
        public void ClearDiscs()
        {
            if (Sources != null) foreach (var s in Sources) if (s != null) s.ClearHand();
            ReturnLieDiscToBag();
            foreach (var d in _basketDiscs) if (d != null) Destroy(d.gameObject);
            foreach (var d in _onCourse) if (d != null) Destroy(d.gameObject);
            _onCourse.Clear();
            _basketDiscs.Clear();
        }

        static Vector3 Flatten(Vector3 v) => new Vector3(v.x, 0f, v.z);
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
        /// <summary>The disc in this source's hand, if any.</summary>
        public virtual DiscFlight HeldDisc => null;
        /// <summary>A new hole started: drop anything waiting at the hand.</summary>
        public virtual void ClearHand() { }
        public bool IsActiveSource { get; private set; }
        /// <summary>One line for the diagnostics panel.</summary>
        public abstract string Status { get; }

        public void SetActive(bool active)
        {
            IsActiveSource = active;
            OnActiveChanged(active);
        }

        protected virtual void OnActiveChanged(bool active) { }

        public bool RightHanded => Hub == null || Hub.RightHanded;
        protected XRRig Rig => XRRig.Instance;
    }
}
