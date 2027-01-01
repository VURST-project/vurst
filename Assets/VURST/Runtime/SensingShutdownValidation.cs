using System;
using System.Diagnostics;
using System.Threading;
using Vurst.PluginSdk;

namespace Vurst
{
    internal static class SensingShutdownValidation
    {
        public static bool ValidateSynthetic()
        {
            var fake=new BlockingProvider();
            var session=new SensingSession(()=>fake);
            try
            {
                if(!session.TryStart()||!fake.Started.Wait(2000))return false;
                session.Submit(new CameraFrame(2,2,0,true,1,0,new byte[16]));
                if(!fake.Processing.Wait(2000))return false;
                var timer=Stopwatch.StartNew();session.Stop();
                if(timer.ElapsedMilliseconds>=500||session.Active||session.Latest!=null||!session.IsStopping||session.TryStart())return false;
                timer.Restart();session.Dispose();
                if(timer.ElapsedMilliseconds>=500||!session.IsStopping)return false;
                fake.ProcessRelease.Set();
                if(!fake.Closing.Wait(2000)||!session.IsStopping||session.Latest!=null)return false;
                fake.CloseRelease.Set();
                return SpinWait.SpinUntil(()=>!session.IsStopping,2000)&&!session.Active&&session.Latest==null;
            }
            finally
            {
                fake.ProcessRelease.Set();fake.CloseRelease.Set();session.Dispose();
                SpinWait.SpinUntil(()=>!session.IsStopping,2000);
            }
        }

        sealed class BlockingProvider:ISensingService
        {
            public ServiceDescriptor Descriptor {get;}=new ServiceDescriptor("test.sensing",new Version(0,1,0),new Version(0,1,0),"sensing.frame");
            public bool IsRunning{get;private set;}
            public readonly ManualResetEventSlim Started=new(),Processing=new(),ProcessRelease=new(),Closing=new(),CloseRelease=new();
            public bool TryStart(){IsRunning=true;Started.Set();return true;}
            public bool TryProcess(CameraFrame input,out SensingFrame result)
            {
                Processing.Set();ProcessRelease.Wait();
                result=new SensingFrame(input.Sequence,input.TimestampSeconds,null,null,null);return true;
            }
            public void Stop(){IsRunning=false;}
            public void Dispose(){if(Closing.IsSet)return;Closing.Set();CloseRelease.Wait();Stop();}
        }
    }
}
