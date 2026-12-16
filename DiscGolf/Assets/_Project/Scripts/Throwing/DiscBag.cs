using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// The bag at the player's hip. It follows the body (head yaw, not head pitch or roll), fans its
    /// discs out when a hand reaches in, and hands out a fresh disc on grab. The bag never runs out.
    /// </summary>
    public class DiscBag : MonoBehaviour
    {
        [Header("Placement (relative to the head, yaw only)")]
        public Vector3 HipOffset = new Vector3(0.22f, -0.75f, 0.08f);
        public bool RightHanded = true;

        [Header("Reach")]
        [Tooltip("A hand closer than this to the bag fans the discs out.")]
        public float FanRadius = 0.4f;
        [Tooltip("A grab closer than this to a disc takes it.")]
        public float GrabRadius = 0.14f;

        [Header("Discs")]
        public DiscSpec[] Discs = DiscSpec.StarterBag();
        [Tooltip("Inactive template with DiscFlight, collider and a Visual child.")]
        public GameObject DiscTemplate;
        public int SelectedIndex = 1;

        Transform[] _slots;
        float _fan;          // 0 = stowed, 1 = fanned out
        float _fanTarget;
        MaterialPropertyBlock _mpb;

        public DiscSpec Selected => Discs[Mathf.Clamp(SelectedIndex, 0, Discs.Length - 1)];

        void Start()
        {
            _mpb = new MaterialPropertyBlock();
            _slots = new Transform[Discs.Length];
            for (int i = 0; i < Discs.Length; i++)
            {
                var go = Instantiate(DiscTemplate, transform);
                go.name = "Slot " + Discs[i].Name;
                DestroyImmediate(go.GetComponent<DiscFlight>());
                DestroyImmediate(go.GetComponent<Rigidbody>());
                foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
                go.SetActive(true);
                Paint(go, Discs[i].Color);
                _slots[i] = go.transform;
            }
            BuildLabels();
        }

        void LateUpdate()
        {
            var rig = XRRig.Instance;
            if (rig == null) return;
            Vector3 fwd = rig.BodyForward;
            Quaternion yaw = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 offset = HipOffset;
            if (!RightHanded) offset.x = -offset.x;
            transform.SetPositionAndRotation(rig.HeadPosition + yaw * offset, yaw);

            _fan = Mathf.MoveTowards(_fan, _fanTarget, Time.deltaTime * 4f);
            _fanTarget = 0f;
            LayoutSlots();
            LayoutLabels();
        }

        void LayoutSlots()
        {
            int n = _slots.Length;
            for (int i = 0; i < n; i++)
            {
                float t = n == 1 ? 0f : i / (float)(n - 1) - 0.5f;
                // Stowed: stacked upright in the bag. Fanned: spread in an arc, tilted toward the player.
                Vector3 stowed = new Vector3(t * 0.03f, 0.02f, t * 0.06f);
                Vector3 fanned = new Vector3(t * 0.36f, 0.14f + (0.5f - Mathf.Abs(t)) * 0.06f, 0.06f);
                Quaternion stowedRot = Quaternion.Euler(0f, 0f, 90f);
                Quaternion fannedRot = Quaternion.Euler(-55f, 0f, t * -30f);
                _slots[i].localPosition = Vector3.Lerp(stowed, fanned, _fan);
                _slots[i].localRotation = Quaternion.Slerp(stowedRot, fannedRot, _fan);
                float scale = i == SelectedIndex ? 1.08f : 1f;
                _slots[i].localScale = DiscTemplate.transform.localScale * scale;
                bool inBag = !IsOut(i);
                if (_slots[i].gameObject.activeSelf != inBag) _slots[i].gameObject.SetActive(inBag);
            }
        }

        // Labels: name, flight numbers and weight above each disc while the bag is fanned out.
        TextMesh[] _labels;
        Vector3 _lastHand;
        float _lastHandTime = -1f;

        void BuildLabels()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _labels = new TextMesh[Discs.Length];
            for (int i = 0; i < Discs.Length; i++)
            {
                var go = new GameObject("Label " + Discs[i].Name);
                go.transform.SetParent(transform, false);
                var tm = go.AddComponent<TextMesh>();
                tm.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                tm.fontSize = 64;
                tm.characterSize = 0.0022f;
                tm.anchor = TextAnchor.LowerCenter;
                tm.alignment = TextAlignment.Center;
                tm.richText = true;
                var s = Discs[i];
                tm.text = $"<b>{s.Name}</b>\n{s.FlightNumbers}\n{s.Weight:0} g";
                go.SetActive(false);
                _labels[i] = tm;
            }
        }

        void LayoutLabels()
        {
            if (_labels == null) return;
            var rig = XRRig.Instance;
            int nearest = -1;
            if (Time.time - _lastHandTime < 0.2f)
            {
                float best = float.MaxValue;
                for (int i = 0; i < _slots.Length; i++)
                {
                    float d = Vector3.Distance(_lastHand, _slots[i].position);
                    if (d < best) { best = d; nearest = i; }
                }
            }
            for (int i = 0; i < _labels.Length; i++)
            {
                var tm = _labels[i];
                bool show = _fan > 0.6f && !IsOut(i);
                if (tm.gameObject.activeSelf != show) tm.gameObject.SetActive(show);
                if (!show) continue;
                // Stagger heights so neighbouring labels don't overlap.
                float lift = 0.07f + (i % 2) * 0.055f;
                tm.transform.position = _slots[i].position + Vector3.up * lift;
                if (rig != null)
                {
                    Vector3 look = tm.transform.position - rig.HeadPosition;
                    if (look.sqrMagnitude > 1e-4f) tm.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
                }
                tm.color = i == nearest ? new Color(1f, 0.92f, 0.3f) : Color.white;
                tm.transform.localScale = Vector3.one * (i == nearest ? 1.25f : 1f);
            }
        }
        /// <summary>This disc is out of the bag (in a hand, flying or on the ground).</summary>
        bool IsOut(int i) => ThrowInput.Instance != null && ThrowInput.Instance.IsDiscOut(Discs[i]);

        /// <summary>Called each frame by a tracked hand or controller: fans the bag when it is near.</summary>
        public void ReportHand(Vector3 handPosition)
        {
            _lastHand = handPosition;
            _lastHandTime = Time.time;
            if (Vector3.Distance(handPosition, transform.position + transform.up * 0.1f) < FanRadius)
                _fanTarget = 1f;
        }

        /// <summary>Take the nearest fanned disc within reach of a grabbing hand.</summary>
        public bool TryTake(Vector3 handPosition, out DiscFlight disc)
        {
            disc = null;
            if (_fan < 0.5f) return false;
            int best = -1;
            float bestDist = GrabRadius;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (IsOut(i)) continue;
                float d = Vector3.Distance(handPosition, _slots[i].position);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best < 0) return false;
            SelectedIndex = best;
            disc = Spawn(Discs[best], _slots[best].position, _slots[best].rotation);
            return true;
        }

        /// <summary>Spawn the selected disc without reaching for it (Caddie mode).</summary>
        public DiscFlight SpawnSelected(Vector3 position, Quaternion rotation) =>
            Spawn(Selected, position, rotation);

        public void CycleSelection(int step = 1) =>
            SelectedIndex = (SelectedIndex + step + Discs.Length) % Discs.Length;

        DiscFlight Spawn(DiscSpec spec, Vector3 position, Quaternion rotation)
        {
            var go = Instantiate(DiscTemplate, position, rotation);
            go.name = "Disc " + spec.Name;
            go.SetActive(true);
            Paint(go, spec.Color);
            var flight = go.GetComponent<DiscFlight>();
            flight.Spec = spec;
            flight.SetHeld();
            return flight;
        }

        void Paint(GameObject go, Color color)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r.name == "Stripe") continue; // the spin marker keeps its own colour
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor("_BaseColor", color);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
