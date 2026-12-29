using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// Still water that holds the cliffs, trees and sky. Once, when the world is built, a small cube
    /// picture of the surroundings is taken from the middle of each pool and handed to its water,
    /// which looks it up along the reflected ray (corrected for the pool's size so near banks sit in
    /// the right place). No mirror camera runs while playing: the cost is one look-up per pixel.
    /// </summary>
    public partial class WorldGenerator
    {
        [Tooltip("Size of each pool's reflection picture (pixels a side; 0 turns reflections off). Set per device tier.")]
        public int ReflectionSize = 128;

        struct ReflectSpot { public Renderer Water; public Vector3 Centre; public float Reach; }
        readonly List<ReflectSpot> _reflectSpots = new List<ReflectSpot>();
        readonly List<RenderTexture> _reflectTextures = new List<RenderTexture>();
        static readonly int s_ReflCube = Shader.PropertyToID("_ReflCube"), s_ReflCentre = Shader.PropertyToID("_ReflCentre");

        /// <summary>How deep the water is at a point (0 at the bank, 1 at about a metre), from the ground itself.</summary>
        float ShoreDepth(float x, float z, float waterY) => Mathf.Clamp01((waterY - HeightAt(x, z)) / 0.9f);

        void AddReflection(GameObject water, Vector3 centreCourse, float reach)
        {
            var r = water != null ? water.GetComponent<Renderer>() : null;
            if (r != null) _reflectSpots.Add(new ReflectSpot { Water = r, Centre = centreCourse, Reach = reach });
        }

        void ReleaseReflections()
        {
            foreach (var t in _reflectTextures) if (t != null) { t.Release(); Kill(t); }
            _reflectTextures.Clear();
        }

        /// <summary>Takes each pool's picture of its surroundings. Call once the world is complete.</summary>
        System.Collections.IEnumerator CaptureReflections()
        {
            ReleaseReflections();
            if (ReflectionSize <= 0 || _reflectSpots.Count == 0) { _reflectSpots.Clear(); yield break; }
            float t0 = Time.realtimeSinceStartup;
            var go = new GameObject("Reflection camera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.70f, 0.90f);
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 4000f;
            cam.allowMSAA = false; cam.allowHDR = true;
            int done = 0;
            foreach (var spot in _reflectSpots)
            {
                if (spot.Water == null) continue;
                var rt = new RenderTexture(ReflectionSize, ReflectionSize, 16, RenderTextureFormat.ARGBHalf)
                { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, name = "Pool reflection" };
                rt.Create();
                Vector3 eye = Root.TransformPoint(spot.Centre + Vector3.up * 0.4f);
                go.transform.position = eye;
                // The water itself stays out of its own picture.
                bool was = spot.Water.enabled;
                // One face a frame, so the headset never waits on a whole picture.
                bool ok = true;
                for (int face = 0; face < 6 && ok; face++)
                {
                    spot.Water.enabled = false;
                    ok = cam.RenderToCubemap(rt, 1 << face);
                    spot.Water.enabled = was;
                    if (Application.isPlaying) yield return null;
                }
                if (spot.Water == null) { rt.Release(); Kill(rt); continue; }
                if (!ok) { rt.Release(); Kill(rt); continue; }
                _reflectTextures.Add(rt);
                var block = new MaterialPropertyBlock();
                spot.Water.GetPropertyBlock(block);
                block.SetTexture(s_ReflCube, rt);
                block.SetVector(s_ReflCentre, new Vector4(eye.x, eye.y, eye.z, spot.Reach));
                spot.Water.SetPropertyBlock(block);
                done++;
            }
            Kill(go);
            Debug.Log($"[DISX] Water reflections: {done} of {_reflectSpots.Count} pools, {ReflectionSize} px, in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
            _reflectSpots.Clear();
        }
    }
}
