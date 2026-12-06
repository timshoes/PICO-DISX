using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// A ring on the ground around the basket showing where putting help applies at the current
    /// difficulty. Hidden on Hard. Built at runtime so the scene needs no extra setup. Call
    /// <see cref="Refresh"/> after moving the basket to a new hole.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class PuttZoneRing : MonoBehaviour
    {
        public ThrowInput Hub;
        public Color RingColor = new Color(0.55f, 0.85f, 1f, 0.9f);
        const int Segments = 72;

        LineRenderer _line;

        public static PuttZoneRing Create(ThrowInput hub, Material material)
        {
            var go = new GameObject("Putt Zone Ring");
            var line = go.AddComponent<LineRenderer>();
            line.loop = true;
            line.useWorldSpace = true;
            line.widthMultiplier = 0.05f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (material != null) line.sharedMaterial = material;
            var ring = go.AddComponent<PuttZoneRing>();
            ring.Hub = hub;
            return ring;
        }

        void Awake() => _line = GetComponent<LineRenderer>();

        void Start()
        {
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", RingColor);
            _line.SetPropertyBlock(mpb);
            _line.startColor = _line.endColor = RingColor;
            if (Hub != null) Hub.DifficultyChanged += OnDifficulty;
            Refresh();
        }

        void OnDestroy()
        {
            if (Hub != null) Hub.DifficultyChanged -= OnDifficulty;
        }

        void OnDifficulty(GameDifficulty _) => Refresh();

        public void Refresh()
        {
            var help = Hub != null ? Hub.Putting : default;
            bool show = Hub != null && Hub.AimTarget != null && help.Strength > 0f && help.Radius > 0f;
            _line.enabled = show;
            if (!show) return;

            Vector3 c = Hub.AimTarget.position + Vector3.up * 0.03f;
            _line.positionCount = Segments;
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                _line.SetPosition(i, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * help.Radius);
            }
        }
    }
}
