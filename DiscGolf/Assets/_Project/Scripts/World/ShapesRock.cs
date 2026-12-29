using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// The one rock generator. Every rock shape (arch, window, hoodoo, boulder) is first built as a
    /// rough form, then weathered here the way real stone breaks: along flat joint and fracture planes,
    /// at two sizes, so it has crisp faces and edges instead of the soft lumps of clay. Sandstone
    /// breaks into near-vertical faces and flat ledges along its beds; granite into broad, gently
    /// curved slabs and blocky corners. The cut faces carry their plane's normal, so they read as flat
    /// stone in the light.
    /// </summary>
    public static partial class Shapes
    {
        public enum Stone { Granite, Sandstone }

        struct Cut { public Vector3 Centre, Normal; public float Radius, Depth; }

        /// <summary>
        /// Weathers a rough rock form in place and returns the finished mesh. <paramref name="size"/>
        /// is the rock's rough size in metres (sets the size of the breaks); <paramref name="seed"/>
        /// makes each rock its own; <paramref name="amount"/> 0..1 scales how broken it is.
        /// </summary>
        static Mesh FinishRock(string name, List<Vector3> v, List<Color> c, List<int> t, Stone stone, float size, int seed, float amount = 1f)
        {
            var rnd = new System.Random(seed * 7919 + 13);
            float R() => (float)rnd.NextDouble();
            // Rough normals of the form, to know which way is out at each point.
            var tmp = new Mesh { indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            tmp.SetVertices(v); tmp.SetTriangles(t, 0); tmp.RecalculateNormals();
            var n0 = tmp.normals;
            Object.DestroyImmediate(tmp);

            var cuts = new List<Cut>();
            void Make(int count, float radius, float depth, float tilt)
            {
                for (int k = 0; k < count; k++)
                {
                    int i = rnd.Next(v.Count);
                    Vector3 n = n0[i];
                    if (n.sqrMagnitude < 0.5f) continue;
                    if (stone == Stone.Sandstone)
                    {
                        // Beds: faces stand near vertical, or lie flat as ledges.
                        if (n.y > 0.55f && R() < 0.7f) n = Vector3.up;
                        else { n.y *= 0.25f; n.Normalize(); }
                    }
                    n = (n + new Vector3(R() - 0.5f, (R() - 0.5f) * (stone == Stone.Sandstone ? 0.2f : 1f), R() - 0.5f) * tilt).normalized;
                    float r = radius * (0.6f + 0.8f * R()), d = depth * (0.5f + R());
                    cuts.Add(new Cut { Centre = v[i] - n * d, Normal = n, Radius = r, Depth = d });
                }
            }
            float a = Mathf.Clamp01(amount);
            int big = Mathf.RoundToInt(Mathf.Lerp(0f, stone == Stone.Granite ? 26f : 34f, a));
            int small = Mathf.RoundToInt(Mathf.Lerp(0f, 90f, a));
            Make(big, size * 0.42f, size * 0.07f, 0.55f);
            Make(small, size * 0.14f, size * 0.025f, 0.9f);

            // Project each point that stands proud of a cut back onto its plane, fully near the
            // cut's centre and fading out at its edge. Points on a face remember its normal.
            var faceN = new Vector3[v.Count]; var faceW = new float[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                foreach (var cut in cuts)
                {
                    Vector3 rel = p - cut.Centre;
                    float above = Vector3.Dot(rel, cut.Normal);
                    // Only shave what stands a little proud on the cut's own side: never pull the far side of a
                    // leg or a fin across an opening onto the plane.
                    if (above <= 0f || above > cut.Depth * 2.5f || Vector3.Dot(n0[i], cut.Normal) < 0.2f) continue;
                    float lateral = (rel - cut.Normal * above).magnitude / cut.Radius;
                    if (lateral >= 1f) continue;
                    float w = 1f - Mathf.SmoothStep(0.55f, 1f, lateral);
                    p -= cut.Normal * above * w;
                    if (w > faceW[i]) { faceW[i] = w; faceN[i] = cut.Normal; }
                }
                v[i] = p;
                // Fresh breaks are paler; old surfaces keep their weathered colour.
                if (faceW[i] > 0.6f) { Color col = c[i]; float pale = stone == Stone.Granite ? 0.04f : 0.015f; col.r += pale; col.g += pale; col.b += pale * 0.8f; c[i] = col; }
            }

            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            var nn = mesh.normals;
            for (int i = 0; i < nn.Length; i++)
                if (faceW[i] > 0f) nn[i] = Vector3.Slerp(nn[i], faceN[i], Mathf.SmoothStep(0.3f, 1f, faceW[i]) * 0.7f).normalized;
            mesh.normals = nn;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A unit sphere of evenly spread points: an icosahedron split <paramref name="levels"/> times.</summary>
        static void IcoSphere(int levels, List<Vector3> v, List<int> t)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] p0 = { new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0), new Vector3(0, -1, g), new Vector3(0, 1, g),
                new Vector3(0, -1, -g), new Vector3(0, 1, -g), new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1) };
            int[] f0 = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            int b = v.Count;
            foreach (var p in p0) v.Add(p.normalized);
            var tri = new List<int>(f0);
            for (int i = 0; i < tri.Count; i++) tri[i] += b;
            for (int l = 0; l < levels; l++)
            {
                var mid = new Dictionary<long, int>();
                int Mid(int i, int j)
                {
                    long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
                    if (mid.TryGetValue(key, out int m)) return m;
                    v.Add(((v[i] + v[j]) * 0.5f).normalized); mid[key] = v.Count - 1;
                    return v.Count - 1;
                }
                var next = new List<int>(tri.Count * 4);
                for (int i = 0; i < tri.Count; i += 3)
                {
                    int x = tri[i], y = tri[i + 1], z = tri[i + 2];
                    int xy = Mid(x, y), yz = Mid(y, z), zx = Mid(z, x);
                    next.AddRange(new[] { x, xy, zx, y, yz, xy, z, zx, yz, xy, yz, zx });
                }
                tri = next;
            }
            // Front faces outward (Unity winds them clockwise seen from the front).
            Vector3 fa = v[tri[0]], fb = v[tri[1]], fc = v[tri[2]];
            if (Vector3.Dot(Vector3.Cross(fb - fa, fc - fa), fa + fb + fc) < 0f)
                for (int i = 0; i < tri.Count; i += 3) { int s = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = s; }
            t.AddRange(tri);
        }
    }
}
