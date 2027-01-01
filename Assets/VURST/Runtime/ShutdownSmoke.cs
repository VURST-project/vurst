using System;
using System.Collections;
using UnityEngine;
namespace Vurst
{
    // Explicit synthetic quit test; no camera, microphone, Spout or real settings.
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
            Debug.Log("VURST_SHUTDOWN_SMOKE_REQUEST");
            Application.Quit();
        }
    }
}
