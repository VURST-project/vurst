using System;
using System.Collections.Generic;
using System.Linq;
using UniVRM10;
using UnityEngine;

namespace Vurst
{
    // Local runtime morph retargeting. Mesh clones preserve every original blendshape index.
    internal sealed class SmileShapeRig : IDisposable
    {
        sealed class Binding
        {
            public SkinnedMeshRenderer Renderer;
            public Mesh Original,Clone;
            public int Left=-1,Right=-1,Combined=-1;
            public float LeftBase,RightBase,CombinedBase;
        }
        readonly Vrm10Instance _avatar;
        readonly List<Binding> _bindings=new();
        bool _owned;float _left,_right;
        public bool HasShapes=>_bindings.Count>0;
        public bool Split=>_bindings.Exists(b=>b.Left>=0&&b.Right>=0);
        public SmileShapeRig(Vrm10Instance avatar)=>_avatar=avatar;
        public string[] Options()=>_avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(r=>r.sharedMesh).SelectMany(r=>Enumerable.Range(0,r.sharedMesh.blendShapeCount).Select(r.sharedMesh.GetBlendShapeName))
            .Where(x=>!x.StartsWith("__VURST_",StringComparison.Ordinal)).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        static int Find(Mesh mesh,params string[] names)
        {
            for(int i=0;i<mesh.blendShapeCount;i++)foreach(string name in names)
                if(string.Equals(mesh.GetBlendShapeName(i),name,StringComparison.OrdinalIgnoreCase))return i;
            return -1;
        }
        public void Configure(string selected)
        {
            DisposeBindings();
            if(selected=="__none")return;
            foreach(var renderer in _avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh=renderer.sharedMesh;if(!mesh)continue;
                int left=-1,right=-1,combined=-1;
                if(string.IsNullOrEmpty(selected)){
                    left=Find(mesh,"mouthSmileLeft","Mouth_Smile_L","Fcl_MTH_Joy_L");
                    right=Find(mesh,"mouthSmileRight","Mouth_Smile_R","Fcl_MTH_Joy_R");
                    if(left<0&&right<0)combined=Find(mesh,"Fcl_MTH_Joy","mouthSmile","Mouth_Smile","Smile");
                }else combined=Find(mesh,selected);
                if(left<0&&right<0&&combined<0)continue;
                var b=new Binding{Renderer=renderer,Original=mesh,Left=left,Right=right,Combined=combined};
                if(combined>=0)
                {
                    Mesh clone=null;
                    try{
                        var axis=Vector3.left;
                        if(_avatar.TryGetBoneTransform(HumanBodyBones.LeftEye,out var l)&&l&&_avatar.TryGetBoneTransform(HumanBodyBones.RightEye,out var r)&&r)
                            axis=renderer.transform.InverseTransformDirection(l.position-r.position).normalized;
                        clone=UnityEngine.Object.Instantiate(mesh);
                        if(TrySplit(clone,combined,axis,out left,out right)){
                            renderer.sharedMesh=clone;b.Clone=clone;b.Left=left;b.Right=right;b.Combined=-1;clone=null;
                        }
                    }
                    catch(Exception){/* A non-readable/unsupported mesh uses the original combined shape. */}
                    finally{if(clone)UnityEngine.Object.Destroy(clone);}
                }
                b.LeftBase=b.Left>=0?renderer.GetBlendShapeWeight(b.Left):0;
                b.RightBase=b.Right>=0?renderer.GetBlendShapeWeight(b.Right):0;
                b.CombinedBase=b.Combined>=0?renderer.GetBlendShapeWeight(b.Combined):0;
                _bindings.Add(b);
            }
        }
        // Left/right weights sum to the exact original deltas. The mouth center blends smoothly.
        internal static bool TrySplit(Mesh mesh,int index,Vector3 leftAxis,out int leftIndex,out int rightIndex)
        {
            leftIndex=rightIndex=-1;
            if(!mesh||!mesh.isReadable||leftAxis.sqrMagnitude<.9f||index<0||index>=mesh.blendShapeCount)return false;
            int n=mesh.vertexCount,frames=mesh.GetBlendShapeFrameCount(index);
            if(n==0||frames==0)return false;
            var vertices=mesh.vertices;var dv=new Vector3[n];var dn=new Vector3[n];var dt=new Vector3[n];
            mesh.GetBlendShapeFrameVertices(index,frames-1,dv,dn,dt);
            float max=0,minX=float.MaxValue,maxX=float.MinValue;
            for(int i=0;i<n;i++)max=Mathf.Max(max,dv[i].sqrMagnitude);
            if(max<1e-12f)return false;
            for(int i=0;i<n;i++)if(dv[i].sqrMagnitude>max*.0004f){
                float x=Vector3.Dot(vertices[i],leftAxis);minX=Mathf.Min(minX,x);maxX=Mathf.Max(maxX,x);
            }
            if(maxX-minX<.0001f)return false;
            var ld=new Vector3[n];var ln=new Vector3[n];var lt=new Vector3[n];
            var rd=new Vector3[n];var rn=new Vector3[n];var rt=new Vector3[n];
            float center=(minX+maxX)*.5f,soft=(maxX-minX)*.2f;
            for(int i=0;i<n;i++){
                float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(center-soft,center+soft,Vector3.Dot(vertices[i],leftAxis)));
                ld[i]=dv[i]*weight;ln[i]=dn[i]*weight;lt[i]=dt[i]*weight;
                rd[i]=dv[i]-ld[i];rn[i]=dn[i]-ln[i];rt[i]=dt[i]-lt[i];
            }
            leftIndex=mesh.blendShapeCount;mesh.AddBlendShapeFrame("__VURST_Smile_Left",100,ld,ln,lt);
            rightIndex=mesh.blendShapeCount;mesh.AddBlendShapeFrame("__VURST_Smile_Right",100,rd,rn,rt);
            return true;
        }
        // Inspect the configured mouth morph once, not every frame. Apply bind-pose skin
        // matrices to identify moving lip-region vertices on the actual loaded avatar.
        internal bool TryEstimateCorner(Transform head,Vector3 eyeCenter,Vector3 lateral,Vector3 up,
            float gap,bool left,out Vector3 point,out Vector3 offset)
        {
            point=offset=default;float best=float.NegativeInfinity;
            if(!head||gap<.001f)return false;
            foreach(var b in _bindings)
            {
                var renderer=b.Renderer;var mesh=renderer?renderer.sharedMesh:null;
                int index=left?b.Left:b.Right;if(index<0)index=b.Combined;
                if(!mesh||!mesh.isReadable||index<0||mesh.GetBlendShapeFrameCount(index)==0)continue;
                try
                {
                    var vertices=mesh.vertices;int n=vertices.Length;
                    var dv=new Vector3[n];var dn=new Vector3[n];var dt=new Vector3[n];
                    int frame=mesh.GetBlendShapeFrameCount(index)-1;
                    mesh.GetBlendShapeFrameVertices(index,frame,dv,dn,dt);
                    float frameWeight=mesh.GetBlendShapeFrameWeight(index,frame);
                    if(Mathf.Abs(frameWeight)<.001f)continue;
                    float factor=100/frameWeight;
                    var weights=mesh.boneWeights;var bones=renderer.bones;var binds=mesh.bindposes;
                    var transforms=new Matrix4x4[Mathf.Min(bones.Length,binds.Length)];
                    for(int i=0;i<transforms.Length;i++)transforms[i]=bones[i]?bones[i].localToWorldMatrix*binds[i]:renderer.localToWorldMatrix;
                    Vector3 Skin(int i,Vector3 vertex,bool direction)
                    {
                        if(weights.Length!=n)return direction?renderer.transform.TransformVector(vertex):renderer.transform.TransformPoint(vertex);
                        var w=weights[i];Vector3 sum=Vector3.zero;float total=0;
                        void Add(int bone,float weight){
                            if(weight<=0||bone<0||bone>=transforms.Length)return;
                            sum+=(direction?transforms[bone].MultiplyVector(vertex):transforms[bone].MultiplyPoint3x4(vertex))*weight;total+=weight;
                        }
                        Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
                        return total>.001f?sum/total:direction?renderer.transform.TransformVector(vertex):renderer.transform.TransformPoint(vertex);
                    }
                    for(int i=0;i<n;i++){
                        if(dv[i].sqrMagnitude<1e-12f)continue;
                        var pos=Skin(i,vertices[i],false);var delta=Skin(i,dv[i]*factor,true);
                        var relative=pos-eyeCenter;
                        float side=Vector3.Dot(relative,lateral)*(left?1:-1)/gap;
                        float below=-Vector3.Dot(relative,up)/gap;
                        float rise=Vector3.Dot(delta,up)/gap;
                        // Reject cheek/eye/nose movement; this is an estimated mouth corner,
                        // not a full semantic vertex correspondence.
                        // Stylised VRM proportions vary. A mouth-only morph can widen a corner
                        // without predominantly lifting it; use movement magnitude and broad lip-region bounds.
                        float movement=delta.magnitude/gap;
                        if(side<.08f||side>1.3f||below<.18f||below>2.2f||movement<.001f||
                            (relative-lateral*Vector3.Dot(relative,lateral)-up*Vector3.Dot(relative,up)).magnitude>gap*2f)continue;
                        float score=side+.35f*Mathf.Max(0,rise)+.15f*movement-.22f*Mathf.Abs(.85f-below);
                        if(score<=best)continue;
                        best=score;point=head.InverseTransformPoint(pos);offset=head.InverseTransformVector(delta);
                    }
                }
                catch(Exception){/* Unsupported/unreadable skin: preserve geometric fallback. */}
            }
            return !float.IsNegativeInfinity(best);
        }

        public void Set(float left,float right){_left=Mathf.Clamp01(left);_right=Mathf.Clamp01(right);}
        public void Apply()
        {
            bool active=_left>.0001f||_right>.0001f;
            if(!active&&!_owned)return;
            foreach(var b in _bindings)if(b.Renderer){
                if(b.Left>=0)b.Renderer.SetBlendShapeWeight(b.Left,active?_left*100:b.LeftBase);
                if(b.Right>=0)b.Renderer.SetBlendShapeWeight(b.Right,active?_right*100:b.RightBase);
                if(b.Combined>=0)b.Renderer.SetBlendShapeWeight(b.Combined,active?(_left+_right)*50:b.CombinedBase);
            }
            _owned=active;
        }
        void DisposeBindings()
        {
            Set(0,0);Apply();
            foreach(var b in _bindings)if(b.Clone){
                if(b.Renderer)b.Renderer.sharedMesh=b.Original;
                UnityEngine.Object.Destroy(b.Clone);
            }
            _bindings.Clear();_owned=false;
        }
        public void Dispose()=>DisposeBindings();
    }
}
