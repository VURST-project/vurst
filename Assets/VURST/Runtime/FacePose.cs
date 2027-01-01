using UnityEngine;
namespace Vurst
{
    /// <summary>Normalized face pose and optional VRM look-at angles; fallback eye-line roll.</summary>
    public readonly struct FacePose
    {
        public readonly float Jaw,BlinkLeft,BlinkRight,Roll,SmileLeft,SmileRight;
        readonly Quaternion _rotation;
        public readonly Vector2 GazeDegrees;
        public readonly bool HasGaze;
        public Quaternion Rotation=>_rotation.x==0 && _rotation.y==0 && _rotation.z==0 && _rotation.w==0 ? Quaternion.identity : _rotation;
        public FacePose(float jaw,float blinkLeft,float blinkRight,float roll)
            :this(jaw,blinkLeft,blinkRight,Quaternion.Euler(0,0,Mathf.Clamp(roll,-25,25)),Vector2.zero,false,Mathf.Clamp(roll,-25,25)){}
        FacePose(float jaw,float blinkLeft,float blinkRight,Quaternion rotation,Vector2 gaze,bool hasGaze,float roll,float smileLeft=0,float smileRight=0)
        {Jaw=Mathf.Clamp01(jaw);BlinkLeft=Mathf.Clamp01(blinkLeft);BlinkRight=Mathf.Clamp01(blinkRight);_rotation=rotation;GazeDegrees=gaze;HasGaze=hasGaze;Roll=roll;SmileLeft=Mathf.Clamp01(smileLeft);SmileRight=Mathf.Clamp01(smileRight);}
        public static FacePose From(SensingSample sample,CameraCalibration calibration=null)
        {
            if(sample==null||!sample.Frame.HasFace)return default;
            calibration??=new CameraCalibration();
            var expressions=sample.Frame.Expressions;
            float Read(string key)=>expressions.TryGetValue(key,out var x)?x:0;
            float roll=0;
            var points=sample.Frame.FaceLandmarks;
            if(points.Count>263)
            {
                var a=points[33];var b=points[263];
                float dx=(b.X-a.X)*sample.AspectRatio,dy=b.Y-a.Y;
                if(dx>.001f)roll=Mathf.Clamp(-Mathf.Atan2(dy,dx)*Mathf.Rad2Deg,-25,25);
            }
            Quaternion rotation=sample.Frame.HeadRotation.HasValue?calibration.CorrectHead(sample.Frame.HeadRotation.Value):Quaternion.Euler(0,0,roll);
            bool gaze=calibration.TryGaze(sample.Frame,out var angles);
            return new FacePose(Read("jawOpen"),Read("eyeBlinkLeft"),Read("eyeBlinkRight"),rotation,angles,gaze,roll,Read("mouthSmileLeft"),Read("mouthSmileRight"));
        }
        public FacePose WithSmile(float left,float right)=>new FacePose(Jaw,BlinkLeft,BlinkRight,Rotation,GazeDegrees,HasGaze,Roll,left,right);
        public FacePose WithChannels(bool head,bool gaze,bool blinkJaw,bool smile=true,float smileGain=1)=>new FacePose(blinkJaw?Jaw:0,blinkJaw?BlinkLeft:0,blinkJaw?BlinkRight:0,
            head?Rotation:Quaternion.identity,gaze?GazeDegrees:Vector2.zero,gaze&&HasGaze,head?Roll:0,smile?SmileLeft*smileGain:0,smile?SmileRight*smileGain:0);
        public FacePose StabilizeOrientation(FacePose previous,float strength,bool head,bool gaze)=>StabilizeOrientation(previous,strength,strength,head,gaze);
        public FacePose StabilizeOrientation(FacePose previous,float headStrength,float gazeStrength,bool head,bool gaze)
        {
            float headAmount=Mathf.Clamp01(headStrength),gazeAmount=Mathf.Clamp01(gazeStrength);
            var rotation=head&&Quaternion.Angle(previous.Rotation,Rotation)<1.2f*headAmount?previous.Rotation:Rotation;
            var angles=gaze&&HasGaze&&previous.HasGaze&&Vector2.Distance(previous.GazeDegrees,GazeDegrees)<.9f*gazeAmount?previous.GazeDegrees:GazeDegrees;
            return new FacePose(Jaw,BlinkLeft,BlinkRight,rotation,angles,HasGaze,Roll,SmileLeft,SmileRight);
        }
        public static FacePose Blend(FacePose a,FacePose b,float t)=>Blend(a,b,t,t,t);
        public static FacePose Blend(FacePose a,FacePose b,float head,float gaze,float expression)=>new FacePose(Mathf.Lerp(a.Jaw,b.Jaw,expression),
            Mathf.Lerp(a.BlinkLeft,b.BlinkLeft,expression),Mathf.Lerp(a.BlinkRight,b.BlinkRight,expression),Quaternion.Slerp(a.Rotation,b.Rotation,head),
            Vector2.Lerp(a.GazeDegrees,b.GazeDegrees,gaze),b.HasGaze,Mathf.Lerp(a.Roll,b.Roll,head),Mathf.Lerp(a.SmileLeft,b.SmileLeft,expression),Mathf.Lerp(a.SmileRight,b.SmileRight,expression));
    }
}
