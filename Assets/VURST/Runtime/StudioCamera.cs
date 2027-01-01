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
        public void SetOutputResolution(int width,int height)
        {
            var target=_camera.targetTexture;
            if(!target||width<=0||height<=0)return;
            if(target.width==width&&target.height==height)return;
            target.Release();target.width=width;target.height=height;target.Create();
        }
        public void SetBackground(bool transparent, Color color)
        {
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = transparent ? Color.clear : new Color(color.r, color.g, color.b, 1);
        }
        UniversalRenderPipeline.SingleCameraRequest _request;
        void Awake()
        {
            _camera.enabled = false; // Render the capture independently from the window/display camera.
            _request = new UniversalRenderPipeline.SingleCameraRequest { destination = _camera.targetTexture };
            if (_camera.targetTexture && !_camera.targetTexture.IsCreated())
                _camera.targetTexture.Create();
        }
        void LateUpdate()
        {
            var focus = Vector3.up * Height;
            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            _camera.transform.SetPositionAndRotation(focus + rotation * Vector3.back * Distance, rotation);
            if (RenderPipeline.SupportsRenderRequest(_camera, _request))
                RenderPipeline.SubmitRenderRequest(_camera, _request);
        }
    }
}
