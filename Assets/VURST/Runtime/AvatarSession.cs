using System;
using System.IO;
using System.Threading.Tasks;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Vurst
{
    public sealed class AvatarSession : MonoBehaviour
    {
        public Vrm10Instance Avatar { get; private set; }
        public bool IsLoading { get; private set; }
        bool _disposed;
        Transform _trackedHead;
        HandRig _handRig;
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
                Avatar = candidate;
                _trackedHead = null;
                _handRig = null;
                _lookAtOwned=false;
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
            if(weights.ContainsKey(ExpressionKey.Happy)){
                // Standard VRM Happy is a whole-face expression, not a dedicated mouth-corner morph.
                set(ExpressionKey.Happy,Mathf.Clamp01((pose.SmileLeft+pose.SmileRight)*.5f)*.65f);
                return true;
            }
            return false;
        }
        internal string SmileBinding
        {
            get {
                if(!Avatar)return "VRM未読込";
                var weights=Avatar.Runtime.Expression.GetWeights();
                if(weights.ContainsKey(SmileLeftKey)||weights.ContainsKey(SmileRightKey))return "口角";
                return weights.ContainsKey(ExpressionKey.Happy)?"Happy":"非対応";
            }
        }

        public void ApplyFace(FacePose pose, bool microphoneOwnsMouth)
        {
            if (!Avatar) return;
            var expression = Avatar.Runtime.Expression;
            if (!microphoneOwnsMouth) SetMouth(pose.Jaw);
            var weights=expression.GetWeights();
            ApplySmile(weights,pose,(key,value)=>expression.SetWeight(key,value));
            if(weights.ContainsKey(ExpressionKey.BlinkLeft)&&weights.ContainsKey(ExpressionKey.BlinkRight))
            {
                expression.SetWeight(ExpressionKey.BlinkLeft,pose.BlinkLeft);
                expression.SetWeight(ExpressionKey.BlinkRight,pose.BlinkRight);
            }
            else expression.SetWeight(ExpressionKey.Blink,Mathf.Max(pose.BlinkLeft,pose.BlinkRight));
            // Prefer normalized runtime control bones, otherwise the imported humanoid bone.
            if (!_trackedHead)
            {
                _trackedHead = Avatar.Runtime.ControlRig?.GetBoneTransform(HumanBodyBones.Head);
                if (!_trackedHead) Avatar.TryGetBoneTransform(HumanBodyBones.Head, out _trackedHead);
                if (_trackedHead) _neutralHead=_trackedHead.localRotation;
            }
            if (_trackedHead) _trackedHead.localRotation=_neutralHead*pose.Rotation;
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

        public void ApplyHands(SensingSample sample,float deltaTime=0)
        {
            if(!Avatar)return;
            if(_handRig==null)
            {
                if(sample==null)return;
                _handRig=new HandRig(Avatar);
            }
            _handRig.Apply(sample,deltaTime);
        }

        void OnDestroy() { _disposed = true; }
    }
}
