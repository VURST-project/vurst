using System;
using System.IO;
using System.Threading.Tasks;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Vurst
{
    [DefaultExecutionOrder(12000)]
    public sealed class AvatarSession : MonoBehaviour
    {
        public Vrm10Instance Avatar { get; private set; }
        public bool IsLoading { get; private set; }
        bool _disposed;
        Transform _trackedHead;
        HandRig _handRig;
        BodyRig _bodyRig;
        Quaternion _headRootNeutral;
        bool _faceHeadTakingOver;
        SmileShapeRig _smileRig;
        string _smileShape="";
        bool _lookAtOwned;
        VRM10ObjectLookAt.LookAtTargetTypes _previousLookAtType;
        LookAtInput _previousLookAtInput;
        Quaternion _neutralHead;

        public async Task LoadAsync(string path)
        {
            if (IsLoading) throw new InvalidOperationException("Loading already in progress.");
            if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".vrm", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an existing .vrm file.");
            IsLoading = true;
            Vrm10Instance candidate = null;
            try
            {
                candidate = await Vrm10.LoadPathAsync(path, canLoadVrm0X: true, showMeshes: false,
                    materialGenerator: new UrpVrm10MaterialDescriptorGenerator());
                if (!candidate) throw new InvalidDataException("VRM import returned no avatar.");
                if (_disposed) return;
                candidate.transform.SetParent(transform, false);
                var gltf = candidate.GetComponent<RuntimeGltfInstance>();
                gltf.ShowMeshes();
                gltf.EnableUpdateWhenOffscreen();
                var old = Avatar;
                _smileRig?.Dispose();_smileRig=null;
                Avatar = candidate;
                _trackedHead = null;
                _handRig = null;_bodyRig=null;_faceHeadTakingOver=false;
                _lookAtOwned=false;
                _smileRig=new SmileShapeRig(Avatar);_smileRig.Configure("");_smileShape="";
                candidate = null;
                if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            }
            finally
            {
                if (candidate) Destroy(candidate.gameObject);
                IsLoading = false;
            }
        }

        public void SetMouth(float value)
        {
            if (Avatar) Avatar.Runtime.Expression.SetWeight(ExpressionKey.Aa, Mathf.Clamp01(value));
        }

        static readonly ExpressionKey SmileLeftKey=ExpressionKey.CreateCustom("mouthSmileLeft");
        static readonly ExpressionKey SmileRightKey=ExpressionKey.CreateCustom("mouthSmileRight");
        internal static bool ApplySmile(System.Collections.Generic.IDictionary<ExpressionKey,float> weights,
            FacePose pose,Action<ExpressionKey,float> set)
        {
            bool left=weights.ContainsKey(SmileLeftKey),right=weights.ContainsKey(SmileRightKey);
            if(left||right){
                if(left)set(SmileLeftKey,pose.SmileLeft);
                if(right)set(SmileRightKey,pose.SmileRight);
                return true;
            }
            return false;
        }
        internal bool TryFaceAnchors(out Transform head,out Vector3[] points,out Vector3[] deltas,out bool morph)
        {
            head=null;points=deltas=null;morph=false;
            if(!Avatar||!Avatar.TryGetBoneTransform(HumanBodyBones.Head,out head)||!head||
                !Avatar.TryGetBoneTransform(HumanBodyBones.LeftEye,out var left)||!left||
                !Avatar.TryGetBoneTransform(HumanBodyBones.RightEye,out var right)||!right)return false;
            Vector3 center=(left.position+right.position)*.5f,eyeLine=left.position-right.position;
            float gap=eyeLine.magnitude;if(gap<.001f||gap>1)return false;
            var lateral=eyeLine/gap;var up=Vector3.ProjectOnPlane(Avatar.transform.up,lateral).normalized;
            if(up.sqrMagnitude<.9f)return false;
            points=new Vector3[FaceCorrespondence.Count];deltas=new Vector3[FaceCorrespondence.Count];
            points[FaceCorrespondence.LeftEye]=head.InverseTransformPoint(left.position);
            points[FaceCorrespondence.RightEye]=head.InverseTransformPoint(right.position);
            points[FaceCorrespondence.LeftMouth]=head.InverseTransformPoint(center+gap*(lateral*.36f-up*.68f));
            points[FaceCorrespondence.RightMouth]=head.InverseTransformPoint(center+gap*(-lateral*.36f-up*.68f));
            bool l=false,r=false;
            if(_smileRig!=null){
                l=_smileRig.TryEstimateCorner(head,center,lateral,up,gap,true,out var lp,out var ld);
                r=_smileRig.TryEstimateCorner(head,center,lateral,up,gap,false,out var rp,out var rd);
                if(l){points[FaceCorrespondence.LeftMouth]=lp;deltas[FaceCorrespondence.LeftMouth]=ld;}
                if(r){points[FaceCorrespondence.RightMouth]=rp;deltas[FaceCorrespondence.RightMouth]=rd;}
            }
            morph=l&&r;
            return AvatarFaceProfile.Valid(points);
        }

        internal string[] SmileShapeOptions=>_smileRig?.Options()??Array.Empty<string>();
        internal void SetSmileShape(string selected)
        {
            selected??="";
            if(selected==_smileShape)return;
            if(Avatar){var expression=Avatar.Runtime.Expression;ApplySmile(expression.GetWeights(),default,(k,v)=>expression.SetWeight(k,v));}
            _smileShape=selected;_smileRig?.Configure(selected);
        }
        internal string SmileBinding
        {
            get {
                if(!Avatar)return "VRM未読込";
                if(_smileShape=="__none")return "なし";
                if(_smileRig?.HasShapes??false)return _smileRig.Split?"左右シェイプ":"共通シェイプ";
                var weights=Avatar.Runtime.Expression.GetWeights();
                return weights.ContainsKey(SmileLeftKey)||weights.ContainsKey(SmileRightKey)?"口角表情":"非対応";
            }
        }
        void LateUpdate()=>_smileRig?.Apply();

        void BindHead()
        {
            if(_trackedHead||!Avatar)return;
            _trackedHead=Avatar.Runtime.ControlRig?.GetBoneTransform(HumanBodyBones.Head);
            if(!_trackedHead)Avatar.TryGetBoneTransform(HumanBodyBones.Head,out _trackedHead);
            if(_trackedHead){_neutralHead=_trackedHead.localRotation;_headRootNeutral=Quaternion.Inverse(Avatar.transform.rotation)*_trackedHead.rotation;}
        }
        internal bool BodyHeadActive=>_bodyRig?.OwnsHead??false;
        internal bool BodyNeckTracked=>_bodyRig?.NeckTracked??false;
        internal Vector3 BodyHeadAngles=>_bodyRig?.HeadAngles??Vector3.zero;
        internal void ResetBodyHeadReference()=>_bodyRig?.ResetHeadReference();
        public void ApplyBody(SensingSample sample,CameraCalibration calibration,float deltaTime,float smoothing,BodyTrackingMode mode=BodyTrackingMode.Full,bool headNeck=true,float stability=.7f,TrackingTuning tuning=null)
        {
            if(!Avatar)return;BindHead();
            if(_bodyRig==null){if(mode==BodyTrackingMode.Off)return;_bodyRig=new BodyRig(Avatar);}
            _bodyRig.Apply(sample,calibration,deltaTime,smoothing,mode,headNeck,stability,tuning);
        }
        public void ApplyFace(FacePose pose, bool microphoneOwnsMouth,bool compensateBody=false,float headResponse=12)
        {
            if (!Avatar) return;
            var expression = Avatar.Runtime.Expression;
            if (!microphoneOwnsMouth) SetMouth(pose.Jaw);
            var weights=expression.GetWeights();
            if(_smileRig?.HasShapes??false)_smileRig.Set(pose.SmileLeft,pose.SmileRight);
            else if(_smileShape!="__none")ApplySmile(weights,pose,(key,value)=>expression.SetWeight(key,value));
            if(weights.ContainsKey(ExpressionKey.BlinkLeft)&&weights.ContainsKey(ExpressionKey.BlinkRight))
            {
                expression.SetWeight(ExpressionKey.BlinkLeft,pose.BlinkLeft);
                expression.SetWeight(ExpressionKey.BlinkRight,pose.BlinkRight);
            }
            else expression.SetWeight(ExpressionKey.Blink,Mathf.Max(pose.BlinkLeft,pose.BlinkRight));
            BindHead();
            if(_trackedHead){
                if(BodyHeadActive)_faceHeadTakingOver=true;
                else{
                    Quaternion goal=compensateBody&&_trackedHead.parent?
                        Quaternion.Inverse(_trackedHead.parent.rotation)*Avatar.transform.rotation*_headRootNeutral*pose.Rotation:
                        _neutralHead*pose.Rotation;
                    if(_faceHeadTakingOver){
                        _trackedHead.localRotation=Quaternion.Slerp(_trackedHead.localRotation,goal,1-Mathf.Exp(-headResponse*Time.unscaledDeltaTime));
                        if(Quaternion.Angle(_trackedHead.localRotation,goal)<.2f)_faceHeadTakingOver=false;
                    }
                    else _trackedHead.localRotation=goal;
                }
            }
            var look=Avatar.Runtime.LookAt;
            if(pose.HasGaze)
            {
                if(!_lookAtOwned){_previousLookAtType=Avatar.LookAtTargetType;_previousLookAtInput=look.LookAtInput;_lookAtOwned=true;}
                Avatar.LookAtTargetType=VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
                look.SetYawPitchManually(pose.GazeDegrees.x,pose.GazeDegrees.y);
            }
            else if(_lookAtOwned)
            {
                look.SetYawPitchManually(0,0);
                Avatar.LookAtTargetType=_previousLookAtType;look.LookAtInput=_previousLookAtInput;_lookAtOwned=false;
            }
        }

        public void ApplyHands(SensingSample sample,float deltaTime=0,float response=25,float stability=0)
        {
            if(!Avatar)return;
            if(_handRig==null)
            {
                if(sample==null)return;
                _handRig=new HandRig(Avatar);
            }
            _handRig.Apply(sample,deltaTime,response,stability);
        }

        void OnDestroy() { _disposed = true;_smileRig?.Dispose(); }
    }
}
