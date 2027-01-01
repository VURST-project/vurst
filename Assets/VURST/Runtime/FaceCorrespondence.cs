using System;
using System.Collections.Generic;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    [Serializable]
    public sealed class AvatarFaceProfile
    {
        public string avatarPath="";
        public Vector3[] anchors=Array.Empty<Vector3>();
        internal static bool Valid(Vector3[] value)
        {
            if(value==null||value.Length!=FaceCorrespondence.Count)return false;
            foreach(var p in value)
                if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)||p.sqrMagnitude>9)return false;
            return true;
        }
        internal static AvatarFaceProfile[] Sanitize(AvatarFaceProfile[] profiles)
        {
            var result=new List<AvatarFaceProfile>();
            foreach(var p in profiles??Array.Empty<AvatarFaceProfile>())
            {
                if(p==null||string.IsNullOrWhiteSpace(p.avatarPath)||!AvatarHistory.FileName(p.avatarPath).EndsWith(".vrm",StringComparison.OrdinalIgnoreCase)||!Valid(p.anchors))continue;
                if(result.Exists(x=>AvatarHistory.Same(x.avatarPath,p.avatarPath)))continue;
                result.Add(new AvatarFaceProfile{avatarPath=p.avatarPath,anchors=(Vector3[])p.anchors.Clone()});
                if(result.Count>=32)break;
            }
            return result.ToArray();
        }
    }

    /// <summary>Eye/mouth correspondence in head-local coordinates. Observed calibration is memory-only.</summary>
    internal sealed class FaceCorrespondence
    {
        internal const int Count=4;
        internal const int LeftEye=0, RightEye=1, LeftMouth=2, RightMouth=3;
        internal Transform Head {get;private set;}
        internal Vector3[] Anchors {get;private set;}
        internal Vector3[] SmileDeltas {get;private set;}
        internal bool HasAnchors=>Head&&AvatarFaceProfile.Valid(Anchors);
        internal bool EstimatedFromMorph {get;private set;}
        AvatarFaceProfile[] _profiles=Array.Empty<AvatarFaceProfile>();
        string _path="";
        Vector2 _neutral,_reference;
        Quaternion _neutralHead;
        bool _hasNeutralHead,_neutralReady,_leftReady,_rightReady;
        internal bool NeutralReady=>_neutralReady;
        internal bool ReferenceReady=>_leftReady||_rightReady;
        internal AvatarFaceProfile[] Snapshot()=>AvatarFaceProfile.Sanitize(_profiles);
        internal void Restore(AvatarFaceProfile[] profiles){_profiles=AvatarFaceProfile.Sanitize(profiles);}
        internal void Bind(AvatarSession session,string path,bool forceAuto=false)
        {
            _path=path??"";
            Head=null;Anchors=null;SmileDeltas=null;EstimatedFromMorph=false;
            ResetResponse();
            if(!session||!session.TryFaceAnchors(out var head,out var points,out var deltas,out bool morph))return;
            Head=head;Anchors=points;SmileDeltas=deltas;EstimatedFromMorph=morph;
            if(!forceAuto)
            {
                foreach(var profile in _profiles)
                    if(AvatarHistory.Same(profile.avatarPath,_path)){Anchors=(Vector3[])profile.anchors.Clone();break;}
            }
            else Save();
        }
        internal void Save()
        {
            if(!HasAnchors||string.IsNullOrWhiteSpace(_path))return;
            var profiles=new List<AvatarFaceProfile>{new AvatarFaceProfile{avatarPath=_path,anchors=(Vector3[])Anchors.Clone()}};
            foreach(var p in _profiles)
                if(!AvatarHistory.Same(p.avatarPath,_path))profiles.Add(p);
            _profiles=AvatarFaceProfile.Sanitize(profiles.ToArray());
        }
        internal bool SetAnchor(int index,Vector3 local)
        {
            if(!HasAnchors||index<0||index>=Count||!float.IsFinite(local.x)||!float.IsFinite(local.y)||!float.IsFinite(local.z)||local.sqrMagnitude>9)return false;
            Anchors[index]=local;Save();return true;
        }
        internal Vector3 LocalPoint(int index,FacePose pose)
            =>Anchors[index]+(SmileDeltas==null?Vector3.zero:SmileDeltas[index]*(index==LeftMouth?pose.SmileLeft:index==RightMouth?pose.SmileRight:0));
        internal bool TryProjected(UnityEngine.Camera camera,FacePose pose,out Vector2[] normalized)
        {
            normalized=null;if(!HasAnchors||!camera)return false;
            normalized=new Vector2[Count];
            for(int i=0;i<Count;i++){
                var viewport=camera.WorldToViewportPoint(Head.TransformPoint(LocalPoint(i,pose)));
                normalized[i]=viewport.z<=0?new Vector2(-1,-1):new Vector2(viewport.x,1-viewport.y);
            }
            return true;
        }
        internal bool CorrectProjected(UnityEngine.Camera camera,FacePose pose,int index,Vector2 normalized)
        {
            if(!HasAnchors||!camera||index<0||index>=Count)return false;
            var p=camera.WorldToViewportPoint(Head.TransformPoint(LocalPoint(index,pose)));
            if(p.z<=0)return false;
            var world=camera.ViewportToWorldPoint(new Vector3(Mathf.Clamp01(normalized.x),1-Mathf.Clamp01(normalized.y),p.z));
            // Correct the neutral anchor while retaining the estimated current expression offset.
            return SetAnchor(index,Head.InverseTransformPoint(world)-(LocalPoint(index,pose)-Anchors[index]));
        }
        internal static bool TryObserved(SensingSample sample,out Vector2[] points)
        {
            points=null;if(sample?.Frame.FaceLandmarks==null||sample.Frame.FaceLandmarks.Count<=362)return false;
            var face=sample.Frame.FaceLandmarks;
            Vector2 P(int i)=>new Vector2(face[i].X,face[i].Y);
            points=new[]{(P(362)+P(263))*.5f,(P(33)+P(133))*.5f,P(291),P(61)};
            foreach(var p in points)if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||p.x<0||p.x>1||p.y<0||p.y>1){points=null;return false;}
            return true;
        }
        // In-plane roll and camera zoom cancel when measured against an aspect-correct eye line.
        internal static bool TryLifts(SensingSample sample,out Vector2 lift)
        {
            lift=default;if(!TryObserved(sample,out var points)||!float.IsFinite(sample.AspectRatio)||sample.AspectRatio<=0)return false;
            for(int i=0;i<Count;i++)points[i]=Vector2.Scale(points[i],new Vector2(sample.AspectRatio,1));
            Vector2 eye=points[LeftEye]-points[RightEye];if(eye.magnitude<.015f)return false;
            Vector2 right=eye.normalized;if(right.x<0)right=-right;
            Vector2 up=new Vector2(right.y,-right.x),center=(points[LeftEye]+points[RightEye])*.5f;
            lift=new Vector2(Vector2.Dot(points[LeftMouth]-center,up),Vector2.Dot(points[RightMouth]-center,up))/eye.magnitude;
            return float.IsFinite(lift.x)&&float.IsFinite(lift.y);
        }
        static Quaternion Rotation(SensingRotation p)=>new Quaternion(p.X,p.Y,p.Z,p.W);
        bool SimilarHead(SensingSample sample)
            =>!_hasNeutralHead||sample?.Frame.HeadRotation==null||Quaternion.Angle(_neutralHead,Rotation(sample.Frame.HeadRotation.Value))<15;
        internal bool CaptureNeutral(SensingSample sample)
        {
            if(!TryLifts(sample,out var measured))return false;
            _neutral=measured;
            _neutralReady=true;_leftReady=_rightReady=false;_reference=default;
            _hasNeutralHead=sample.Frame.HeadRotation.HasValue;
            if(_hasNeutralHead)_neutralHead=Rotation(sample.Frame.HeadRotation.Value);
            return true;
        }
        internal bool CaptureReference(SensingSample sample)
        {
            if(!_neutralReady||!SimilarHead(sample)||!TryLifts(sample,out var lift))return false;
            var change=lift-_neutral;
            bool left=change.x>=.015f,right=change.y>=.015f;
            if(!left&&!right)return false;
            _leftReady=left;_rightReady=right;_reference=change;return true;
        }
        internal FacePose Apply(FacePose fallback,SensingSample sample)
        {
            if(!ReferenceReady||!SimilarHead(sample)||!TryLifts(sample,out var lift))return fallback;
            var change=lift-_neutral;
            // A measured corner rise from neutral to the reference smile corresponds to [0,1].
            // Guard asymmetric references and normal small tracking noise.
            float Weight(float delta,float range)=>Mathf.Clamp01((delta-.003f)/Mathf.Max(.012f,range-.003f));
            return fallback.WithSmile(_leftReady?Weight(change.x,_reference.x):fallback.SmileLeft,
                _rightReady?Weight(change.y,_reference.y):fallback.SmileRight);
        }
        internal void ResetResponse(){_neutralReady=_leftReady=_rightReady=_hasNeutralHead=false;_neutral=_reference=default;}
    }
}
