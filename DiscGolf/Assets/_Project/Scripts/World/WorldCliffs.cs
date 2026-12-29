using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// Real cliffs on the granite walls and sandstone mesas. The ground grid is too coarse to carry
    /// a cliff face, so where it stands steep a finer skin is laid over it and pushed out into
    /// jointed blocks: each block a flat face at its own depth and tilt, cut by vertical joints and
    /// horizontal sheeting, so the walls break into buttresses, slabs and ledges instead of smooth
    /// stretched slopes. The skin only ever stands in front of the ground (never inside the play
    /// area), so what the player walks on and what the colliders say is unchanged.
    /// </summary>
    public partial class WorldGenerator
    {
        [Tooltip("Cliff skin: longest edge of its faces on the walls, in metres (0 off). Set per device tier.")]
        public float CliffStep = 4f;

        static float Hash3(int x, int y, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(salt * 2654435761u);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xffffff) / 16777215f;
            }
        }

        /// <summary>How far out the rock stands at a point (m), and how close it is to a joint (0 on it).</summary>
        float CliffBlocks(Vector3 p, Vector3 n, bool sandstone, out float joint, out float shade)
        {
            // Blocks: taller than wide in granite (columns and slabs), wide and flat in sandstone (beds).
            Vector3 cell = sandstone ? new Vector3(12f, 4.5f, 12f) : new Vector3(10f, 16f, 10f);
            int seed = Recipe.Seed;
            Vector3 q = new Vector3(p.x / cell.x, p.y / cell.y, p.z / cell.z);
            int cx = Mathf.FloorToInt(q.x), cy = Mathf.FloorToInt(q.y), cz = Mathf.FloorToInt(q.z);
            float best = 1e9f, second = 1e9f; int bx = 0, by = 0, bz = 0;
            for (int k = -1; k <= 1; k++)
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int x = cx + i, y = cy + j, z = cz + k;
                        Vector3 f = new Vector3(x + Hash3(x, y, z, seed), y + Hash3(x, y, z, seed + 1), z + Hash3(x, y, z, seed + 2));
                        float d = (q - f).sqrMagnitude;
                        if (d < best) { second = best; best = d; bx = x; by = y; bz = z; }
                        else if (d < second) second = d;
                    }
            float depth = Hash3(bx, by, bz, seed + 3), tiltA = Hash3(bx, by, bz, seed + 4) - 0.5f, tiltB = Hash3(bx, by, bz, seed + 5) - 0.5f;
            // Each block a flat face: its own depth, leaning a little.
            Vector3 centre = Vector3.Scale(new Vector3(bx + 0.5f, by + 0.5f, bz + 0.5f), cell);
            Vector3 side = Vector3.Cross(Vector3.up, n); if (side.sqrMagnitude < 1e-4f) side = Vector3.right; side.Normalize();
            float plane = Vector3.Dot(p - centre, side) * tiltA * 0.35f + (p.y - centre.y) * tiltB * (sandstone ? 0.15f : 0.3f);
            float amp = sandstone ? 2.4f : 4.5f;
            joint = Mathf.Clamp01((Mathf.Sqrt(second) - Mathf.Sqrt(best)) * 6f);
            shade = depth;
            float d0 = 0.25f + depth * amp + plane;
            // Joints and sheeting: the blocks part along their edges.
            d0 -= (1f - joint) * 1.2f;
            return Mathf.Max(0f, d0);
        }

        /// <summary>1 on the walls and mesas where a cliff skin belongs, 0 elsewhere (never in play).</summary>
        float CliffZone(float x, float z)
        {
            float left = Smooth(18f, 34f, -x - WallFootLeft(z)) * WallMaskLeft(z);
            float right = Smooth(18f, 34f, x - WallFootRight(z)) * WallMaskRight(z);
            float mesa = Smooth(0.25f, 0.5f, Mesa(x, z));
            float z1 = Mathf.Max(left, Mathf.Max(right, mesa));
            if (HasCourse && z1 > 0f && Course.Nearest(x, z, out float d, out _) != null && d < 30f) z1 *= Smooth(14f, 30f, d);
            // The granite knoll behind a falls green and the rock a pool's fall pours from: a light
            // skin of jointed blocks on their steep faces, so they read as stone, not sand hills.
            if (HasCourse)
                foreach (var h in Course.Holes)
                {
                    if (h.Area == Area.Falls) z1 = Mathf.Max(z1, 0.3f * (1f - Smooth(13f, 17f, Vector2.Distance(new Vector2(x, z), FallsKnoll(h)))));
                    else if (h.Area == Area.Pool) z1 = Mathf.Max(z1, 0.25f * (1f - Smooth(9f, 13f, Vector2.Distance(new Vector2(x, z), PoolFallRock(h)))));
                }
            return z1;
        }

        /// <summary>Within <paramref name="range"/> m of any hole's line from tee to basket?</summary>
        bool NearPlay(float x, float z, float range)
        {
            if (!HasCourse) return false;
            foreach (var h in Course.Holes)
                if (CourseRecipe.DistanceToFairway(h, x, z, out _) < range) return true;
            return false;
        }

        IEnumerator BuildCliffs(Transform parent)
        {
            if (CliffStep <= 0f || _h == null) yield break;
            float t0 = Time.realtimeSinceStartup, frame = t0;
            int cellsUsed = 0, trisTotal = 0;
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            var cv = new List<Vector3>(); var ct = new List<int>();
            int solidTris = 0;
            // The skin stands out from the ground: near the holes it gets a collider of its own, so a
            // disc hits the rock face you see, not the ground hidden behind it.
            void FlushSolid(int index)
            {
                if (cv.Count == 0) return;
                var m = Own(new Mesh { name = "Cliff Solid " + index, indexFormat = cv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 });
                m.SetVertices(cv); m.SetTriangles(ct, 0); m.RecalculateBounds();
                var go = new GameObject("Cliff Solid " + index);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshCollider>().sharedMesh = m;
                solidTris += ct.Count / 3;
                cv.Clear(); ct.Clear();
            }
            void Flush(int index)
            {
                if (v.Count == 0) return;
                var mesh = Own(new Mesh { name = "Cliff " + index, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 });
                mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                trisTotal += t.Count / 3;
                AddMesh("Cliff " + index, parent, mesh, LandscapeMaterial, false, false);
                v.Clear(); c.Clear(); t.Clear();
            }
            int chunk = 0;
            for (int cz = 0; cz < _nz; cz += ChunkCells)
                for (int cx = 0; cx < _nx; cx += ChunkCells, chunk++)
                {
                    int w = Mathf.Min(ChunkCells, _nx - cx), d = Mathf.Min(ChunkCells, _nz - cz);
                    for (int j = cz; j < cz + d; j++)
                        for (int i = cx; i < cx + w; i++)
                        {
                            float x0 = MinX + i * CellSize, z0 = MinZ + j * CellSize;
                            float xm = x0 + CellSize * 0.5f, zm = z0 + CellSize * 0.5f;
                            Vector3 nc = (GridNormal(i, j) + GridNormal(i + 1, j) + GridNormal(i, j + 1) + GridNormal(i + 1, j + 1)).normalized;
                            if (nc.y > 0.82f) continue;
                            float zone = CliffZone(xm, zm);
                            if (zone <= 0.01f) continue;
                            cellsUsed++;
                            float ha = _h[i, j], hb = _h[i + 1, j], hc = _h[i, j + 1], he = _h[i + 1, j + 1];
                            bool diagAE = Mathf.Abs(ha - he) < Mathf.Abs(hb - hc);
                            // Fine enough that no face is longer than CliffStep, across and up the slope.
                            float riseU = Mathf.Max(Mathf.Abs(hb - ha), Mathf.Abs(he - hc)), riseV = Mathf.Max(Mathf.Abs(hc - ha), Mathf.Abs(he - hb));
                            int su = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(CellSize * CellSize + riseU * riseU) / CliffStep), 1, 10);
                            int sv = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(CellSize * CellSize + riseV * riseV) / CliffStep), 1, 10);
                            int b0 = v.Count;
                            for (int vj = 0; vj <= sv; vj++)
                                for (int vi = 0; vi <= su; vi++)
                                {
                                    float u = vi / (float)su, vv = vj / (float)sv;
                                    // On the ground mesh's own triangles (same diagonal rule).
                                    float y;
                                    if (diagAE) y = u >= vv ? ha * (1f - u) + hb * (u - vv) + he * vv : ha * (1f - vv) + hc * (vv - u) + he * u;
                                    else y = u + vv <= 1f ? ha * (1f - u - vv) + hb * u + hc * vv : he * (u + vv - 1f) + hb * (1f - vv) + hc * (1f - u);
                                    float x = x0 + u * CellSize, z = z0 + vv * CellSize;
                                    Vector3 n = Vector3.Lerp(Vector3.Lerp(GridNormal(i, j), GridNormal(i + 1, j), u), Vector3.Lerp(GridNormal(i, j + 1), GridNormal(i + 1, j + 1), u), vv).normalized;
                                    Vector3 p = new Vector3(x, y, z);
                                    float steep = Smooth(0.85f, 0.6f, n.y) * CliffZone(x, z);
                                    Color g = GroundColor(x, z, y, n, 1f);
                                    bool sand = g.r > g.b * 1.35f;
                                    float out_ = CliffBlocks(p, n, sand, out float joint, out float shade) * steep;
                                    // Push out mostly sideways, so faces stand up rather than lean.
                                    Vector3 dir = new Vector3(n.x, n.y * 0.35f, n.z).normalized;
                                    v.Add(p + dir * out_);
                                    Color col = g * (0.86f + 0.26f * shade) * Mathf.Lerp(0.72f, 1f, joint);
                                    col.a = g.a * Mathf.Lerp(0.55f, 1f, joint * steep + (1f - steep));
                                    c.Add(col);
                                }
                            for (int vj = 0; vj < sv; vj++)
                                for (int vi = 0; vi < su; vi++)
                                {
                                    int a = b0 + vj * (su + 1) + vi, b = a + 1, cc = a + su + 1, e = cc + 1;
                                    t.Add(a); t.Add(cc); t.Add(e); t.Add(a); t.Add(e); t.Add(b);
                                }
                            if (NearPlay(xm, zm, 45f))
                            {
                                int s0 = cv.Count, tris0 = t.Count - su * sv * 6;
                                for (int q = b0; q < v.Count; q++) cv.Add(v[q]);
                                for (int q = tris0; q < t.Count; q++) ct.Add(t[q] - b0 + s0);
                                if (cv.Count > 60000) FlushSolid(chunk);
                            }
                            if (v.Count > 60000) Flush(chunk);
                        }
                    FlushSolid(chunk);
                    Flush(chunk);
                    if (Time.realtimeSinceStartup - frame > 0.008f) { yield return null; frame = Time.realtimeSinceStartup; }
                }
            Debug.Log($"[DISX] Cliffs: {cellsUsed} cells, {trisTotal / 1000}k triangles ({solidTris} solid near the holes), in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
        }
    }
}
