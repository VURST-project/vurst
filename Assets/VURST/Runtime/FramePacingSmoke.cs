using System;
using System.Collections;
using UnityEngine;

namespace Vurst
{
    // Runs a bounded, no-capture performance probe; optional local VRM fixture.
    internal sealed class FramePacingSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartWhenRequested()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-vurst-perf-smoke")>=0)
                new GameObject("VURST frame pacing smoke").AddComponent<FramePacingSmoke>();
        }
        IEnumerator Start()
        {
            yield return null;
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-vurst-test-vrm");
            if(i>=0&&i+1<args.Length){
                var session=FindFirstObjectByType<AvatarSession>();
                var load=session.LoadAsync(args[i+1]);while(!load.IsCompleted)yield return null;
                if(load.IsFaulted){Debug.LogError("VURST_FRAME_PACING_FIXTURE_FAIL");Application.Quit(1);yield break;}
            }
            var camera=FindFirstObjectByType<StudioCamera>();
            double end=Time.realtimeSinceStartupAsDouble+13;
            Debug.Log("VURST_FRAME_PACING_PROBE_START");
            while(Time.realtimeSinceStartupAsDouble<end){camera.Orbit(new Vector2(.15f,0));yield return null;}
            Debug.Log("VURST_FRAME_PACING_PROBE_PASS");
            Application.Quit(0);
        }
    }
}
