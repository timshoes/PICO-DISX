using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Course
{
    /// <summary>
    /// Plays one hole from tee to basket. Counts strokes; after each throw lands, the course slides
    /// and turns so the disc's lie is under the player and the basket is straight ahead (the player
    /// never walks: this works in a small room and in the emulator). A disc in the basket ends the
    /// hole and shows the score against par. R or the left grip replays the hole.
    /// </summary>
    public class HoleFlow : MonoBehaviour
    {
        [Header("Hole")]
        public string HoleName = "Hole 1";
        public int Par = 3;

        [Header("Scene")]
        [Tooltip("Everything that moves when the player goes to the lie: island, tee, basket, trees.")]
        public Transform CourseRoot;
        public Transform Tee;
        public Transform Basket;
        [Tooltip("The playable ground; lies outside it are pulled back onto its edge.")]
        public Transform Island;
        public float IslandRadius = 29.5f;
        public BasketCatch Catch;
        [Tooltip("Mixed reality ground: only the area around the lie and the basket green is shown.")]
        public MixedRealityTerrain Terrain;

        [Header("Feel")]
        public float SlideSeconds = 1.2f;
        public float SlideDelay = 0.8f;
        [Tooltip("How far behind the disc (toward the tee side of the basket line) the player ends up, m.")]
        public float StandBehindLie = 0.5f;
        [Tooltip("Where you stand on the tee: this far behind its centre, m.")]
        public float TeeStandBack = 0.8f;

        [Header("New holes")]
        [Tooltip("Arches, tunnels and bank boulders laid out in each hole's lane.")]
        public DiscGolf.World.LaneFeatures Features;
        [Tooltip("Course trees; Next hole moves them to new obstacle spots.")]
        public Transform[] Trees;
        public Vector2 BasketDistanceRange = new Vector2(22f, 55f);
        public float BasketSideRange = 8f;
        public int HoleNumber = 1;

        [Header("Scoreboard")]
        public TextMesh Scoreboard;

        public int Strokes { get; private set; }
        /// <summary>Distance of each counted throw this hole, in order (m).</summary>
        public readonly List<float> ShotDistances = new List<float>();
        /// <summary>Where each throw came to rest, in course space (for the hole map).</summary>
        public readonly List<Vector3> ShotLies = new List<Vector3>();
        /// <summary>Free do-overs taken this hole (marked on the card, never counted).</summary>
        public int Redos { get; private set; }
        /// <summary>The round so far: hole number to (strokes, par, redos) of its last finished play.</summary>
        public readonly SortedDictionary<int, (int strokes, int par, int redos)> Card = new SortedDictionary<int, (int, int, int)>();
        public bool CanRedo => Strokes > 0 && _redoReady;
        bool _redoReady, _windSet;
        Vector3 _beforeThrowPos; Quaternion _beforeThrowRot;
        DiscFlight _lastThrown;
        public bool Complete { get; private set; }
        public float DistanceToBasket => Basket != null && Rig != null
            ? Vector3.ProjectOnPlane(Basket.position - Rig.HeadPosition, Vector3.up).magnitude : 0f;
        public string Status { get; private set; } = "";

        ThrowInput _hub;
        Vector3 _startPos;
        Quaternion _startRot;
        InputAction _restart;

        // slide animation
        bool _sliding;
        float _slideT;
        Vector3 _fromPos, _toPos;
        Quaternion _fromRot, _toRot;
        float _slideStartTime;

        XRRig Rig => XRRig.Instance;
        float _thrownAt;
        const float LostDiscSeconds = 20f;

        void Awake()
        {
            if (CourseRoot != null)
            {
                _startPos = CourseRoot.position;
                _startRot = CourseRoot.rotation;
            }
        }

        void OnEnable()
        {
            _hub = ThrowInput.Instance != null ? ThrowInput.Instance : FindAnyObjectByType<ThrowInput>();
            if (_hub != null)
            {
                _hub.Thrown += OnThrown;
                _hub.Landed += OnLanded;
            }
            _restart = new InputAction("RestartHole", InputActionType.Button);
            _restart.AddBinding("<Keyboard>/r");
            _restart.AddBinding("<XRController>{LeftHand}/gripPressed");
            _restart.Enable();
        }

        void OnDisable()
        {
            if (_hub != null)
            {
                _hub.Thrown -= OnThrown;
                _hub.Landed -= OnLanded;
            }
            _restart?.Dispose();
        }

        /// <summary>The direction the player chose to play toward; null = wherever they face.</summary>
        public static Vector3? PlayForward;
        [Tooltip("Set by ArrivalFlow: the hole starts once the room has opened, not at launch.")]
        public bool WaitForArrival;

        Vector3 Forward => PlayForward ?? Rig.BodyForward;

        System.Collections.IEnumerator Start()
        {
            if (WaitForArrival) yield break;
            // Wait for the headset pose, so the hole can be laid out in front of where you look.
            float until = Time.time + 1.0f;
            while (Time.time < until && (Rig == null || Rig.Head == null || Rig.HeadPosition.y < 0.5f)) yield return null;
            yield return null;
            Restart();
        }

        /// <summary>A new hole: the basket and trees move to a new layout, then it starts.</summary>
        public void NextHole()
        {
            HoleNumber++;
            HoleName = $"Hole {HoleNumber}";
            _windSet = false;
            GenerateLayout();
            Restart();
        }

        void GenerateLayout()
        {
            if (Basket == null) return;
            float dist = Random.Range(BasketDistanceRange.x, BasketDistanceRange.y);
            Vector3 basketLocal = new Vector3(Random.Range(-BasketSideRange, BasketSideRange), Basket.localPosition.y, dist);
            Basket.localPosition = basketLocal;
            Par = dist > 45f ? 4 : 3;
            _laidOut = true;
            if (Features != null && CourseRoot != null)
            {
                Vector3 teeLocal = Tee != null ? CourseRoot.InverseTransformPoint(Tee.position) : Vector3.zero;
                teeLocal.y = 0f;
                Features.Layout(CourseRoot, teeLocal, new Vector3(basketLocal.x, 0f, basketLocal.z), Random.Range(0, int.MaxValue));
            }
            if (Terrain != null && Terrain.Green != null)
                Terrain.Green.localPosition = new Vector3(basketLocal.x, Terrain.Green.localPosition.y, basketLocal.z);
            if (Trees == null) return;
            // Trees as obstacles between the tee and the green, kept off the tee and off the green.
            foreach (var t in Trees)
            {
                if (t == null) continue;
                Vector3 p = t.localPosition;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    float z = Random.Range(6f, Mathf.Max(8f, dist + 6f));
                    float x = Random.Range(-9f, 9f) + basketLocal.x * (z / dist);
                    p = new Vector3(x, t.localPosition.y, z);
                    Vector3 toBasket = p - basketLocal; toBasket.y = 0f;
                    if (toBasket.magnitude > 6.5f && new Vector2(x, z).magnitude > 4f && ClearOfFeatures(p)) break;
                }
                t.localPosition = p;
            }
        }

        bool _laidOut;

        bool ClearOfFeatures(Vector3 p)
        {
            if (Features == null) return true;
            foreach (var o in Features.Occupied) if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(p.x, p.z)) < 4.5f) return false;
            return true;
        }

        public void Restart()
        {
            if (!_laidOut) GenerateLayout();
            _sliding = false;
            if (CourseRoot != null) CourseRoot.SetPositionAndRotation(_startPos, _startRot);
            // Lay the hole out in front of where you are looking, standing at the back of the tee.
            if (CourseRoot != null && Rig != null && Basket != null && Tee != null)
            {
                Vector3 toBasket = Vector3.ProjectOnPlane(Basket.position - Tee.position, Vector3.up).normalized;
                Vector3 throwSpot = Tee.position - toBasket * TeeStandBack;
                Place(throwSpot, 0f, out var pos, out var rot);
                CourseRoot.SetPositionAndRotation(pos, rot);
            }
            Strokes = 0;
            Complete = false;
            ShotDistances.Clear(); ShotLies.Clear(); Redos = 0; _redoReady = false; _lastThrown = null;
            if (!_windSet) RollWind();
            if (_hub != null) { _hub.ClearDiscs(); _hub.UnlockThrows(); }
            if (Terrain != null && Tee != null) Terrain.SetLie(Tee.position);
            Status = "On the tee";
            Debug.Log($"[DISX] {HoleName} start, par {Par}");
            UpdateScoreboard();
        }

        void OnThrown(ThrowRelease release, DiscFlight disc)
        {
            if (Complete) return;
            if (CourseRoot != null) { _beforeThrowPos = CourseRoot.position; _beforeThrowRot = CourseRoot.rotation; }
            _lastThrown = disc;
            _redoReady = true;
            Strokes++;
            _hub.LockThrows("disc in the air");
            _thrownAt = Time.time;
            Status = $"Throw {Strokes} in the air";
            UpdateScoreboard();
        }

        void OnLanded(DiscFlight disc)
        {
            if (Complete) return;
            if (disc == _lastThrown && ShotDistances.Count < Strokes)
            {
                ShotDistances.Add(disc.HorizontalDistance);
                ShotLies.Add(CourseRoot != null ? CourseRoot.InverseTransformPoint(disc.transform.position) : disc.transform.position);
            }
            if (disc.InBasket)
            {
                Complete = true;
                Card[HoleNumber] = (Strokes, Par, Redos);
                Status = $"In the basket! {Strokes} ({ScoreName(Strokes, Par)})";
                _hub.LockThrows("hole complete, use Replay or Next hole");
                Debug.Log($"[DISX] {HoleName} complete: {Strokes} strokes, par {Par} ({ScoreName(Strokes, Par)})");
                UpdateScoreboard();
                return;
            }

            Vector3 lie = ClampToIsland(disc.transform.position);
            // Keep the landed disc with the course so it slides along and marks the lie.
            if (CourseRoot != null) disc.transform.SetParent(CourseRoot, true);
            if (Terrain != null) Terrain.SetLie(lie);
            MoveToLie(lie);
        }

        Vector3 ClampToIsland(Vector3 p)
        {
            if (Island == null) return p;
            Vector3 c = Island.position;
            Vector3 flat = Vector3.ProjectOnPlane(p - c, Vector3.up);
            if (flat.magnitude > IslandRadius) flat = flat.normalized * IslandRadius;
            return new Vector3(c.x + flat.x, c.y, c.z + flat.z);
        }

        /// <summary>
        /// Course pose that turns the course about <paramref name="spot"/> so the basket is straight
        /// ahead of where the player faces, then moves the spot to <paramref name="ahead"/> m in front
        /// of the player.
        /// </summary>
        void Place(Vector3 spot, float ahead, out Vector3 pos, out Quaternion rot)
        {
            Vector3 player = Rig.HeadPosition; player.y = CourseRoot.position.y;
            Vector3 toBasket = Vector3.ProjectOnPlane(Basket.position - spot, Vector3.up);
            float yaw = toBasket.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(toBasket, Forward, Vector3.up) : 0f;
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 rotatedPos = spot + turn * (CourseRoot.position - spot);
            Vector3 spotFlat = new Vector3(spot.x, CourseRoot.position.y, spot.z);
            pos = rotatedPos + (player + Forward * ahead - spotFlat);
            rot = turn * CourseRoot.rotation;
        }

        /// <summary>
        /// Turn the course about the lie so the basket is in front of the player, then slide it so the
        /// lie is just in front of the player's feet.
        /// </summary>
        void MoveToLie(Vector3 lie)
        {
            if (CourseRoot == null || Rig == null || Basket == null) { _hub.UnlockThrows(); return; }
            Vector3 toBasket = Vector3.ProjectOnPlane(Basket.position - lie, Vector3.up);
            _fromPos = CourseRoot.position;
            _fromRot = CourseRoot.rotation;
            // Stand just behind the disc, on the line from the basket, so it is in front of you.
            Place(lie, StandBehindLie, out _toPos, out _toRot);
            _slideStartTime = Time.time + SlideDelay;
            _sliding = true;
            _hub.LockThrows("moving to your lie");

            float dist = toBasket.magnitude;
            Status = $"Lie: {dist:0.0} m to the basket";
            Debug.Log($"[DISX] {HoleName}: stroke {Strokes} lies {dist:0.0} m from the basket");
            UpdateScoreboard();
        }

        void Update()
        {
            if (_restart.WasPressedThisFrame()) Restart();

            // A disc that never settles (stuck in a tree, rolling forever) must not lock the game.
            if (!Complete && !_sliding && _hub != null && _hub.ThrowsLocked && Time.time - _thrownAt > LostDiscSeconds)
            {
                Debug.Log("[DISX] Disc never settled; throwing again from here");
                _hub.UnlockThrows();
            }

            if (_sliding && CourseRoot != null && Time.time >= _slideStartTime)
            {
                float t = Mathf.Clamp01((Time.time - _slideStartTime) / SlideSeconds);
                float e = t * t * (3f - 2f * t);
                CourseRoot.SetPositionAndRotation(Vector3.Lerp(_fromPos, _toPos, e), Quaternion.Slerp(_fromRot, _toRot, e));
                if (t >= 1f) { _sliding = false; _hub.UnlockThrows(); UpdateScoreboard(); }
            }

            if (Scoreboard != null && Rig != null && Rig.Head != null)
            {
                // Face the player.
                Vector3 look = Scoreboard.transform.position - Rig.HeadPosition;
                look.y = 0f;
                if (look.sqrMagnitude > 1e-4f) Scoreboard.transform.rotation = Quaternion.LookRotation(look);
            }
        }

        void UpdateScoreboard()
        {
            if (Scoreboard == null) return;
            string line2 = Complete
                ? $"{Strokes} strokes: {ScoreName(Strokes, Par)}\n<size=60>use Replay or Next hole</size>"
                : $"Strokes {Strokes}   {DistanceToBasket:0} m to go";
            Scoreboard.text = $"{HoleName}  Par {Par}\n{line2}";
        }

        /// <summary>A gentle breeze for the hole: 0.5 to 3 m/s from a random direction.</summary>
        void RollWind()
        {
            _windSet = true;
            float a = Random.Range(0f, Mathf.PI * 2f);
            DiscFlight.Wind = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(0.5f, 3f);
            Debug.Log($"[DISX] Wind {DiscFlight.Wind.magnitude:0.0} m/s");
        }

        /// <summary>
        /// A free do-over of the last throw: back to where you threw it from, the stroke is not counted
        /// and the card marks the redo.
        /// </summary>
        public void Redo()
        {
            if (!CanRedo) return;
            _redoReady = false;
            Strokes--;
            Redos++;
            if (ShotDistances.Count > Strokes) { ShotDistances.RemoveAt(ShotDistances.Count - 1); ShotLies.RemoveAt(ShotLies.Count - 1); }
            if (Complete) Card.Remove(HoleNumber);
            Complete = false;
            _sliding = false;
            if (CourseRoot != null) CourseRoot.SetPositionAndRotation(_beforeThrowPos, _beforeThrowRot);
            if (_lastThrown != null) Destroy(_lastThrown.gameObject);
            _lastThrown = null;
            if (_hub != null) _hub.UnlockThrows();
            Status = "Redo: throw again";
            Debug.Log($"[DISX] {HoleName}: redo, back to stroke {Strokes + 1} (redos {Redos})");
            UpdateScoreboard();
        }

        public static string ScoreName(int strokes, int par)
        {
            if (strokes == 1) return "Ace!";
            switch (strokes - par)
            {
                case <= -3: return "Albatross";
                case -2: return "Eagle";
                case -1: return "Birdie";
                case 0: return "Par";
                case 1: return "Bogey";
                case 2: return "Double bogey";
                default: return $"+{strokes - par}";
            }
        }
    }
}
