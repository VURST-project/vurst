using System;
using System.IO;
using System.Threading;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    internal static class SplitSensingValidation
    {
        public static bool Validate()
        {
            var frame=new CameraFrame(2,2,0,false,1,1,new byte[16]);
            using var release=new ManualResetEventSlim();
            using var entered=new ManualResetEventSlim();
            using var face=new SensingSession(()=>new Fake(false,null,null));
            using var body=new SensingSession(()=>new Fake(true,entered,release));
            try{
                if(!face.TryStart()||!body.TryStart())return false;
                face.Submit(frame);body.Submit(frame);
                if(!entered.Wait(2000)||!SpinWait.SpinUntil(()=>face.Latest!=null,2000))return false;
                if(!ReferenceEquals(face.Latest.Source,frame)||body.Latest!=null)return false;
                release.Set();
                if(!SpinWait.SpinUntil(()=>body.Latest!=null,2000))return false;
                var combined=SensingSample.ForPreview(face.Latest,body.Latest);
                if(!combined.Frame.HasFace||!combined.Frame.HasBody||!ReferenceEquals(combined.Source,frame))return false;
                var later=new CameraFrame(2,2,0,false,2,2,new byte[16]);
                face.Submit(later);
                if(!SpinWait.SpinUntil(()=>face.Latest?.Frame.Sequence==2,2000))return false;
                if(SensingSample.ForPreview(face.Latest,body.Latest).Frame.HasBody)return false;
                if(SensingSample.Fresh(body.Latest,2,0)!=null||SensingSample.Fresh(face.Latest,2,3)!=null)return false;
                body.Stop();if(body.Latest!=null||!face.Active)return false;
                if(!SpinWait.SpinUntil(()=>!body.IsStopping,2000)||!body.TryStart())return false;
                body.Submit(later);
                if(!SpinWait.SpinUntil(()=>body.Latest?.Frame.Sequence==2,2000))return false;
                Debug.Log("VURST_SPLIT_SYNTHETIC_PASS");
                return true;
            }finally{release.Set();body.Stop();face.Stop();SpinWait.SpinUntil(()=>!body.IsStopping&&!face.IsStopping,2000);}
        }
        public static bool ValidateNative(string fixture)
        {
            var models=Path.Combine(Application.streamingAssetsPath,"Models");
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try{
                if(!ImageConversion.LoadImage(texture,File.ReadAllBytes(fixture)))return false;
                var pixels=texture.GetPixels32();var rgba=new byte[pixels.Length*4];
                for(int i=0;i<pixels.Length;i++){rgba[i*4]=pixels[i].r;rgba[i*4+1]=pixels[i].g;rgba[i*4+2]=pixels[i].b;rgba[i*4+3]=pixels[i].a;}
                var frame=new CameraFrame(texture.width,texture.height,0,false,1,1,rgba);
                using var face=new SensingSession(()=>SensingProvider.Create(models,640));
                using var body=new SensingSession(()=>SensingProvider.CreateBody(models,640));
                try{
                    if(!face.TryStart()||!body.TryStart())return false;
                    face.Submit(frame);body.Submit(frame);
                    if(!SpinWait.SpinUntil(()=>face.Latest!=null&&body.Latest!=null,15000))return false;
                    if(face.Latest.Frame.HasBody||body.Latest.Frame.HasFace||body.Latest.Frame.Hands.Count!=0||
                        !body.Latest.Frame.HasBody||body.Latest.Frame.Body.WorldLandmarks.Count!=33||
                        !ReferenceEquals(face.Latest.Source,body.Latest.Source))return false;
                    Debug.Log($"VURST_SPLIT_NATIVE_PASS faceMs={face.Latest.InferenceMilliseconds:F1} poseMs={body.Latest.InferenceMilliseconds:F1}");
                    body.Stop();if(!SpinWait.SpinUntil(()=>!body.IsStopping,5000)||!face.Active||body.Latest!=null)return false;
                    if(!body.TryStart())return false;
                    var blank=new CameraFrame(256,256,0,false,2,2,new byte[256*256*4]);
                    face.Submit(blank);body.Submit(blank);
                    return SpinWait.SpinUntil(()=>face.Latest?.Frame.Sequence==2&&body.Latest?.Frame.Sequence==2,15000)&&!body.Latest.Frame.HasBody;
                }finally{body.Stop();face.Stop();SpinWait.SpinUntil(()=>!body.IsStopping&&!face.IsStopping,5000);}
            }finally{UnityEngine.Object.Destroy(texture);}
        }
        sealed class Fake:ISensingService
        {
            readonly bool _body;readonly ManualResetEventSlim _entered,_release;
            public Fake(bool body,ManualResetEventSlim entered,ManualResetEventSlim release){_body=body;_entered=entered;_release=release;}
            public ServiceDescriptor Descriptor{get;}=new ServiceDescriptor("test.split",new Version(0,1,0),new Version(0,1,0),"sensing");
            public bool IsRunning{get;private set;}
            public bool TryStart(){IsRunning=true;return true;}
            public bool TryProcess(CameraFrame input,out SensingFrame result){
                _entered?.Set();_release?.Wait();
                var points=new SensingBodyPoint[33];
                result=new SensingFrame(input.Sequence,input.TimestampSeconds,_body?null:new[]{new SensingPoint(0,0,0)},null,null,null,null,null,_body?new SensedBody(points,points):null);
                return true;
            }
            public void Stop(){IsRunning=false;}
            public void Dispose()=>Stop();
        }
    }
}
