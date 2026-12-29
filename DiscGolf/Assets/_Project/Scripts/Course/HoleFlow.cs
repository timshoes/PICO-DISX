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
        [Tooltip("See-through colour material for the disc tracer and the disc cam comfort tunnel.")]
        public Material GlowMaterial;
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
        [Tooltip("Never stand closer than this to the basket after a throw (m).")]
        public float MinBasketStand = 2.2f;
        [Tooltip("A disc that stops this close to the basket (m) can be tapped in: touch the basket with a disc (or point at it and press). The game never does it for you.")]
        public float TapInDistance = 0.5f;
        [Tooltip("Where you stand for a tap-in: this far from the basket (m), within reach.")]
        public float TapInStand = 0.75f;
        /// <summary>The disc lies close enough to tap in.</summary>
        public bool TapInReady { get; private set; }
        /// <summary>The hole that is being played (one per scene).</summary>
        public static HoleFlow Current { get; private set; }
        /// <summary>The disc went in (or was tapped in): strokes, par, tapped in.</summary>
        public event System.Action<int, int, bool> Holed;
        [Tooltip("Where you stand on the tee: this far behind its centre, m.")]
        public float TeeStandBack = 0.8f;

        [Header("Course")]
        [Tooltip("The generated world and its course of nine: tees, baskets and par come from its recipe.")]
        public DiscGolf.World.WorldGenerator World;
        public int HolesInRound => World != null && World.Course != null && World.Course.Holes.Count > 0 ? World.Course.Holes.Count : 0;
        public DiscGolf.World.HoleRecipe CurrentRecipe => HolesInRound > 0 ? World.Course.Hole(HoleNumber) : null;
        public bool RoundComplete => Complete && HolesInRound > 0 && HoleNumber >= HolesInRound;
        public int RoundStrokes { get { int s = 0; foreach (var kv in Card) s += kv.Value.strokes; return s; } }
        public int RoundPar { get { int s = 0; foreach (var kv in Card) s += kv.Value.par; return s; } }
        float _basketBaseY = float.NaN;
        Vector3 _lastLieCourse; bool _hasLastLie;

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
        float _slideSeconds = 1.2f;
        [Tooltip("How long the glide to the next tee takes, s.")]
        public float WalkSeconds = 3.5f;

        XRRig Rig => XRRig.Instance;
        float _thrownAt;
        const float LostDiscSeconds = 20f;

        void Awake()
        {
            Current = this;
            if (GetComponent<Celebration>() == null) gameObject.AddComponent<Celebration>();
            if (GetComponent<DiscCam>() == null) gameObject.AddComponent<DiscCam>();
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
            if (HolesInRound > 0 && HoleNumber >= HolesInRound)
            {
                // After the last hole: a fresh round from the first tee.
                Debug.Log($"[DISX] Round complete: {RoundStrokes} strokes, par {RoundPar}");
                Card.Clear();
                HoleNumber = 0;
            }
            HoleNumber++;
            HoleName = $"Hole {HoleNumber}";
            _windSet = false;
            GenerateLayout();
            Restart(true);
        }

        void GenerateLayout()
        {
            if (Basket == null) return;
            if (float.IsNaN(_basketBaseY)) _basketBaseY = Basket.localPosition.y;
            if (HolesInRound > 0) { LayoutFromCourse(); return; }
            float dist = Random.Range(BasketDistanceRange.x, BasketDistanceRange.y);
            Vector3 basketLocal = new Vector3(Random.Range(-BasketSideRange, BasketSideRange), Basket.localPosition.y, dist);
            Basket.localPosition = basketLocal;
            Par = dist > 45f ? 4 : 3;
            _laidOut = true;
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

        /// <summary>Tee, basket and par from the course recipe; the shot-makers were built with the world.</summary>
        void LayoutFromCourse()
        {
            var h = CurrentRecipe;
            float Y(Vector2 p) => World.HeightAt(p.x, p.y);
            if (Tee != null) Tee.localPosition = new Vector3(h.Tee.x, Y(h.Tee) + 0.02f, h.Tee.y);
            Basket.localPosition = new Vector3(h.Basket.x, Y(h.Basket) + _basketBaseY, h.Basket.y);
            Par = h.Par;
            HoleName = $"Hole {h.Number}";
            Area = AreaName(h.Area);
            _laidOut = true;
            if (Terrain != null && Terrain.Green != null)
                Terrain.Green.localPosition = new Vector3(h.Basket.x, Terrain.Green.localPosition.y, h.Basket.y);
            // The old stand-alone obstacle trees give way to the course's own scenery.
            if (Trees != null) foreach (var t in Trees) if (t != null) t.gameObject.SetActive(false);
            string lane = World.Features != null && World.Features.HoleSummaries.TryGetValue(h.Number, out var s) ? s : "";
            Debug.Log($"[DISX] {HoleName} of {HolesInRound}: {Area}, {h.Length:0} m, par {Par}{(lane.Length > 0 ? ", " + lane : "")}");
        }

        /// <summary>The name of the place the hole plays through, for the card.</summary>
        public string Area { get; private set; } = "";

        public static string AreaName(DiscGolf.World.Area a) => a switch
        {
            DiscGolf.World.Area.Meadow => "Granite Meadow",
            DiscGolf.World.Area.RedRock => "Red Rock Arches",
            DiscGolf.World.Area.Pool => "Turquoise Pool",
            DiscGolf.World.Area.Sequoia => "Sequoia Grove",
            DiscGolf.World.Area.Stream => "Mossy Creek",
            DiscGolf.World.Area.SlotCanyon => "Slot Canyon",
            DiscGolf.World.Area.DesertRiver => "Saguaro Wash",
            DiscGolf.World.Area.Falls => "Tiered Falls",
            DiscGolf.World.Area.Overlook => "Lake Overlook",
            _ => a.ToString(),
        };

        bool _laidOut;

        bool ClearOfFeatures(Vector3 p)
        {
            if (Features == null) return true;
            foreach (var o in Features.Occupied) if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(p.x, p.z)) < 4.5f) return false;
            return true;
        }

        public void Restart() => Restart(false);

        /// <summary>Start the hole from its tee. <paramref name="glide"/>: the land glides you over to it (the walk to the next tee).</summary>
        public void Restart(bool glide)
        {
            if (!_laidOut) GenerateLayout();
            _sliding = false;
            Vector3 wasPos = CourseRoot != null ? CourseRoot.position : Vector3.zero;
            Quaternion wasRot = CourseRoot != null ? CourseRoot.rotation : Quaternion.identity;
            if (CourseRoot != null) CourseRoot.SetPositionAndRotation(_startPos, _startRot);
            // Lay the hole out in front of where you are looking, standing at the back of the tee.
            if (CourseRoot != null && Rig != null && Basket != null && Tee != null)
            {
                Vector3 toBasket = Vector3.ProjectOnPlane(Basket.position - Tee.position, Vector3.up).normalized;
                Vector3 throwSpot = Tee.position - toBasket * TeeStandBack;
                Place(throwSpot, 0f, out var pos, out var rot);
                CourseRoot.SetPositionAndRotation(pos, rot);
                if (glide)
                {
                    _fromPos = wasPos; _fromRot = wasRot; _toPos = pos; _toRot = rot;
                    CourseRoot.SetPositionAndRotation(wasPos, wasRot);
                    _slideStartTime = Time.time + 0.2f;
                    _slideSeconds = WalkSeconds;
                    _sliding = true;
                }
            }
            _hasLastLie = false;
            TapInReady = false;
            Strokes = 0;
            Complete = false;
            ShotDistances.Clear(); ShotLies.Clear(); Redos = 0; _redoReady = false; _lastThrown = null;
            if (!_windSet) RollWind();
            if (_hub != null) { _hub.ClearDiscs(); _hub.UnlockThrows(); }
            if (_sliding && _hub != null) _hub.LockThrows("walking to the tee");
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
                Holed?.Invoke(Strokes, Par, false);
                return;
            }

            Vector3 lie = ClampToIsland(disc.transform.position);
            // The rules of the course: water costs a stroke and plays from where the disc went in; a
            // disc up on a rock or wedged in one gets free relief toward the fairway.
            if (World != null && World.IsReady && World.Root != null)
            {
                var space = World.Root;
                Vector3 from = _hasLastLie && CourseRoot != null ? CourseRoot.TransformPoint(_lastLieCourse) : (Tee != null ? Tee.position : lie);
                Vector3 local = World.PlayableLie(space.InverseTransformPoint(disc.transform.position), space.InverseTransformPoint(from), HoleNumber, out var rule);
                lie = space.TransformPoint(local);
                if (rule != DiscGolf.World.WorldGenerator.LieRule.Fine)
                {
                    var rb = disc.GetComponent<Rigidbody>();
                    if (rb != null && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                    disc.transform.SetPositionAndRotation(lie + Vector3.up * 0.03f, Quaternion.identity);
                    if (ShotLies.Count > 0) ShotLies[ShotLies.Count - 1] = CourseRoot != null ? CourseRoot.InverseTransformPoint(lie) : lie;
                }
                if (rule == DiscGolf.World.WorldGenerator.LieRule.Water)
                {
                    Strokes++;
                    Status = "In the water: one penalty stroke";
                    Debug.Log($"[DISX] {HoleName}: in the water, penalty stroke (now {Strokes}), playing from where it went in");
                }
                else if (rule == DiscGolf.World.WorldGenerator.LieRule.Unplayable)
                    Debug.Log($"[DISX] {HoleName}: unplayable lie, free relief toward the fairway");
            }
            if (CourseRoot != null) { _lastLieCourse = CourseRoot.InverseTransformPoint(lie); _hasLastLie = true; }
            // Keep the landed disc with the course so it slides along and marks the lie.
            if (CourseRoot != null) disc.transform.SetParent(CourseRoot, true);
            // A disc that stops right under the basket can be tapped in, but only by the player
            // (Tim, 29 Dec: the game must not finish the hole for you): you are put within reach.
            TapInReady = Basket != null && Vector3.ProjectOnPlane(Basket.position - lie, Vector3.up).magnitude < TapInDistance;
            if (TapInReady) Debug.Log($"[DISX] {HoleName}: {Vector3.ProjectOnPlane(Basket.position - lie, Vector3.up).magnitude:0.00} m from the basket, tap in");
            if (Terrain != null) Terrain.SetLie(lie);
            MoveToLie(lie);
        }

        Vector3 ClampToIsland(Vector3 p)
        {
            if (Island == null) return p;
            Vector3 c = Island.position;
            Vector3 flat = Vector3.ProjectOnPlane(p - c, Vector3.up);
            if (flat.magnitude > IslandRadius) flat = flat.normalized * IslandRadius;
            return new Vector3(c.x + flat.x, p.y, c.z + flat.z);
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
            // Stand on the ground there: the course drops (or rises) by the height of the spot.
            Vector3 local = CourseRoot.InverseTransformPoint(spot);
            pos.y = _startPos.y - local.y;  // the spot is on the ground (or the bridge) where you stand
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
            // Near the basket, step back so a tap-in has the basket in view, not in your face.
            float stand = TapInReady ? TapInStand : MinBasketStand;
            Place(lie, Mathf.Max(TapInReady ? 0f : StandBehindLie, stand - toBasket.magnitude), out _toPos, out _toRot);
            _slideStartTime = Time.time + SlideDelay;
            _slideSeconds = SlideSeconds;
            _sliding = true;
            _hub.LockThrows("moving to your lie");

            float dist = toBasket.magnitude;
            Status = TapInReady ? "Tap in: touch the basket with your disc" : $"Lie: {dist:0.0} m to the basket";
            Debug.Log($"[DISX] {HoleName}: stroke {Strokes} lies {dist:0.0} m from the basket");
            UpdateScoreboard();
        }

        void Update()
        {
            if (_restart.WasPressedThisFrame()) Restart();
            CheckTapIn();

            // A disc that never settles (stuck in a tree, rolling forever) must not lock the game.
            if (!Complete && !_sliding && _hub != null && _hub.ThrowsLocked && _lastThrown != null && _lastThrown.IsLoose && Time.time - _thrownAt > LostDiscSeconds)
            {
                Debug.Log("[DISX] Disc never settled; throwing again from here");
                _hub.UnlockThrows();
            }

            // Riding with the disc cam: the course waits until you are back with the thrower.
            if (_sliding && DiscCam.Busy && Time.time > _slideStartTime - 0.2f) _slideStartTime = Time.time + 0.2f;
            if (_sliding && CourseRoot != null && Time.time >= _slideStartTime)
            {
                float t = Mathf.Clamp01((Time.time - _slideStartTime) / _slideSeconds);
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
                // Readable from the tee, not a wall of text when you stand at the basket.
                Scoreboard.transform.localScale = Vector3.one * Mathf.Clamp(look.magnitude / 18f, 0.2f, 1f);
            }
        }

        void UpdateScoreboard()
        {
            if (Scoreboard == null) return;
            string line2 = Complete
                ? $"{Strokes} strokes: {ScoreName(Strokes, Par)}\n<size=60>Next hole or Replay (pointing? just pinch)</size>"
                : $"Strokes {Strokes}   {DistanceToBasket:0} m to go";
            Scoreboard.text = $"{HoleName}  Par {Par}\n{line2}";
        }

        /// <summary>A gentle breeze for the hole: 0.5 to 3 m/s from a random direction.</summary>
        void RollWind()
        {
            _windSet = true;
            float a = Random.Range(0f, Mathf.PI * 2f);
            DiscFlight.Wind = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(0.5f, 3f);
            Shader.SetGlobalVector("_DisxWind", DiscFlight.Wind);   // grass and trees lean with the same wind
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

        /// <summary>A held disc touching the basket (tray to band) taps in, when the lie allows it.</summary>
        void CheckTapIn()
        {
            if (!TapInReady || Complete || _sliding || _hub == null || Basket == null || _hub.Sources == null) return;
            foreach (var s in _hub.Sources)
            {
                if (s == null || !s.IsActiveSource) continue;
                var d = s.HeldDisc;
                if (d == null) continue;
                Vector3 local = Basket.InverseTransformPoint(d.transform.position);
                if (new Vector2(local.x, local.z).magnitude < 0.42f && local.y > 0.45f && local.y < 1.5f) { TapIn(); return; }
            }
        }

        /// <summary>The player tapped the basket with a disc (or pointed at it and pressed): one more stroke, holed.</summary>
        public bool TapIn()
        {
            if (!TapInReady || Complete) return false;
            TapInReady = false;
            Strokes++;
            Complete = true;
            Card[HoleNumber] = (Strokes, Par, Redos);
            Status = $"Tapped in! {Strokes} ({ScoreName(Strokes, Par)})";
            if (_hub != null) { _hub.ClearHandsForTapIn(); _hub.LockThrows("hole complete, use Replay or Next hole"); }
            Debug.Log($"[DISX] {HoleName} complete: {Strokes} strokes, par {Par} ({ScoreName(Strokes, Par)}), tapped in");
            UpdateScoreboard();
            Holed?.Invoke(Strokes, Par, true);
            return true;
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
