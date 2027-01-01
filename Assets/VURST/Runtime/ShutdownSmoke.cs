using System;
using System.Collections;
using UnityEngine;
using Klak.Spout;
namespace Vurst
{
    // Explicit synthetic quit test; optional real Spout sender, no camera, microphone or real settings.
    internal sealed class ShutdownSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartWhenRequested()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-vurst-shutdown-smoke")>=0)
                new GameObject("VURST Shutdown Smoke").AddComponent<ShutdownSmoke>();
        }
        IEnumerator Start()
        {
            yield return null;yield return null;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-vurst-shutdown-spout")>=0)
            {
                var sender=FindFirstObjectByType<SpoutSender>();
                if(!sender){Debug.LogError("VURST_SHUTDOWN_SPOUT_MISSING");Application.Quit(1);yield break;}
                sender.spoutName="VURST-Shutdown-Smoke";sender.enabled=true;
                for(int i=0;i<12;i++)yield return null;
                var names=SpoutManager.GetSourceNames();
                bool found=false;
                foreach(var name in names)if(name==sender.spoutName)found=true;
                if(!found){Debug.LogError("VURST_SHUTDOWN_SPOUT_NOT_REGISTERED");Application.Quit(1);yield break;}
                Debug.Log("VURST_SHUTDOWN_SPOUT_REGISTERED");
            }
            Debug.Log("VURST_SHUTDOWN_SMOKE_REQUEST");
            Application.Quit();
        }
    }
}
