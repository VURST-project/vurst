using System;
using System.Collections;
using Klak.Spout;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    internal sealed class FoundationSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartWhenRequested()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-vurst-smoke") < 0) return;
            new GameObject("VURST Foundation Smoke").AddComponent<FoundationSmoke>();
        }
        IEnumerator Start()
        {
            yield return null;
            var rig = FindFirstObjectByType<StudioCamera>();
            var sender = FindFirstObjectByType<SpoutSender>();
            var ui = FindFirstObjectByType<UIDocument>();
            var mic = FindFirstObjectByType<MicrophoneLipSync>();
            if (!rig || !sender || !ui || !mic || mic.Active || sender.enabled ||
                !sender.keepAlpha || sender.sourceTexture != rig.Camera.targetTexture ||
                ui.rootVisualElement.Q<Button>() == null)
            { Fail("Invalid initial wiring or capture not disabled."); yield break; }
            var cameraToggle = ui.rootVisualElement.Q<Toggle>("camera-input-toggle");
            if (cameraToggle == null || cameraToggle.value ||
                FindFirstObjectByType<StudioUI>().LatestCameraFrame != null)
            { Fail("Camera input must remain off until explicitly enabled."); yield break; }
            var vertices = new Vector3[21];
            var frame = new TrackingFrame(1,true,Quaternion.identity,2,vertices,null);
            vertices[0] = Vector3.one;
            if (frame.MouthOpen != 1 || frame.LeftHand[0] != Vector3.zero)
            { Fail("Tracking frame validation failed."); yield break; }

            int renderCount = 0;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += (_, cam) => { if (cam == rig.Camera) renderCount++; };
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = Vector3.up * rig.Height;
            cube.transform.localScale = Vector3.one * .3f;
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor",Color.red);
            cube.GetComponent<Renderer>().sharedMaterial = material;
            rig.SetBackground(true,Color.clear);
            for (int i=0;i<8;i++) yield return new WaitForEndOfFrame();
            var texture = rig.Camera.targetTexture;
            var corner = Read(texture, 0, 0);
            var center = Read(texture, texture.width / 2, texture.height / 2);
            Debug.Log($"VURST_RENDER_DEBUG renders={renderCount} created={texture.IsCreated()} format={texture.graphicsFormat} pipeline={UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline} corner={corner} center={center} viewport={rig.Camera.WorldToViewportPoint(cube.transform.position)}");
            if (corner.a > .05f || center.a < .95f)
            { Fail($"RGBA transparency mismatch: corner {corner}, center {center}"); yield break; }
            rig.SetBackground(false,Color.green);
            yield return new WaitForEndOfFrame();
            corner = Read(texture,0,0);
            if (corner.a < .95f || corner.g < .8f)
            { Fail("Solid background did not render."); yield break; }
            Destroy(cube); Destroy(material);
            var arg = Environment.GetCommandLineArgs();
            int vrmIndex = Array.IndexOf(arg, "-vurst-test-vrm");
            if (vrmIndex >= 0 && vrmIndex + 1 < arg.Length)
            {
                var session = FindFirstObjectByType<AvatarSession>();
                var loading = session.LoadAsync(arg[vrmIndex + 1]);
                while (!loading.IsCompleted) yield return null;
                if (loading.IsFaulted || !session.Avatar)
                { Fail("VRM failed: " + loading.Exception); yield break; }
                var retained = session.Avatar;
                var invalid = session.LoadAsync("missing.vrm");
                while (!invalid.IsCompleted) yield return null;
                if (!invalid.IsFaulted || session.Avatar != retained)
                { Fail("Invalid import did not preserve current avatar."); yield break; }
                _ = invalid.Exception;
                session.SetMouth(.25f);
                yield return null;
                session.SetMouth(0);
                rig.SetBackground(true,Color.clear);
                for (int i=0;i<8;i++) yield return new WaitForEndOfFrame();
                var old = RenderTexture.active;
                RenderTexture.active = texture;
                var image = new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
                image.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                image.Apply();
                RenderTexture.active = old;
                int visible = 0;
                foreach (var pixel in image.GetPixels32()) if(pixel.a > 16) visible++;
                int previewIndex = Array.IndexOf(arg, "-vurst-preview-path");
                if(previewIndex>=0 && previewIndex+1<arg.Length)
                    System.IO.File.WriteAllBytes(arg[previewIndex+1],image.EncodeToPNG());
                Destroy(image);
                if(visible < 100) { Fail("VRM output contains no visible pixels."); yield break; }
                Debug.Log($"VURST_VRM_PASS: loaded avatar, mouth preset, failed load preserves avatar, {visible} visible pixels.");
            }
            Debug.Log("VURST_SMOKE_PASS: UI, defaults, tracking contract, transparent and solid pixels");
            Application.Quit(0);
        }
        static Color Read(RenderTexture target, int x, int y)
        {
            var old = RenderTexture.active;
            var cpu = new Texture2D(1,1,TextureFormat.RGBA32,false);
            RenderTexture.active = target; cpu.ReadPixels(new Rect(x,y,1,1),0,0); cpu.Apply();
            var result = cpu.GetPixel(0,0);
            RenderTexture.active = old; Destroy(cpu);
            return result;
        }
        static void Fail(string reason) { Debug.LogError("VURST_SMOKE_FAIL: " + reason); Application.Quit(1); }
    }
}
