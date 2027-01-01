using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    // Timestamp-aware adaptive filtering of metric, hip-centred landmarks. No pose data is retained after tracking stops.
    internal sealed class BodyLandmarkStabilizer
    {
        sealed class PointState
        {
            internal Vector3 Value,Raw,Velocity;
            internal bool Valid,Initialized;
            internal double Time;
        }
        readonly PointState[] _points=new PointState[SensedBody.LandmarkCount];
        SensingSample _last;
        float _strength=-1;
        double _timestamp;
        public BodyLandmarkStabilizer(){for(int i=0;i<_points.Length;i++)_points[i]=new PointState();}
        internal void Clear(){_last=null;_strength=-1;_timestamp=0;foreach(var p in _points){p.Valid=false;p.Initialized=false;}}
        internal void Update(SensingSample sample,float strength)
        {
            strength=Mathf.Clamp01(strength);
            if(ReferenceEquals(_last,sample)&&Mathf.Abs(strength-_strength)<.001f)return;
            if(sample?.Frame.Body==null){_last=sample;foreach(var p in _points)p.Valid=false;return;}
            var time=sample.Frame.TimestampSeconds;
            bool reset=_strength<0||Mathf.Abs(strength-_strength)>.001f||
                time<=_timestamp||time-_timestamp>.5;
            _last=sample;_strength=strength;_timestamp=time;
            for(int i=0;i<_points.Length;i++)
            {
                var p=_points[i];var s=sample.Frame.Body.WorldLandmarks[i];
                var raw=new Vector3(s.Point.X,s.Point.Y,s.Point.Z);
                if(!BodyRig.Visible(s)||raw.sqrMagnitude>16){p.Valid=false;continue;}
                double elapsed=time-p.Time;
                if(reset||!p.Initialized||elapsed<=0||elapsed>.5||strength<=.001f)
                {p.Value=p.Raw=raw;p.Velocity=Vector3.zero;p.Initialized=p.Valid=true;p.Time=time;continue;}
                float dt=Mathf.Clamp((float)elapsed,1f/240,.25f);
                var velocity=(raw-p.Raw)/dt;
                p.Velocity=Vector3.Lerp(p.Velocity,Vector3.ClampMagnitude(velocity,6),1-Mathf.Exp(-2*Mathf.PI*3*dt));
                p.Raw=raw;p.Time=time;p.Valid=true;
                var change=raw-p.Value;
                float dead=.006f*strength;
                if(change.magnitude<=dead)continue;
                // Slow stationary joints filter aggressively; intentional fast movement raises the cutoff.
                float cutoff=Mathf.Lerp(10,1.6f,strength)+Mathf.Min(20,p.Velocity.magnitude*12);
                p.Value+=change*(1-Mathf.Exp(-2*Mathf.PI*cutoff*dt));
            }
        }
        internal Vector3? Point(BodyLandmark landmark)
        {
            var state=_points[(int)landmark];return state.Valid?state.Value:null;
        }
    }
}
