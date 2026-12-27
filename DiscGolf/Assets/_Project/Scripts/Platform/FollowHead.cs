using DiscGolf.Core;
using UnityEngine;

namespace DiscGolf.Platform
{
    /// <summary>Keeps something centred on the player's head (the sky dome), without turning it.</summary>
    public class FollowHead : MonoBehaviour
    {
        void LateUpdate()
        {
            var rig = XRRig.Instance;
            if (rig != null) transform.position = rig.HeadPosition;
        }
    }
}
