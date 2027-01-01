using System;
using System.Collections.Generic;
using Vurst.Camera;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Host owns the latest frame only; future sensing consumes it locally.</summary>
    public sealed class CameraSession : IDisposable
    {
        readonly ICameraService _service;
        public CameraFrame LatestFrame { get; private set; }
        public bool Active => _service.IsRunning;
        public CameraIntrinsics? Intrinsics=>(_service as CameraService)?.Intrinsics;
        public string ProviderName=>(_service as CameraService)?.CameraProviderName;
        public string ProviderStatus=>(_service as CameraService)?.CameraStatus;
        public IReadOnlyList<CameraControlInfo> Controls=>(_service as ICameraControlProvider)?.Controls??Array.Empty<CameraControlInfo>();
        public string ControlStatus=>(_service as ICameraControlProvider)?.ControlStatus??"";
        public bool TrySetControl(CameraControlKind kind,int value,CameraControlMode mode)=>Active&&(_service as ICameraControlProvider)?.TrySetControl(kind,value,mode)==true;
        public bool IsStopping=>(_service as CameraService)?.IsStopping??false;

        public CameraSession(int width,int height,int fps):this(new CameraService(new PreferredCameraDriver(width,height,fps))) {}
        public CameraSession(ICameraService service = null)
        {
            _service = service ?? new CameraService(new PreferredCameraDriver());
        }
        public IReadOnlyList<CameraDevice> ListDevices() => _service.ListDevices();
        public bool TryStart(string deviceId)
        {
            if (Active) return true;
            if(IsStopping)return false;
            LatestFrame = null;
            _service.SelectDevice(deviceId);
            return _service.TryStart();
        }
        public void Tick()
        {
            if (_service.TryReadFrame(out var frame)) LatestFrame = frame;
        }
        public void Stop() { try { _service.Stop(); } finally { LatestFrame = null; } }
        public void Dispose() { try { _service.Dispose(); } finally { LatestFrame = null; } }
    }
}
