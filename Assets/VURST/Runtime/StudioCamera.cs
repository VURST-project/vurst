using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Vurst
{
    [DefaultExecutionOrder(10000)]
    public sealed class StudioCamera : MonoBehaviour
    {
        [SerializeField] UnityEngine.Camera _camera;
        public float Yaw { get; set; } = 180f;
        public float Pitch { get; set; } = 0f;
        public float Distance { get; set; } = 3.35f;
        public float Height { get; set; } = .92f;
        public UnityEngine.Camera Camera => _camera;
        public float Roll { get; set; }
        public float Fov { get; set; }=32;
        public bool Orthographic {get;set;}
        public float FocusX {get;set;}
        public float FocusZ {get;set;}
        public Vector3 Focus => new Vector3(FocusX,Height,FocusZ);
        public Quaternion Rotation => Quaternion.Euler(Pitch,Yaw,Roll);
        public Vector3 Position => Focus+Rotation*Vector3.back*Distance;
        public void ResetPose(){Yaw=180;Pitch=0;Roll=0;Distance=3.35f;Height=.92f;FocusX=0;FocusZ=0;Fov=32;Orthographic=false;}
        public void SetPosition(Vector3 value){if(!float.IsFinite(value.x)||!float.IsFinite(value.y)||!float.IsFinite(value.z))return;var focus=value-Rotation*Vector3.back*Distance;FocusX=focus.x;Height=focus.y;FocusZ=focus.z;}
        public void Orbit(Vector2 delta)=>OrbitAround(delta,Focus);
        internal void OrbitAround(Vector2 delta,Vector3 anchor)
            =>SetOrbitAngles(Mathf.Clamp(Pitch-delta.y*.35f,-89,89),Mathf.Repeat(Yaw+delta.x*.35f+180,360)-180,Roll,anchor);
        internal void SetOrbitAngles(float pitch,float yaw,float roll,Vector3 anchor)
        {
            var before=Rotation;var focus=Focus;
            Pitch=pitch;Yaw=yaw;Roll=roll;
            var next=SceneOrbit.RotateFocus(focus,anchor,before,Rotation);
            FocusX=next.x;Height=next.y;FocusZ=next.z;
        }
        public void Pan(Vector2 delta){var d=Rotation*new Vector3(-delta.x,delta.y,0)*Distance*.0018f;FocusX+=d.x;FocusZ+=d.z;Height+=d.y;}
        public void Pan(Vector2 delta,float height)
        {
            float meters=2*Distance*Mathf.Tan(Fov*.5f*Mathf.Deg2Rad)/Mathf.Max(1,height);
            Translate(Rotation*new Vector3(-delta.x,delta.y,0)*meters);
        }
        public void Zoom(float value){Distance=Mathf.Clamp(Distance*Mathf.Exp(value),.45f,12f);}
        public void Translate(Vector3 delta)=>SetPosition(Position+delta);
        public void Frame(Bounds bounds,float aspect)
        {
            FocusX=bounds.center.x;Height=bounds.center.y;FocusZ=bounds.center.z;
            Distance=Mathf.Clamp(SceneOrbit.FrameDistance(bounds.extents.magnitude,Fov,aspect),.45f,12f);
        }

        public void SetOutputResolution(int width,int height)
        {
            var target=_camera.targetTexture;
            if(!target||width<=0||height<=0)return;
            if(target.width==width&&target.height==height)return;
            if(RenderTexture.active==target)RenderTexture.active=null;
            target.Release();target.width=width;target.height=height;target.Create();
        }
        public void SetBackground(bool transparent, Color color)
        {
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = transparent ? Color.clear : new Color(color.r, color.g, color.b, 1);
        }
        UniversalRenderPipeline.SingleCameraRequest _request;
        internal FramePacingWindow Pacing {get;set;}
        void Awake()
        {
            _camera.enabled = false; // Render the capture independently from the window/display camera.
            _request = new UniversalRenderPipeline.SingleCameraRequest { destination = _camera.targetTexture };
            if (_camera.targetTexture && !_camera.targetTexture.IsCreated())
                _camera.targetTexture.Create();
        }
        void LateUpdate()
        {
            _camera.fieldOfView=Fov;_camera.orthographic=Orthographic;
            if(Orthographic)_camera.orthographicSize=Distance*Mathf.Tan(Fov*.5f*Mathf.Deg2Rad);
            _camera.transform.SetPositionAndRotation(Position,Rotation);
            var start=FramePacingWindow.Stamp();
            if (RenderPipeline.SupportsRenderRequest(_camera, _request))
                RenderPipeline.SubmitRenderRequest(_camera, _request);
            Pacing?.Render(FramePacingWindow.Elapsed(start));
        }
    }
}
