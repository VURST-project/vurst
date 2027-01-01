using UnityEngine;

namespace Vurst
{
    /// <summary>Shared target-centered scene navigation math.</summary>
    internal static class SceneOrbit
    {
        // Rotate both the view direction and its framing offset around a stable subject.
        internal static Vector3 RotateFocus(Vector3 focus,Vector3 anchor,Quaternion before,Quaternion after)
            =>anchor+(after*Quaternion.Inverse(before))*(focus-anchor);

        internal static float FrameDistance(float radius,float verticalFov,float aspect)
        {
            var half=verticalFov*.5f*Mathf.Deg2Rad;
            var limiting=Mathf.Min(half,Mathf.Atan(Mathf.Tan(half)*Mathf.Max(.1f,aspect)));
            return Mathf.Max(.45f,radius/Mathf.Max(.01f,Mathf.Sin(limiting))*1.1f);
        }
    }
}
