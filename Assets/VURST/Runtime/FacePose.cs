using UnityEngine;
namespace Vurst
{
    /// <summary>First-pass mapping of MediaPipe expression names and eye-line roll.
    /// No 3D head pose or hand-to-rig retargeting is implied.</summary>
    public readonly struct FacePose
    {
        public readonly float Jaw, BlinkLeft, BlinkRight, Roll;
        public FacePose(float jaw,float blinkLeft,float blinkRight,float roll)
        { Jaw=Mathf.Clamp01(jaw);BlinkLeft=Mathf.Clamp01(blinkLeft);BlinkRight=Mathf.Clamp01(blinkRight);Roll=Mathf.Clamp(roll,-25,25); }
        public static FacePose From(SensingSample sample)
        {
            if(sample==null||!sample.Frame.HasFace)return default;
            var expressions=sample.Frame.Expressions;
            float Read(string key)=>expressions.TryGetValue(key,out var x)?x:0;
            float roll=0;
            var points=sample.Frame.FaceLandmarks;
            if(points.Count>263)
            {
                var a=points[33];var b=points[263];
                float dx=(b.X-a.X)*sample.AspectRatio,dy=b.Y-a.Y;
                if(dx>.001f)roll=-Mathf.Atan2(dy,dx)*Mathf.Rad2Deg;
            }
            return new FacePose(Read("jawOpen"),Read("eyeBlinkLeft"),Read("eyeBlinkRight"),roll);
        }
    }
}
