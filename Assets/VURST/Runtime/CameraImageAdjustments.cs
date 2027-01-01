using System;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Photometric preprocessing only. Capture orientation, coordinates and metadata stay intact.</summary>
    internal sealed class CameraImageAdjustments
    {
        internal static readonly Vector4 Neutral=new Vector4(0,1,1,1);
        readonly byte[] _lut=new byte[256];
        Vector4 _values=Neutral;
        CameraFrame _source,_output;
        byte[] _buffer;
        internal Vector4 Values=>_values;
        internal static Vector4 Sanitize(Vector4 v)
        {
            float C(float x,float fallback,float min,float max)=>float.IsFinite(x)?Mathf.Clamp(x,min,max):fallback;
            return new Vector4(C(v.x,0,-.5f,.5f),C(v.y,1,.5f,2),C(v.z,1,.5f,2),C(v.w,1,0,2));
        }
        internal bool Set(Vector4 values)
        {
            values=Sanitize(values);
            if(values==_values)return false;
            _values=values;Clear();
            for(int i=0;i<256;i++){
                float normalized=Mathf.Clamp01((i/255f-.5f)*values.y+.5f+values.x);
                _lut[i]=(byte)Mathf.RoundToInt(Mathf.Pow(normalized,1/values.z)*255);
            }
            return true;
        }
        static byte ClampByte(int x)=>(byte)Math.Clamp(x,0,255);
        internal CameraFrame Apply(CameraFrame input)
        {
            if(input==null){Clear();return null;}
            if(_values==Neutral)return input;
            if(ReferenceEquals(_source,input))return _output;
            var src=input.Rgba;
            if(_buffer==null||_buffer.Length!=src.Length)_buffer=new byte[src.Length];
            int saturation=Mathf.RoundToInt(_values.w*256);
            if(saturation==256)
                for(int i=0;i<src.Length;i+=4){
                    _buffer[i]=_lut[src[i]];_buffer[i+1]=_lut[src[i+1]];_buffer[i+2]=_lut[src[i+2]];_buffer[i+3]=src[i+3];
                }
            else
                for(int i=0;i<src.Length;i+=4){
                    int r=_lut[src[i]],g=_lut[src[i+1]],b=_lut[src[i+2]];
                    int l=(r*54+g*183+b*19)>>8;
                    _buffer[i]=ClampByte(l+((r-l)*saturation>>8));_buffer[i+1]=ClampByte(l+((g-l)*saturation>>8));
                    _buffer[i+2]=ClampByte(l+((b-l)*saturation>>8));_buffer[i+3]=src[i+3];
                }
            _source=input;
            _output=new CameraFrame(input.Width,input.Height,input.RotationDegrees,input.VerticallyMirrored,input.Sequence,input.TimestampSeconds,_buffer);
            return _output;
        }
        internal void Clear(){_source=null;_output=null;_buffer=null;}
    }
}
