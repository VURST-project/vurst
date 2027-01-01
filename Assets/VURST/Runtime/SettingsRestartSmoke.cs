using System;
using System.Collections;
using System.IO;
using Klak.Spout;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>Explicit two-process test against a supplied disposable profile. Never uses the default profile or capture devices.</summary>
    internal sealed class SettingsRestartSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartWhenRequested()
        {
            var args=Environment.GetCommandLineArgs();
            if(Array.IndexOf(args,"-vurst-settings-restart-smoke")<0)return;
            new GameObject("VURST Settings Restart Smoke").AddComponent<SettingsRestartSmoke>();
        }

        IEnumerator Start()
        {
            var args=Environment.GetCommandLineArgs();
            int phaseIndex=Array.IndexOf(args,"-vurst-settings-restart-smoke"),
                fileIndex=Array.IndexOf(args,"-vurst-settings-file"),
                vrmIndex=Array.IndexOf(args,"-vurst-test-vrm");
            if(phaseIndex+1>=args.Length||fileIndex<0||fileIndex+1>=args.Length||vrmIndex<0||vrmIndex+1>=args.Length)
            {Fail("Explicit profile and VRM fixture required.");yield break;}
            string path=Path.GetFullPath(args[fileIndex+1]),fixture=args[vrmIndex+1];
            if(string.Equals(path,Path.GetFullPath(StudioSettingsStore.DefaultPath),StringComparison.OrdinalIgnoreCase))
            {Fail("Refusing test against normal settings.");yield break;}
            yield return null;
            var studio=FindFirstObjectByType<StudioUI>();
            var sender=FindFirstObjectByType<SpoutSender>();
            var mic=FindFirstObjectByType<MicrophoneLipSync>();
            var avatar=FindFirstObjectByType<AvatarSession>();
            var ui=FindFirstObjectByType<UIDocument>();
            bool CaptureOff()=>!sender.enabled&&!mic.Active&&studio.LatestCameraFrame==null&&
                !ui.rootVisualElement.Q<Toggle>("camera-input-toggle").value&&!ui.rootVisualElement.Q<Toggle>("tracking-toggle").value;
            if(!studio||!sender||!mic||!avatar||!ui||!CaptureOff())
            {Fail("Capture unexpectedly active.");yield break;}
            switch(args[phaseIndex+1])
            {
                case "write":
                    var preferences=studio.SnapshotSettings();
                    preferences.avatarPath=fixture;preferences.avatarHistory=new[]{fixture,"C:/fixtures/Second.vrm",fixture};
                    preferences.captureWidth=1280;preferences.captureFps=60;preferences.outputWidth=1280;
                    preferences.manualHorizontalFov=89;preferences.crop=new Rect(.1f,.2f,.6f,.7f);
                    preferences.virtualDistance=2.2f;preferences.activeTab=3;preferences.preview=true;
                    studio.RestoreSettings(preferences);
                    double end=Time.realtimeSinceStartupAsDouble+5;
                    while(!File.Exists(path)&&Time.realtimeSinceStartupAsDouble<end)yield return null;
                    if(!File.Exists(path)||StudioSettingsStore.Load(path).captureWidth!=1280||!CaptureOff())
                    {Fail("Automatic save not observed.");yield break;}
                    Debug.Log("VURST_SETTINGS_RESTART_WRITE_PASS");break;
                case "read":
                    var restored=studio.SnapshotSettings();
                    if(restored.avatarPath!=fixture||restored.avatarHistory.Length!=2||restored.avatarHistory[0]!=fixture||restored.avatarHistory[1]!="C:/fixtures/Second.vrm"||restored.captureWidth!=1280||restored.captureFps!=60||
                        restored.outputWidth!=1280||Mathf.Abs(restored.manualHorizontalFov-89)>.01f||
                        Mathf.Abs(restored.crop.width-.6f)>.001f||Mathf.Abs(restored.virtualDistance-2.2f)>.01f||
                        restored.activeTab!=3||!restored.preview)
                    {Fail("Automatic restore did not match saved configuration.");yield break;}
                    double deadline=Time.realtimeSinceStartupAsDouble+25;
                    while(!avatar.Avatar&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                    if(!avatar.Avatar||!CaptureOff()){Fail("Previous VRM was not reloaded safely.");yield break;}
                    Debug.Log("VURST_SETTINGS_RESTART_READ_PASS: actual restart, VRM restored, capture OFF");break;
                default:Fail("Unknown phase.");yield break;
            }
            Application.Quit(0);
        }
        static void Fail(string reason){Debug.LogError("VURST_SETTINGS_RESTART_FAIL: "+reason);Application.Quit(1);}
    }
}
