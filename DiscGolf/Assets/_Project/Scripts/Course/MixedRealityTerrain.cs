using UnityEngine;

namespace DiscGolf.Course
{
    /// <summary>
    /// Mixed reality look: only a little course exists in your room. You start on the concrete tee,
    /// and the basket stands on its own raised green (5 m across); everything else is your room
    /// through passthrough. An optional patch can sit under the current lie (LieRadius > 0). The full course ground is still there as an invisible
    /// collider, so a disc lands where it would on the real hole. Trees are always there as
    /// obstacles, each on its own small grass patch unless it stands on the green; other pieces
    /// (distance markers) only show on the lie patch or the green.
    /// </summary>
    public class MixedRealityTerrain : MonoBehaviour
    {
        public Transform CourseRoot;
        [Tooltip("The full course ground: kept as a collider, hidden.")]
        public Renderer IslandRenderer;
        public Transform LiePatch;
        public float LieRadius = 10f;
        public Transform Basket;
        public float GreenRadius = 5f;
        [Tooltip("The raised green under the basket (moves with the basket on a new hole).")]
        public Transform Green;
        [Tooltip("Small grass patches under trees; hidden when the tree stands on the green.")]
        public Transform[] TreePatches;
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
            if (TreePatches != null)
                foreach (var patch in TreePatches)
                {
                    if (patch == null) continue;
                    bool show = !Near(patch.position, Basket, GreenRadius);
                    if (patch.gameObject.activeSelf != show) patch.gameObject.SetActive(show);
                }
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
