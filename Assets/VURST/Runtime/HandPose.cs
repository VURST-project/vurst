using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Conservative flexion from MediaPipe's 21 points. Relative joint angles, not absolute arm tracking.</summary>
    public sealed class HandPose
    {
        readonly float[] _angles = new float[15];
        public float this[int index] => _angles[index];
        public static HandPose From(SensingSample sample, HandSide side)
        {
            var pose=new HandPose();
            if(sample==null||side==HandSide.Unknown)return pose;
            SensedHand selected=null;
            foreach(var hand in sample.Frame.Hands)
                if(hand.Side==side&&hand.Confidence>=.5f&&(selected==null||hand.Confidence>selected.Confidence))selected=hand;
            if(selected==null)return pose;
            var landmarks=selected.Landmarks;
            Vector3 Point(int index)
            {
                var p=landmarks[index];
                return new Vector3(p.X*sample.AspectRatio,-p.Y,-p.Z*sample.AspectRatio);
            }
            float Bend(int a,int b,int c,float deadZone,float limit,Vector3 flexAxis)
            {
                Vector3 x=Point(b)-Point(a),y=Point(c)-Point(b);
                // Ignore lateral finger spreading when a palm basis is available.
                if(flexAxis.sqrMagnitude>.9f){x=Vector3.ProjectOnPlane(x,flexAxis);y=Vector3.ProjectOnPlane(y,flexAxis);}
                if(x.sqrMagnitude<1e-8f||y.sqrMagnitude<1e-8f)return 0;
                return Mathf.Clamp(Vector3.Angle(x,y)-deadZone,0,limit);
            }
            Vector3 palmNormal=Vector3.Cross(Point(9)-Point(0),Point(5)-Point(17)).normalized;
            for(int finger=0;finger<5;finger++)
            {
                int j=1+finger*4,k=finger*3;
                Vector3 axis=Vector3.Cross(Point(j)-Point(0),palmNormal).normalized;
                // Thumb base geometry is less directly comparable; use smaller flexion limits.
                pose._angles[k]=Bend(0,j,j+1,finger==0?25:12,finger==0?35:85,axis);
                pose._angles[k+1]=Bend(j,j+1,j+2,5,finger==0?65:100,axis);
                pose._angles[k+2]=Bend(j+1,j+2,j+3,5,75,axis);
            }
            return pose;
        }
    }
}
