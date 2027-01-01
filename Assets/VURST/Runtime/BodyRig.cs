using System.Collections.Generic;
using UniVRM10;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Confidence-gated estimated body orientations, no root translation or ground-contact claim.</summary>
    internal sealed class BodyRig
    {
        sealed class Segment
        {
            public Transform Bone;
            public Quaternion Neutral;
            public Vector3 LocalAxis;
            public BodyLandmark A,B;
            public void Apply(Vector3? direction,float blend)
            {
                if(!Bone)return;
                var goal=Neutral;
                if(direction.HasValue&&direction.Value.sqrMagnitude>.00001f){
                    Vector3 parentDirection=Bone.parent?Bone.parent.InverseTransformDirection(direction.Value):direction.Value;
                    goal=Quaternion.FromToRotation(Neutral*LocalAxis,parentDirection)*Neutral;
                }
                Bone.localRotation=direction.HasValue?Quaternion.Slerp(Bone.localRotation,goal,blend):Neutral;
            }
        }
        sealed class Torso
        {
            public Transform Bone;
            public Quaternion Neutral,ModelOffset;
            public void Apply(Quaternion? worldBasis,float blend)
            {
                if(!Bone)return;
                if(!worldBasis.HasValue){Bone.localRotation=Neutral;return;}
                var world=worldBasis.Value*ModelOffset;
                var local=Bone.parent?Quaternion.Inverse(Bone.parent.rotation)*world:world;
                Bone.localRotation=Quaternion.Slerp(Bone.localRotation,local,blend);
            }
        }
        readonly List<Segment> _segments=new();
        readonly Transform _root;
        Torso _hips,_chest;
        public BodyRig(Vrm10Instance avatar)
        {
            _root=avatar.transform;var rig=avatar.Runtime.ControlRig;
            if(rig==null)return;
            Transform B(HumanBodyBones id)=>rig.GetBoneTransform(id);
            void Add(HumanBodyBones a,HumanBodyBones b,BodyLandmark p,BodyLandmark q)
            {
                var bone=B(a);var child=B(b);if(!bone||!child)return;
                var direction=bone.InverseTransformDirection(child.position-bone.position).normalized;
                if(direction.sqrMagnitude<.9f)return;
                _segments.Add(new Segment{Bone=bone,Neutral=bone.localRotation,LocalAxis=direction,A=p,B=q});
            }
            var lh=B(HumanBodyBones.LeftUpperLeg);var rh=B(HumanBodyBones.RightUpperLeg);
            var ls=B(HumanBodyBones.LeftUpperArm);var rs=B(HumanBodyBones.RightUpperArm);
            if(lh&&rh&&ls&&rs){
                var up=(ls.position+rs.position-lh.position-rh.position)*.5f;
                if(TryBasis(rh.position-lh.position,up,out var hipsBasis)){
                    var hips=B(HumanBodyBones.Hips);
                    if(hips)_hips=new Torso{Bone=hips,Neutral=hips.localRotation,ModelOffset=Quaternion.Inverse(hipsBasis)*hips.rotation};
                }
                if(TryBasis(rs.position-ls.position,up,out var chestBasis)){
                    var chest=B(HumanBodyBones.Chest);
                    if(!chest)chest=B(HumanBodyBones.Spine);
                    if(chest)_chest=new Torso{Bone=chest,Neutral=chest.localRotation,ModelOffset=Quaternion.Inverse(chestBasis)*chest.rotation};
                }
            }
            Add(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,BodyLandmark.LeftShoulder,BodyLandmark.LeftElbow);
            Add(HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,BodyLandmark.LeftElbow,BodyLandmark.LeftWrist);
            Add(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,BodyLandmark.RightShoulder,BodyLandmark.RightElbow);
            Add(HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,BodyLandmark.RightElbow,BodyLandmark.RightWrist);
            Add(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,BodyLandmark.LeftHip,BodyLandmark.LeftKnee);
            Add(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,BodyLandmark.LeftKnee,BodyLandmark.LeftAnkle);
            Add(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,BodyLandmark.RightHip,BodyLandmark.RightKnee);
            Add(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,BodyLandmark.RightKnee,BodyLandmark.RightAnkle);
            Add(HumanBodyBones.LeftFoot,HumanBodyBones.LeftToes,BodyLandmark.LeftAnkle,BodyLandmark.LeftFootIndex);
            Add(HumanBodyBones.RightFoot,HumanBodyBones.RightToes,BodyLandmark.RightAnkle,BodyLandmark.RightFootIndex);
        }
        internal static bool Visible(SensingBodyPoint p)=>p.Visibility.HasValue&&p.Visibility.Value>=.55f&&(!p.Presence.HasValue||p.Presence.Value>=.55f);
        static BodyLandmark Swap(BodyLandmark p)
        {
            int i=(int)p;
            // All paired shoulder-through-foot landmarks have left odd, right even indices.
            return i>=11?(BodyLandmark)(i%2==1?i+1:i-1):p;
        }
        static bool TryBasis(Vector3 right,Vector3 up,out Quaternion basis)
        {
            basis=Quaternion.identity;
            if(right.sqrMagnitude<.00001f||up.sqrMagnitude<.00001f)return false;
            right.Normalize();up=(up-Vector3.Dot(up,right)*right).normalized;
            if(up.sqrMagnitude<.9f)return false;
            basis=Quaternion.LookRotation(Vector3.Cross(right,up),up);return true;
        }
        public void Apply(SensingSample sample,CameraCalibration calibration,float dt,float smoothing)
        {
            var body=sample?.Frame.Body;
            float blend=dt<=0?1:1-Mathf.Exp(-Mathf.Max(1,smoothing)*dt);
            bool mirror=calibration?.Mirror??false;
            Quaternion mount=calibration==null?Quaternion.identity:Quaternion.Euler(calibration.Pitch,calibration.Yaw,calibration.Roll);
            Vector3? P(BodyLandmark key)
            {
                if(body==null)return null;
                var source=body.WorldLandmarks[(int)(mirror?Swap(key):key)];
                if(!Visible(source))return null;
                var p=source.Point;
                return _root.TransformDirection(mount*new Vector3(mirror?p.X:-p.X,-p.Y,-p.Z));
            }
            Vector3? lh=P(BodyLandmark.LeftHip),rh=P(BodyLandmark.RightHip),ls=P(BodyLandmark.LeftShoulder),rs=P(BodyLandmark.RightShoulder);
            Quaternion? hips=null,chest=null;
            if(lh.HasValue&&rh.HasValue&&ls.HasValue&&rs.HasValue){
                Vector3 up=(ls.Value+rs.Value-lh.Value-rh.Value)*.5f;
                if(TryBasis(rh.Value-lh.Value,up,out var h))hips=h;
                if(TryBasis(rs.Value-ls.Value,up,out var c))chest=c;
            }
            _hips?.Apply(hips,blend);_chest?.Apply(chest,blend);
            foreach(var s in _segments){var a=P(s.A);var b=P(s.B);s.Apply(a.HasValue&&b.HasValue?b.Value-a.Value:null,blend);}
        }
    }
}
