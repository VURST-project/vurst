using System;
using System.Diagnostics;
using UnityEngine;

namespace Vurst
{
    // A bounded numeric timing window; no frame contents, identities or paths are recorded.
    internal sealed class FramePacingWindow
    {
        readonly float[] _frames=new float[720],_sorted=new float[720];
        int _count,_index,_scans,_collections;
        double _start,_scanMax,_settingsMax,_renderMax,_calibrationMax,_captureMax,_trackingMax;
        int _lastGC;
        public bool Diagnostics {get;set;}
        public float P95 {get;private set;}
        public float Worst {get;private set;}
        public static long Stamp()=>Stopwatch.GetTimestamp();
        public static double Elapsed(long start)=>(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
        public void Scan(double ms){_scans++;_scanMax=Math.Max(_scanMax,ms);}
        public void Settings(double ms)=>_settingsMax=Math.Max(_settingsMax,ms);
        public void Render(double ms)=>_renderMax=Math.Max(_renderMax,ms);
        public void Calibration(double ms)=>_calibrationMax=Math.Max(_calibrationMax,ms);
        public void Capture(double ms)=>_captureMax=Math.Max(_captureMax,ms);
        public void Tracking(double ms)=>_trackingMax=Math.Max(_trackingMax,ms);
        public void Tick(float dt,double now,int target)
        {
            if(_start==0){_start=now;_lastGC=GC.CollectionCount(0);}
            _frames[_index]=dt*1000;_index=(_index+1)%_frames.Length;if(_count<_frames.Length)_count++;
            if(now-_start<5||_count==0)return;
            Array.Copy(_frames,_sorted,_count);Array.Sort(_sorted,0,_count);
            P95=_sorted[Mathf.Clamp(Mathf.CeilToInt(_count*.95f)-1,0,_count-1)];
            Worst=_sorted[_count-1];
            _collections=GC.CollectionCount(0)-_lastGC;
            if(Diagnostics||_scanMax>1000.0/Mathf.Max(1,target)*1.5||Worst>100)
                UnityEngine.Debug.Log($"VURST_FRAME_PACING p95={P95:F1}ms worst={Worst:F1}ms scan={_scans}/{_scanMax:F1}ms settings={_settingsMax:F1}ms renderSubmit={_renderMax:F1}ms calibrationSubmit={_calibrationMax:F1}ms capturePreview={_captureMax:F1}ms tracking={_trackingMax:F1}ms gc0={_collections}");
            _start=now;_count=_index=_scans=0;_lastGC=GC.CollectionCount(0);
            _scanMax=_settingsMax=_renderMax=_calibrationMax=_captureMax=_trackingMax=0;
        }
    }
}
