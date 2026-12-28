using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.Platform
{
    /// <summary>
    /// Builds the player's room (walls, floor, ceiling, furniture) as "portal" geometry: over
    /// passthrough it shows the real room and hides the landscape behind it; a wedge of it can be
    /// dissolved to open the room onto the landscape. Furniture never dissolves.
    /// </summary>
    public class RoomPortal : MonoBehaviour
    {
        public Material PortalMaterial;

        public RoomModel Room { get; private set; }
        public Vector3 Origin { get; private set; }

        Material _shell, _furniture;
        static readonly int OriginId = Shader.PropertyToID("_Origin");
        static readonly int DirId = Shader.PropertyToID("_Dir");
        static readonly int RevealId = Shader.PropertyToID("_Reveal");
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly int StandInId = Shader.PropertyToID("_StandIn");
        static readonly int NoRevealId = Shader.PropertyToID("_NoReveal");

        public void Build(RoomModel room, Vector3 origin)
        {
            Room = room;
            Origin = origin;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            _shell = new Material(PortalMaterial) { name = "Room Shell" };
            _furniture = new Material(PortalMaterial) { name = "Room Furniture" };
            _furniture.SetFloat(NoRevealId, 1f);
            float standIn = room.StandIn ? 1f : 0f;
            _shell.SetFloat(StandInId, standIn);
            _furniture.SetFloat(StandInId, standIn);
            if (room.StandIn) _furniture.SetColor("_BaseColor", new Color(0.42f, 0.36f, 0.30f));
            SetOrigin(origin);

            var shell = new Mesh { name = "Room Shell" };
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var tris = new List<int>();
            float h = Mathf.Max(room.CeilingY - room.FloorY, 2.0f);
            // A tiny overlap so walls meet without cracks.
            foreach (var w in room.Walls)
            {
                Vector3 dir = (w.B - w.A); dir.y = 0f;
                float len = dir.magnitude; if (len < 0.05f) continue;
                dir /= len;
                Vector3 a = w.A - dir * 0.03f, b = w.B + dir * 0.03f;
                a.y = b.y = room.FloorY - 0.02f;
                Vector3 n = Vector3.Cross(Vector3.up, dir); // either side: the shader is double sided
                int i0 = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(b + Vector3.up * (h + 0.04f)); verts.Add(a + Vector3.up * (h + 0.04f));
                for (int k = 0; k < 4; k++) normals.Add(n);
                tris.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
            }
            // Floor and ceiling: a fan from the room centre through the wall ends, sorted by angle.
            Vector3 c0 = room.Centroid;
            var ring = new List<Vector3>();
            foreach (var w in room.Walls) { ring.Add(w.A); ring.Add(w.B); }
            ring.Sort((p, q) => Mathf.Atan2(p.z - c0.z, p.x - c0.x).CompareTo(Mathf.Atan2(q.z - c0.z, q.x - c0.x)));
            AddFan(verts, normals, tris, c0, ring, room.FloorY + 0.02f, Vector3.up);
            AddFan(verts, normals, tris, c0, ring, room.FloorY + h, Vector3.down);
            shell.SetVertices(verts);
            shell.SetNormals(normals);
            shell.SetTriangles(tris, 0);
            shell.RecalculateBounds();
            AddRenderer("Room Shell", shell, _shell, Matrix4x4.identity);

            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (var b in room.Furniture)
            {
                var go = AddRenderer("Furniture " + b.Label, cube, _furniture, Matrix4x4.identity);
                go.transform.SetPositionAndRotation(b.Center, b.Rotation);
                go.transform.localScale = b.Size + Vector3.one * 0.03f;
            }
        }

        static void AddFan(List<Vector3> verts, List<Vector3> normals, List<int> tris, Vector3 c, List<Vector3> ring, float y, Vector3 n)
        {
            if (ring.Count < 3) return;
            int ci = verts.Count;
            verts.Add(new Vector3(c.x, y, c.z)); normals.Add(n);
            for (int i = 0; i < ring.Count; i++)
            {
                // Push the edge out a little so the floor meets the walls.
                Vector3 p = ring[i]; Vector3 out_ = p - c; out_.y = 0f;
                p += out_.normalized * 0.05f;
                verts.Add(new Vector3(p.x, y, p.z)); normals.Add(n);
            }
            for (int i = 0; i < ring.Count; i++)
            {
                int a = ci + 1 + i, b = ci + 1 + (i + 1) % ring.Count;
                tris.Add(ci); tris.Add(b); tris.Add(a);
            }
        }

        GameObject AddRenderer(string name, Mesh mesh, Material mat, Matrix4x4 _)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        public void SetOrigin(Vector3 origin)
        {
            Origin = origin;
            if (_shell != null) _shell.SetVector(OriginId, origin);
        }

        public void SetDirection(Vector3 forward)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) return;
            if (_shell != null) _shell.SetVector(DirId, forward.normalized);
        }

        /// <summary>Half-angle of the opened wedge in degrees (100 = the 200 degree view).</summary>
        public void SetReveal(float halfAngle) { if (_shell != null) _shell.SetFloat(RevealId, halfAngle); }

        public void SetGlow(float glow) { if (_shell != null) _shell.SetFloat(GlowId, glow); }
    }
}
