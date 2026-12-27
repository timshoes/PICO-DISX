using System;
using System.Collections;
using System.Collections.Generic;
using DiscGolf.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif
#if ENABLE_PICO_OPENXR_SDK
using ByteDance.PICO.OpenXR;
using ByteDance.PICO.XR;
#endif

namespace DiscGolf.Platform
{
    /// <summary>The player's real room, in world space: walls, floor and ceiling heights, furniture.</summary>
    [Serializable]
    public class RoomModel
    {
        [Serializable]
        public struct Wall { public Vector3 A, B; }   // the wall's bottom edge, floor height
        [Serializable]
        public struct Box { public Vector3 Center; public Quaternion Rotation; public Vector3 Size; public string Label; }

        public float FloorY;
        public float CeilingY = 2.6f;
        public List<Wall> Walls = new List<Wall>();
        public List<Box> Furniture = new List<Box>();
        public string Source = "none";
        /// <summary>True when this is a made-up room (no scan, or no passthrough to show the real one).</summary>
        public bool StandIn;

        public Vector3 Centroid
        {
            get
            {
                if (Walls.Count == 0) return new Vector3(0f, FloorY, 0f);
                Vector3 s = Vector3.zero;
                foreach (var w in Walls) s += (w.A + w.B) * 0.5f;
                s /= Walls.Count;
                s.y = FloorY;
                return s;
            }
        }

        /// <summary>A plain room around a point: used without a scan (PICO emulator, Editor, no Space Setup).</summary>
        public static RoomModel StandInAround(Vector3 center, Vector3 forward, float floorY)
        {
            var m = new RoomModel { FloorY = floorY, CeilingY = floorY + 2.6f, Source = "stand-in room", StandIn = true };
            forward.y = 0f; if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward; forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 c = new Vector3(center.x, floorY, center.z);
            float hw = 2.2f, hd = 2.4f;
            Vector3 p0 = c - right * hw - forward * hd, p1 = c + right * hw - forward * hd;
            Vector3 p2 = c + right * hw + forward * hd, p3 = c - right * hw + forward * hd;
            m.Walls.Add(new Wall { A = p0, B = p1 });
            m.Walls.Add(new Wall { A = p1, B = p2 });
            m.Walls.Add(new Wall { A = p2, B = p3 });
            m.Walls.Add(new Wall { A = p3, B = p0 });
            // A sofa against the back wall and a low table, so the stand-in reads as a living room.
            m.Furniture.Add(new Box { Center = c - forward * (hd - 0.5f) + Vector3.up * 0.42f, Rotation = Quaternion.LookRotation(forward), Size = new Vector3(2.0f, 0.84f, 0.9f), Label = "sofa" });
            m.Furniture.Add(new Box { Center = c - forward * (hd - 1.6f) + right * 1.2f + Vector3.up * 0.22f, Rotation = Quaternion.LookRotation(forward), Size = new Vector3(0.9f, 0.44f, 0.5f), Label = "table" });
            return m;
        }
    }

    /// <summary>
    /// Finds the player's room. Quest: the room from Space Setup, through AR Foundation planes and
    /// bounding boxes (Unity's Meta OpenXR package). PICO: the room from Room Capture, through the
    /// PICO OpenXR SDK's scene anchors. When the headset has no room yet it asks the system to
    /// map one (once). With no room or no passthrough at all, a stand-in room is used.
    /// </summary>
    public class RoomScanner : MonoBehaviour
    {
        public PassthroughBackdrop Passthrough;
        [Tooltip("Seconds to wait for a room before asking the headset to map one.")]
        public float WaitBeforeCapture = 4f;
        [Tooltip("Seconds to wait in total before using the stand-in room.")]
        public float GiveUpSeconds = 25f;

        public RoomModel Room { get; private set; }
        public string Status { get; private set; } = "starting";
        public event Action<RoomModel> Ready;

        ARPlaneManager _planes;
        ARBoundingBoxManager _boxes;
        bool _captureAsked;

        IEnumerator Start()
        {
            var rig = XRRig.Instance;
            // Let the XR session and passthrough start first.
            float t0 = Time.time;
            while (Time.time - t0 < 2f) yield return null;
            while (Passthrough != null && Passthrough.Status == "starting" && Time.time - t0 < 6f) yield return null;

            bool passthrough = Passthrough != null && Passthrough.PassthroughActive;
            RoomModel room = null;
            if (passthrough)
            {
                Status = "looking for your room";
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
                if (PICOSceneCapture.isEnable)
                {
                    var task = PicoRoomAsync();
                    while (!task.IsCompleted) yield return null;
                    room = task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? task.Result : null;
                    if (task.Exception != null) Debug.Log("[DISX] Room: PICO scene query failed: " + task.Exception.GetBaseException().Message);
                }
                else
#endif
                {
                    yield return MetaRoom(r => room = r);
                }
            }
            else Status = "no passthrough: using a stand-in room";

            if (room == null || room.Walls.Count < 3)
            {
                Vector3 head = rig != null ? rig.HeadPosition : new Vector3(0f, 1.6f, 0f);
                float floor = rig != null && rig.Origin != null ? rig.Origin.transform.position.y : 0f;
                room = RoomModel.StandInAround(head, rig != null ? rig.BodyForward : Vector3.forward, floor);
                if (passthrough) room.Source = "stand-in room (no room found on the headset)";
            }
            room.StandIn = room.StandIn || !passthrough;
            Room = room;
            Status = $"room ready: {room.Source}, {room.Walls.Count} walls, {room.Furniture.Count} pieces of furniture";
            Debug.Log("[DISX] Room: " + Status + $", floor {room.FloorY:0.00}, ceiling {room.CeilingY:0.00}");
            Ready?.Invoke(room);
        }

        // ---------- Quest (AR Foundation: Meta OpenXR planes and bounding boxes) ----------

        IEnumerator MetaRoom(Action<RoomModel> done)
        {
            var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                ? XRGeneralSettings.Instance.Manager.activeLoader : null;
            if (loader == null || loader.GetLoadedSubsystem<XRPlaneSubsystem>() == null)
            {
                Debug.Log("[DISX] Room: no plane subsystem on this runtime");
                done(null);
                yield break;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            const string scenePermission = "com.oculus.permission.USE_SCENE";
            if (!Permission.HasUserAuthorizedPermission(scenePermission))
            {
                Permission.RequestUserPermission(scenePermission);
                float pt = Time.time;
                while (!Permission.HasUserAuthorizedPermission(scenePermission) && Time.time - pt < 20f) yield return null;
                Debug.Log("[DISX] Room: scene permission " + (Permission.HasUserAuthorizedPermission(scenePermission) ? "granted" : "not granted"));
            }
#endif
            var rig = XRRig.Instance;
            var originGo = rig != null && rig.Origin != null ? rig.Origin.gameObject : gameObject;
            _planes = originGo.GetComponent<ARPlaneManager>();
            if (_planes == null) _planes = originGo.AddComponent<ARPlaneManager>();
            _planes.enabled = true;
            if (loader.GetLoadedSubsystem<XRBoundingBoxSubsystem>() != null)
            {
                _boxes = originGo.GetComponent<ARBoundingBoxManager>();
                if (_boxes == null) _boxes = originGo.AddComponent<ARBoundingBoxManager>();
                _boxes.enabled = true;
            }

            float start = Time.time;
            while (Time.time - start < GiveUpSeconds)
            {
                var room = ReadMetaRoom();
                if (room != null && room.Walls.Count >= 3)
                {
                    // Give bounding boxes a moment to arrive with the walls.
                    float settle = Time.time;
                    while (Time.time - settle < 1.0f) yield return null;
                    done(ReadMetaRoom());
                    yield break;
                }
                if (!_captureAsked && Time.time - start > WaitBeforeCapture)
                {
                    _captureAsked = true;
                    Status = "no room on this headset: opening Space Setup";
                    bool asked = RequestMetaSceneCapture();
                    Debug.Log("[DISX] Room: no walls yet, asked the headset to map the room: " + asked);
                    if (asked) start = Time.time; // the player is mapping now; wait again
                }
                yield return null;
            }
            done(null);
        }

        static bool RequestMetaSceneCapture()
        {
#if UNITY_ANDROID || UNITY_EDITOR
            var session = UnityEngine.Object.FindAnyObjectByType<ARSession>();
            if (session != null && session.subsystem is UnityEngine.XR.OpenXR.Features.Meta.MetaOpenXRSessionSubsystem meta)
                return meta.TryRequestSceneCapture();
#endif
            return false;
        }

        RoomModel ReadMetaRoom()
        {
            if (_planes == null) return null;
            var m = new RoomModel { Source = "Quest Space Setup" };
            float floor = float.NaN, ceiling = float.NaN;
            var walls = new List<ARPlane>();
            foreach (var p in _planes.trackables)
            {
                var c = p.classifications;
                if ((c & PlaneClassifications.Floor) != 0) floor = p.center.y;
                else if ((c & PlaneClassifications.Ceiling) != 0) ceiling = p.center.y;
                else if ((c & (PlaneClassifications.WallFace | PlaneClassifications.InvisibleWallFace)) != 0) walls.Add(p);
                else if ((c & (PlaneClassifications.Table | PlaneClassifications.SeatOfAnyType)) != 0 && _boxes == null)
                {
                    // A table or seat top without a box: a box from the top down to the floor.
                    m.Furniture.Add(new RoomModel.Box { Center = p.center, Rotation = p.transform.rotation, Size = new Vector3(p.size.x, 0.02f, p.size.y), Label = c.ToString() });
                }
            }
            if (float.IsNaN(floor)) floor = XRRig.Instance != null && XRRig.Instance.Origin != null ? XRRig.Instance.Origin.transform.position.y : 0f;
            if (float.IsNaN(ceiling)) ceiling = floor + 2.6f;
            m.FloorY = floor;
            m.CeilingY = ceiling;
            foreach (var w in walls)
            {
                Vector3 c = w.center;
                Vector3 along = w.transform.right * (w.size.x * 0.5f);
                Vector3 a = c - along, b = c + along;
                a.y = floor; b.y = floor;
                m.Walls.Add(new RoomModel.Wall { A = a, B = b });
            }
            if (_boxes != null)
                foreach (var b in _boxes.trackables)
                {
                    var c = b.classifications;
                    m.Furniture.Add(new RoomModel.Box { Center = b.transform.position, Rotation = b.transform.rotation, Size = b.size, Label = c.ToString() });
                }
            return m;
        }

#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
        // ---------- PICO (PICO OpenXR SDK scene capture) ----------

        async System.Threading.Tasks.Task<RoomModel> PicoRoomAsync()
        {
            var start = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SceneCapture);
            Debug.Log("[DISX] Room: PICO scene provider " + start);
            var query = await PXR_MixedReality.QuerySceneAnchorAsync(null);
            if (query.result != PxrResult.SUCCESS || query.anchorHandleList == null || query.anchorHandleList.Count == 0)
            {
                Debug.Log("[DISX] Room: PICO has no room yet (" + query.result + "), opening room capture");
                var cap = await PXR_MixedReality.StartSceneCaptureAsync();
                if (cap != PxrResult.SUCCESS) return null;
                query = await PXR_MixedReality.QuerySceneAnchorAsync(null);
                if (query.result != PxrResult.SUCCESS || query.anchorHandleList == null) return null;
            }
            return ReadPicoRoom(query.anchorHandleList);
        }

        static RoomModel ReadPicoRoom(List<ulong> handles)
        {
            var rig = XRRig.Instance;
            Pose World(Vector3 p, Quaternion r) => rig != null ? rig.ToWorld(new Pose(p, r)) : new Pose(p, r);
            var m = new RoomModel { Source = "PICO room capture" };
            float floor = float.NaN, ceiling = float.NaN;
            var wallPoses = new List<(Pose pose, Vector2 extent)>();
            foreach (var h in handles)
            {
                if (PXR_MixedReality.GetSceneSemanticLabel(h, out var label) != PxrResult.SUCCESS) continue;
                if (PXR_MixedReality.LocateAnchor(h, out var ap, out var ar) != PxrResult.SUCCESS) continue;
                var pose = World(ap, ar);
                switch (label)
                {
                    case PxrSemanticLabel.Floor: floor = pose.position.y; break;
                    case PxrSemanticLabel.Ceiling: ceiling = pose.position.y; break;
                    case PxrSemanticLabel.Wall:
                    case PxrSemanticLabel.VirtualWall:
                        if (PXR_MixedReality.GetSceneBox2DData(h, out _, out var ext) == PxrResult.SUCCESS) wallPoses.Add((pose, ext));
                        break;
                    case PxrSemanticLabel.Door:
                    case PxrSemanticLabel.Window:
                    case PxrSemanticLabel.Opening:
                    case PxrSemanticLabel.WallArt:
                    case PxrSemanticLabel.Unknown:
                        break;
                    default:
                        if (PXR_MixedReality.GetSceneBox3DData(h, out var bp, out _, out var bext) == PxrResult.SUCCESS)
                            m.Furniture.Add(new RoomModel.Box { Center = pose.position + pose.rotation * bp, Rotation = pose.rotation, Size = bext, Label = label.ToString() });
                        break;
                }
            }
            if (float.IsNaN(floor)) floor = rig != null && rig.Origin != null ? rig.Origin.transform.position.y : 0f;
            if (float.IsNaN(ceiling)) ceiling = floor + 2.6f;
            m.FloorY = floor; m.CeilingY = ceiling;
            foreach (var (pose, ext) in wallPoses)
            {
                Vector3 along = pose.rotation * Vector3.right * (ext.x * 0.5f);
                Vector3 a = pose.position - along, b = pose.position + along;
                a.y = floor; b.y = floor;
                m.Walls.Add(new RoomModel.Wall { A = a, B = b });
            }
            return m;
        }
#endif
    }
}
