using UnityEngine;

namespace DiscGolf.Course
{
    /// <summary>
    /// Mixed reality look: only a little course exists in your room. You start on the concrete tee,
    /// and the basket stands on its own raised green (5 m across); everything else is your room
    /// through passthrough. An optional patch can sit under the current lie (LieRadius > 0). The full course ground is still there as an invisible
    /// collider, so a disc lands where it would on the real hole. Trees and other course pieces only
    /// appear (and only block discs) while they are on the lie patch or the basket green.
    /// </summary>
    public class MixedRealityTerrain : MonoBehaviour
    {
        public Transform CourseRoot;
        [Tooltip("The full course ground: kept as a collider, hidden.")]
        public Renderer IslandRenderer;
        public Transform LiePatch;
        public float LieRadius = 10f;
        public Transform Basket;
        public float GreenRadius = 4f;
        [Tooltip("Course pieces (trees, tee pad) that only show near the lie or the green.")]
        public Transform[] Pieces;

        void Start()
        {
            if (IslandRenderer != null) IslandRenderer.enabled = false;
            SetLie(LiePatch != null ? LiePatch.position : Vector3.zero);
        }

        /// <summary>Move the patch under a new lie (world position) and refresh what is visible.</summary>
        public void SetLie(Vector3 lieWorld)
        {
            if (LiePatch != null)
            {
                Vector3 p = LiePatch.position;
                LiePatch.position = new Vector3(lieWorld.x, p.y, lieWorld.z);
                LiePatch.localScale = new Vector3(LieRadius * 2f, LiePatch.localScale.y, LieRadius * 2f);
            }
            Refresh();
        }

        void Refresh()
        {
            if (Pieces == null) return;
            foreach (var piece in Pieces)
            {
                if (piece == null) continue;
                bool near = Near(piece.position, LiePatch, LieRadius) || Near(piece.position, Basket, GreenRadius);
                if (piece.gameObject.activeSelf != near) piece.gameObject.SetActive(near);
            }
        }

        static bool Near(Vector3 p, Transform centre, float radius)
        {
            if (centre == null) return false;
            Vector3 d = p - centre.position;
            d.y = 0f;
            return d.magnitude <= radius;
        }
    }
}
