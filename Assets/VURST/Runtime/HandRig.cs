using System;
using System.Collections.Generic;
using UniVRM10;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Applies flexion to UniVRM's normalized control bones. Axes are derived from the
    /// imported neutral palm and finger geometry, not a fixed model-specific axis.</summary>
    public sealed class HandRig
    {
        sealed class Binding
        {
            public readonly Transform Bone;
            public readonly Quaternion Neutral;
            public readonly Vector3 Axis;
            public readonly int Index;
            float _current,_target;
            public Binding(Transform bone,Vector3 worldAxis,int index)
            { Bone=bone;Neutral=bone.localRotation;Axis=bone.InverseTransformDirection(worldAxis).normalized;Index=index; }
            public void Apply(float angle,float blend,float deadband)
            {
                if(blend>=1||Mathf.Abs(angle-_target)>deadband)_target=angle;
                _current=Mathf.Lerp(_current,_target,blend);
                if(Bone)Bone.localRotation=Neutral*Quaternion.AngleAxis(_current,Axis);
            }
        }
        readonly List<Binding> _left=new List<Binding>(),_right=new List<Binding>();
        SensingSample _lastSample;
        bool _hasApplied;
        HandPose _leftPose,_rightPose;
        public int LeftCount=>_left.Count;
        public int RightCount=>_right.Count;
        static readonly string[] Fingers={"Thumb","Index","Middle","Ring","Little"};
        static readonly string[] Joints={"Proximal","Intermediate","Distal"};
        public HandRig(Vrm10Instance avatar)
        {
            var rig=avatar.Runtime.ControlRig;
            if(rig==null)return;
            Build(rig,"Left",_left,-1);
            Build(rig,"Right",_right,1);
        }
        static Transform Bone(Vrm10RuntimeControlRig rig,string name)
            => Enum.TryParse<HumanBodyBones>(name,out var bone)?rig.GetBoneTransform(bone):null;
        static void Build(Vrm10RuntimeControlRig rig,string side,List<Binding> bindings,float normalSign)
        {
            var wrist=Bone(rig,side+"Hand");
            var index=Bone(rig,side+"IndexProximal");
            var middle=Bone(rig,side+"MiddleProximal");
            var little=Bone(rig,side+"LittleProximal");
            if(!wrist||!index||!middle||!little)return;
            Vector3 length=middle.position-wrist.position,width=index.position-little.position;
            Vector3 palm=Vector3.Cross(length,width).normalized*normalSign;
            if(palm.sqrMagnitude<.9f)return;
            for(int f=0;f<Fingers.Length;f++)
            {
                var chain=new Transform[3];
                for(int j=0;j<3;j++)chain[j]=Bone(rig,side+Fingers[f]+Joints[j]);
                for(int j=0;j<3;j++)
                {
                    if(!chain[j])continue;
                    Vector3 direction;
                    if(j<2&&chain[j+1])direction=chain[j+1].position-chain[j].position;
                    else if(j>0&&chain[j-1])direction=chain[j].position-chain[j-1].position;
                    else continue;
                    Vector3 axis=Vector3.Cross(direction,palm).normalized;
                    if(axis.sqrMagnitude<.9f)continue;
                    bindings.Add(new Binding(chain[j],axis,f*3+j));
                }
            }
        }
        public void Apply(SensingSample sample,float deltaTime=0,float response=25,float stability=0)
        {
            if(!_hasApplied||!ReferenceEquals(sample,_lastSample))
            {
                _hasApplied=true;_lastSample=sample;
                _leftPose=HandPose.From(sample,HandSide.Left);_rightPose=HandPose.From(sample,HandSide.Right);
            }
            float blend=sample==null||deltaTime<=0?1:1-Mathf.Exp(-Mathf.Max(1,response)*deltaTime);
            float deadband=2*Mathf.Clamp01(stability);
            foreach(var b in _left)b.Apply(_leftPose[b.Index],blend,deadband);
            foreach(var b in _right)b.Apply(_rightPose[b.Index],blend,deadband);
        }
    }
}
