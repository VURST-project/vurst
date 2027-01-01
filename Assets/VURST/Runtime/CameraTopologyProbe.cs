using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vurst.Camera;
using Vurst.PluginSdk;

namespace Vurst
{
    // Only Media Foundation metadata is probed on a worker. Unity WebCamTexture
    // enumeration and the preferred driver's route table remain on the main thread.
    internal sealed class CameraTopologyProbe
    {
        readonly Func<IReadOnlyList<CameraDevice>> _scan;
        Task<IReadOnlyList<CameraDevice>> _pending;
        CameraDevice[] _known=Array.Empty<CameraDevice>();
        int _revision,_pendingRevision;
        public CameraTopologyProbe(Func<IReadOnlyList<CameraDevice>> scan=null)=>_scan=scan??ScanNative;
        static IReadOnlyList<CameraDevice> ScanNative()
        {
            using var driver=new WindowsMediaFoundationCameraDriver(640,480,30,()=>0);
            return driver.ListDevices();
        }
        static CameraDevice[] Ordered(IEnumerable<CameraDevice> list)=>list.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        public void Seed(IReadOnlyList<CameraDevice> routed)
        {
            _known=Ordered(routed.Where(x=>x.Id.StartsWith("mf:",StringComparison.Ordinal))
                .Select(x=>new CameraDevice(x.Id.Substring(3),x.DisplayName)));
            _revision++;
        }
        public bool Pending=>_pending!=null;
        public bool HasNativeDevices=>_known.Length>0;
        public void Schedule()
        {
            if(_pending!=null)return;
            _pendingRevision=_revision;
            // The task never touches Unity APIs or camera frame data.
            _pending=Task.Run(_scan);
        }
        public bool Poll()
        {
            if(_pending==null||!_pending.IsCompleted)return false;
            var completed=_pending;_pending=null;
            if(completed.IsFaulted){_ = completed.Exception;return false;}
            if(completed.IsCanceled||_pendingRevision!=_revision)return false;
            var next=Ordered(completed.Result);
            return !CameraDeviceSelection.SameList(_known,next);
        }
    }
}
