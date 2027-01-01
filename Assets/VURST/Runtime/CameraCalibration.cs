using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Physical camera coordinate correction, independent of virtual scene camera.
    /// Mount angles rotate relative measured motion into avatar space; neutral calibration removes
    /// the resting pose and gaze. This does not modify the MediaPipe model or infer lens distortion.</summary>
    public sealed class CameraCalibration
    {
        public float Pitch { get; private set; }
        public float Yaw { get; private set; }
        public float Roll { get; private set; }
        public bool Mirror { get; private set; }
        public float SideOffsetCm { get; private set; }
        public float HeightOffsetCm { get; private set; }
        public float DistanceCm { get; private set; }=60;
        public float HorizontalFov { get; private set; }=70;
        public float VerticalFov { get; private set; }=43;
        public bool Calibrated { get; private set; }
        public float GazeGain { get; set; }=1;
        public float GazeDeadZone { get; set; }
        public bool InvertGazeX { get; set; }
        public bool InvertGazeY { get; set; }
        SensingRotation _neutral;
        Vector2 _neutralGaze;
        bool _hasNeutralGaze;
        public void SetPlacement(float heightOffsetCm,float distanceCm,float pitch,float yaw,float roll,float horizontalFov,float verticalFov,bool mirror,float sideOffsetCm=0)
        {
            SideOffsetCm=Mathf.Clamp(Finite(sideOffsetCm),-150,150);
            HeightOffsetCm=Mathf.Clamp(Finite(heightOffsetCm),-100,100);
            DistanceCm=Mathf.Clamp(Finite(distanceCm),10,300);
            Pitch=Mathf.Clamp(Finite(pitch),-90,90);Yaw=Mathf.Clamp(Finite(yaw),-180,180);Roll=Mathf.Clamp(Finite(roll),-180,180);
            HorizontalFov=Mathf.Clamp(Finite(horizontalFov),1,179);VerticalFov=Mathf.Clamp(Finite(verticalFov),1,179);Mirror=mirror;
        }
        public float SuggestedPitch => -Mathf.Atan2(HeightOffsetCm,Mathf.Sqrt(DistanceCm*DistanceCm+SideOffsetCm*SideOffsetCm))*Mathf.Rad2Deg;
        static float Finite(float value)=>float.IsNaN(value)||float.IsInfinity(value)?0:value;
        public bool CaptureNeutral(SensingFrame frame)
        {
            if(frame==null||!frame.HasFace||!frame.HeadRotation.HasValue)return false;
            _neutral=frame.HeadRotation.Value;Calibrated=true;
            _hasNeutralGaze=TryMeanGaze(frame,out _neutralGaze);
            return true;
        }
        public void ResetNeutral(){Calibrated=false;_hasNeutralGaze=false;_neutralGaze=Vector2.zero;}
        static Quaternion ToAvatar(SensingRotation q,bool mirror)
        {
            // Camera image-right points toward avatar-space -X when viewed from +Z.
            // A reflection transforms the quaternion axial vector by det(S)*S.
            return mirror?new Quaternion(q.X,q.Y,q.Z,q.W):new Quaternion(q.X,-q.Y,-q.Z,q.W);
        }
        public Quaternion CorrectHead(SensingRotation q)
        {
            var measured=ToAvatar(q,Mirror);
            if(Calibrated)measured=measured*Quaternion.Inverse(ToAvatar(_neutral,Mirror));
            var mount=Quaternion.Euler(Pitch,Yaw,Roll);
            var rotation=mount*measured*Quaternion.Inverse(mount);
            var e=rotation.eulerAngles;
            return Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0,e.x),-65,65),
                Mathf.Clamp(Mathf.DeltaAngle(0,e.y),-85,85),Mathf.Clamp(Mathf.DeltaAngle(0,e.z),-55,55));
        }
        static bool TryMeanGaze(SensingFrame frame,out Vector2 cue)
        {
            cue=Vector2.zero;int count=0;
            if(frame.LeftEyeGaze.HasValue&&(!frame.Expressions.TryGetValue("eyeBlinkLeft",out var l)||l<.7f)){var g=frame.LeftEyeGaze.Value;cue+=new Vector2(g.X,g.Y);count++;}
            if(frame.RightEyeGaze.HasValue&&(!frame.Expressions.TryGetValue("eyeBlinkRight",out var r)||r<.7f)){var g=frame.RightEyeGaze.Value;cue+=new Vector2(g.X,g.Y);count++;}
            if(count==0)return false;cue/=count;return true;
        }
        public bool TryGaze(SensingFrame frame,out Vector2 degrees)
        {
            degrees=Vector2.zero;
            if(frame==null||!frame.HasFace||!TryMeanGaze(frame,out var gaze))return false;
            if(_hasNeutralGaze)gaze-=_neutralGaze;
            float dead=Mathf.Clamp(Finite(GazeDeadZone),0,.5f),gain=Mathf.Clamp(Finite(GazeGain),0,2);
            float Cue(float v)=>Mathf.Sign(v)*Mathf.Max(0,Mathf.Abs(v)-dead)/(1-dead);
            degrees=new Vector2(Mathf.Clamp((Mirror?1:-1)*(InvertGazeX?-1:1)*Cue(gaze.x)*25*gain,-25,25),
                Mathf.Clamp((InvertGazeY?-1:1)*Cue(gaze.y)*20*gain,-20,20));
            return true;
        }
    }
}
