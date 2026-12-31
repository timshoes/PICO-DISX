using System.Collections;
using System.IO;
using DiscGolf.Core;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using DiscGolf.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace DiscGolf.Course
{
    /// <summary>
    /// A plain field for testing throws: flat ground, distance lines and one basket, without the
    /// landscape. A or X moves the basket (and turns the field to face you), B or Y changes the
    /// optional power. Every disc goes back in the bag a few seconds after it stops, and a small
    /// marker stays where it landed. Not part of a round: nothing here is scored.
    /// </summary>
    public class PracticeField : MonoBehaviour
    {
        public static readonly float[] BasketDistances = { 5f, 10f, 20f, 40f };

        public ThrowInput Hub;
        public Transform Basket;
        public TextMesh Sign;
        public Material MarkerMaterial;
        [Tooltip("Seconds a disc lies where it stopped before it is back in the bag.")]
        public float BackInBagSeconds = 4f;

        int _distance = 1;
        InputAction _move, _power;
        readonly Transform[] _markers = new Transform[12];
        int _next;
        float _relayAt;
        string _logPath;

        void Awake()
        {
            // The headset's own log only holds a few minutes: keep the speed readings and throws in a file.
            if (Debug.isDebugBuild && !Application.isEditor)
            {
                _logPath = Path.Combine(Application.persistentDataPath, "practice-log.txt");
                try { File.WriteAllText(_logPath, $"Practice field, {SystemInfo.deviceModel}, {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n"); }
                catch (System.Exception) { _logPath = null; }
                Application.logMessageReceived += Keep;
            }
            _move = new InputAction("Move basket", InputActionType.Button, "<XRController>/primaryButton");
            _move.AddBinding("<Keyboard>/n");
            _power = new InputAction("Throw power", InputActionType.Button, "<XRController>/secondaryButton");
            _power.AddBinding("<Keyboard>/p");
            _move.Enable(); _power.Enable();
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Keep;
            _move?.Dispose(); _power?.Dispose();
        }

        void Keep(string message, string stack, LogType type)
        {
            if (_logPath == null || (!message.StartsWith("[DISX]", System.StringComparison.Ordinal) && type != LogType.Exception)) return;
            try { File.AppendAllText(_logPath, $"{Time.realtimeSinceStartup:0.0}  {message}\n"); }
            catch (System.Exception) { _logPath = null; }
        }

        IEnumerator Start()
        {
            // The world generator normally sets the picture quality for this headset.
            if (!Application.isEditor) DeviceQuality.ApplyRendering(DeviceQuality.Current);
            Hub.Landed += OnLanded;
            Lay();
            // Wait for the headset to show a picture and report where the head is, then face the field to it.
            for (float t = 0f; t < 20f && (!XRRig.XRActive || XRRig.Instance == null || XRRig.Instance.HeadPosition.y < 0.4f); t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(1f);
            Lay();
            var inputs = new System.Collections.Generic.List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var i in inputs) i.trackingOriginUpdated += _ => _relayAt = Time.time + 0.3f;
        }

        void Update()
        {
            bool holding = Hub.ActiveSource != null && Hub.ActiveSource.IsBusy;
            if (_move.WasPressedThisFrame() && !holding)
            {
                Hub.ClearDiscs();   // the field moves: nothing may be left flying over it or hanging in the basket
                _distance = (_distance + 1) % BasketDistances.Length;
                Lay();
            }
            // The player recentred the headset: face the field to them again.
            if (_relayAt > 0f && Time.time > _relayAt && !holding) { _relayAt = 0f; Hub.ClearDiscs(); Lay(); }
            if (_power.WasPressedThisFrame() && !holding)
            {
                Hub.PowerCalibration = Hub.PowerCalibration < 1.25f ? 1.5f : Hub.PowerCalibration < 1.75f ? 2f : 1f;
                Debug.Log($"[DISX] Practice: throw power x{Hub.PowerCalibration:0.0}");
                Write();
            }
        }

        /// <summary>Put the player at the zero line, facing down the field, with the basket at its distance.</summary>
        void Lay()
        {
            var rig = XRRig.Instance;
            if (rig != null)
            {
                Vector3 head = rig.HeadPosition;
                float floor = rig.TrackingSpace != null ? rig.TrackingSpace.position.y : 0f;
                transform.SetPositionAndRotation(new Vector3(head.x, floor, head.z), Quaternion.LookRotation(rig.BodyForward, Vector3.up));
            }
            Basket.localPosition = new Vector3(0f, 0f, BasketDistances[_distance]);
            Physics.SyncTransforms();
            foreach (var m in _markers) if (m != null) m.gameObject.SetActive(false);
            Write();
            Debug.Log($"[DISX] Practice: basket at {BasketDistances[_distance]:0} m");
        }

        void Write()
        {
            if (Sign == null) return;
            string power = Hub.PowerCalibration < 1.05f ? "real" : $"x{Hub.PowerCalibration:0.0}";
            Sign.text = $"<b>Practice field</b>\nBasket  {BasketDistances[_distance]:0} m\nPower  {power}\n\n" +
                        "Take a disc from the bag at your hip.\nHold the grip, swing, let go.\n\nA or X   move the basket\nB or Y   change the power";
        }

        void OnLanded(DiscFlight disc)
        {
            if (!disc.InBasket) Mark(disc.transform.position);
            StartCoroutine(BackInBag(disc));
        }

        IEnumerator BackInBag(DiscFlight disc)
        {
            int throws = Hub.ThrowCount;
            yield return new WaitForSeconds(BackInBagSeconds);
            // Thrown again since: its next landing starts a new wait.
            if (disc == null || (Hub.LastDisc == disc && Hub.ThrowCount != throws)) yield break;
            // Picked up again in the meantime: leave it in the hand.
            if (disc != null && disc.Current == DiscFlight.State.Resting) Destroy(disc.gameObject);
        }

        void Mark(Vector3 at)
        {
            var m = _markers[_next];
            if (m == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "Landing marker";
                Destroy(go.GetComponent<Collider>());
                go.GetComponent<Renderer>().sharedMaterial = MarkerMaterial;
                go.transform.SetParent(transform, true);
                go.transform.localScale = new Vector3(0.25f, 0.01f, 0.25f);
                m = _markers[_next] = go.transform;
            }
            m.position = new Vector3(at.x, transform.position.y + 0.02f, at.z);
            m.gameObject.SetActive(true);
            _next = (_next + 1) % _markers.Length;
        }
    }
}
