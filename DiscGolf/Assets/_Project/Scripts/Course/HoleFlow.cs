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

        [Header("Scoreboard")]
        public TextMesh Scoreboard;

        public int Strokes { get; private set; }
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

        void Start() => Restart();

        public void Restart()
        {
            _sliding = false;
            if (CourseRoot != null) CourseRoot.SetPositionAndRotation(_startPos, _startRot);
            Strokes = 0;
            Complete = false;
            if (_hub != null) { _hub.ClearDiscs(); _hub.UnlockThrows(); }
            if (Terrain != null && Tee != null) Terrain.SetLie(Tee.position);
            Status = "On the tee";
            Debug.Log($"[DISX] {HoleName} start, par {Par}");
            UpdateScoreboard();
        }

        void OnThrown(ThrowRelease release, DiscFlight disc)
        {
            if (Complete) return;
            Strokes++;
            _hub.LockThrows("disc in the air");
            _thrownAt = Time.time;
            Status = $"Throw {Strokes} in the air";
            UpdateScoreboard();
        }

        void OnLanded(DiscFlight disc)
        {
            if (Complete) return;
            if (disc.InBasket)
            {
                Complete = true;
                Status = $"In the basket! {Strokes} ({ScoreName(Strokes, Par)})";
                _hub.LockThrows("hole complete, R / left grip to play again");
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
        /// Turn the course about the lie so the basket is in front of the player, then slide it so the
        /// lie is under the player's feet.
        /// </summary>
        void MoveToLie(Vector3 lie)
        {
            if (CourseRoot == null || Rig == null || Basket == null) { _hub.UnlockThrows(); return; }
            Vector3 player = Rig.HeadPosition; player.y = CourseRoot.position.y;
            Vector3 toBasket = Vector3.ProjectOnPlane(Basket.position - lie, Vector3.up);
            float yaw = toBasket.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(toBasket, Rig.BodyForward, Vector3.up) : 0f;
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);

            // Course pose after turning about the lie, then moving the lie to the player.
            _fromPos = CourseRoot.position;
            _fromRot = CourseRoot.rotation;
            Vector3 rotatedPos = lie + turn * (CourseRoot.position - lie);
            Vector3 lieFlat = new Vector3(lie.x, CourseRoot.position.y, lie.z);
            // Stand just behind the disc, on the line from the basket, so it is in front of you.
            Vector3 stand = player + Rig.BodyForward * StandBehindLie;
            _toPos = rotatedPos + (stand - lieFlat);
            _toRot = turn * CourseRoot.rotation;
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
                ? $"{Strokes} strokes: {ScoreName(Strokes, Par)}\n<size=60>R / left grip to play again</size>"
                : $"Strokes {Strokes}   {DistanceToBasket:0} m to go";
            Scoreboard.text = $"{HoleName}  Par {Par}\n{line2}";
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
