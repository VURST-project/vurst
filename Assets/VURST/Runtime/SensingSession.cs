using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Optional, in-process provider. Does not start a camera; only explicit frames are consumed.</summary>
    public static class SensingProvider
    {
        const string BodyProviderType = "Vurst.Sensing.MediaPipeBodySensingService, Vurst.Sensing";
        const string ProviderType = "Vurst.Sensing.MediaPipeSensingService, Vurst.Sensing";
        public static bool IsAvailable(string models) => Type.GetType(ProviderType) != null &&
            File.Exists(Path.Combine(models, "face_landmarker.task")) &&
            File.Exists(Path.Combine(models, "hand_landmarker.task"));
        public static bool BodyAvailable(string models)=>Type.GetType(BodyProviderType)!=null&&File.Exists(Path.Combine(models,"pose_landmarker_lite.task"));
        public static ISensingService CreateBody(string models,int maxInputEdge=0)
        {
            var type=Type.GetType(BodyProviderType)??throw new InvalidOperationException("Install the body provider.");
            return (ISensingService)Activator.CreateInstance(type,Path.Combine(models,"pose_landmarker_lite.task"),maxInputEdge);
        }
        public static ISensingService Create(string models,int maxInputEdge=0,bool body=false)
        {
            var type = Type.GetType(ProviderType) ?? throw new InvalidOperationException("Install the optional Sensing package.");
            return (ISensingService)Activator.CreateInstance(type,
                Path.Combine(models,"face_landmarker.task"),Path.Combine(models,"hand_landmarker.task"),null,maxInputEdge,body?Path.Combine(models,"pose_landmarker_lite.task"):null);
        }
    }

    public sealed class SensingSample
    {
        public SensingFrame Frame { get; }
        public float AspectRatio { get; }
        public double InferenceMilliseconds { get; }
        public long ResultIndex { get; }
        public CameraFrame Source { get; } // Immutable cropped input, retained only with the latest result.
        public static SensingSample ForPreview(SensingSample face,SensingSample body)
        {
            // Never combine observations from different images, even if both are fresh.
            if(face==null)return body;
            if(body==null||!ReferenceEquals(face.Source,body.Source)||face.Source==null||
                face.Frame.Sequence!=body.Frame.Sequence||face.Frame.TimestampSeconds!=body.Frame.TimestampSeconds)return face;
            var f=face.Frame;
            return new SensingSample(new SensingFrame(f.Sequence,f.TimestampSeconds,f.FaceLandmarks,f.Expressions,
                f.Hands,f.HeadRotation,f.LeftEyeGaze,f.RightEyeGaze,body.Frame.Body),face.AspectRatio,
                Math.Max(face.InferenceMilliseconds,body.InferenceMilliseconds),face.ResultIndex,face.Source);
        }
        public static SensingSample Fresh(SensingSample sample,double now,double invalidBefore)
            =>sample!=null&&sample.Frame.TimestampSeconds>=invalidBefore&&now-sample.Frame.TimestampSeconds<=.75?sample:null;
        public SensingSample(SensingFrame frame,float aspectRatio,double inferenceMilliseconds=0,long resultIndex=0,CameraFrame source=null)
        { Frame=frame ?? throw new ArgumentNullException(nameof(frame)); AspectRatio=aspectRatio;InferenceMilliseconds=inferenceMilliseconds;ResultIndex=resultIndex;Source=source; }
    }

    /// <summary>One independent worker, one latest-frame mailbox, one latest result; no unbounded queues.
    /// The native provider's entire lifecycle is on the worker. Stop immediately invalidates results.</summary>
    public sealed class SensingSession : IDisposable
    {
        readonly object _gate = new object();
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        readonly Func<ISensingService> _create;
        Task _worker;
        bool _active, _disposed, _workerFinished=true;
        string _status = "Tracking off";
        CameraFrame _pending;
        SensingSample _latest;
        long _lastSubmitted = -1, _resultIndex;
        public SensingSession(Func<ISensingService> create) { _create=create ?? throw new ArgumentNullException(nameof(create)); }
        public bool Active { get { lock(_gate) return _active; } }
        /// <summary>True until the stopped worker has completed native provider disposal.</summary>
        public bool IsStopping { get { lock(_gate) return !_active&&(!_workerFinished||(_worker!=null&&!_worker.IsCompleted)); } }
        public string Status { get { lock(_gate) return _status; } }
        public SensingSample Latest { get { lock(_gate) return _latest; } }
        public bool TryStart()
        {
            lock(_gate)
            {
                if(_disposed)throw new ObjectDisposedException(nameof(SensingSession));
                if(_active)return true;
                if(_worker!=null && !_worker.IsCompleted)return false;
                _active=true;_pending=null;_latest=null;_lastSubmitted=-1;_resultIndex=0;_status="Loading local tracking models...";
                _workerFinished=false;
                try{_worker=Task.Run(Run);return true;}
                catch{_workerFinished=true;_active=false;_status="Tracking off";throw;}
            }
        }
        public void Submit(CameraFrame frame)
        {
            lock(_gate)
            {
                if(!_active||frame==null||frame.Sequence<=_lastSubmitted)return;
                _lastSubmitted=frame.Sequence;_pending=frame;_wake.Set();
            }
        }
        void Run()
        {
            try
            {
                // A stop may have arrived while the worker was waiting to be scheduled.
                lock(_gate)if(!_active)return;
                using var service=_create();
                lock(_gate)if(!_active)return;
                if(!service.TryStart()) throw new InvalidOperationException("Tracking models unavailable.");
                lock(_gate) { if(_active)_status="Waiting for local frames"; }
                while(true)
                {
                    _wake.WaitOne();
                    CameraFrame input;
                    lock(_gate)
                    {
                        if(!_active)break;
                        input=_pending;_pending=null;
                    }
                    if(input==null)continue;
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    if(!service.TryProcess(input,out var frame)||frame==null||frame.Sequence!=input.Sequence||frame.TimestampSeconds!=input.TimestampSeconds)continue;
                    double inferenceMs=timer.Elapsed.TotalMilliseconds;
                    float aspect=(input.RotationDegrees==90||input.RotationDegrees==270)
                        ? (float)input.Height/input.Width : (float)input.Width/input.Height;
                    lock(_gate)
                    {
                        if(!_active)break;
                        _latest=new SensingSample(frame,aspect,inferenceMs,++_resultIndex,input);
                        _status=service.Descriptor.Capability=="sensing.body"?$"Pose: {(frame.HasBody ? "yes" : "no")}":$"Face: {(frame.HasFace ? "yes" : "no")} / Hands: {frame.Hands.Count}";
                    }
                }
            }
            catch(Exception error)
            {
                lock(_gate) { if(_active)_status="Tracking failed: "+error.GetBaseException().Message; _active=false;_pending=null;_latest=null; }
            }
            finally
            {
                lock(_gate)
                {
                    _pending=null;_latest=null;_workerFinished=true;
                    if(_disposed)_wake.Dispose();
                }
            }
        }
        public void Stop()
        {
            lock(_gate)
            {
                if(_disposed)return;
                _active=false;_pending=null;_latest=null;_status="Tracking off";_wake.Set();
            }
        }
        public void Dispose()
        {
            lock(_gate)
            {
                if(_disposed)return;
                _disposed=true;_active=false;_pending=null;_latest=null;_status="Tracking off";
                if(_workerFinished)_wake.Dispose();else _wake.Set();
            }
            // No main-thread join: callers can poll IsStopping before exiting. The worker
            // owns the provider and closes it before disposing the wait handle.
        }
    }
}
