using System;
using Klak.Spout;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Vurst.Editor
{
    public static class StudioBootstrap
    {
        const string Root = "Assets/VURST";
        const string Scene = Root + "/Scenes/Studio.unity";

        [MenuItem("VURST/Create initial Studio scene")]
        public static void Create()
        {
            if (System.IO.File.Exists(Scene)) throw new InvalidOperationException("Studio scene already exists; refusing overwrite.");
            System.IO.Directory.CreateDirectory(Root + "/Scenes");
            System.IO.Directory.CreateDirectory(Root + "/Settings");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "Studio Output", antiAliasing = 1 };
            AssetDatabase.CreateAsset(target, Root + "/Settings/Output.renderTexture");
            var camera = new GameObject("Avatar Camera").AddComponent<UnityEngine.Camera>();
            camera.targetTexture = target; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear; camera.fieldOfView = 40;
            camera.allowHDR = false; camera.allowMSAA = false;
            camera.transform.SetPositionAndRotation(new Vector3(0, .92f, 3.35f), Quaternion.Euler(0,180,0));
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            var displayCamera = new GameObject("Display Camera").AddComponent<UnityEngine.Camera>();
            displayCamera.cullingMask = 0; displayCamera.clearFlags = CameraClearFlags.SolidColor;
            displayCamera.backgroundColor = new Color(.09f,.1f,.12f); displayCamera.depth = 1;
            var rig = new GameObject("Studio Camera").AddComponent<StudioCamera>();
            Set(rig, "_camera", camera);
            var light = new GameObject("Key Light").AddComponent<Light>(); light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(35,135,0); light.intensity = .75f;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.28f,.28f,.28f);
            var avatar = new GameObject("Avatar Root").AddComponent<AvatarSession>();
            var mic = new GameObject("Microphone").AddComponent<MicrophoneLipSync>();
            var senderObject = new GameObject("Spout Output"); senderObject.SetActive(false);
            var sender = senderObject.AddComponent<SpoutSender>();
            var resources = AssetDatabase.LoadAssetAtPath<SpoutResources>("Packages/jp.keijiro.klak.spout/Editor/SpoutResources.asset");
            if (!resources) throw new InvalidOperationException("Spout resources missing.");
            sender.SetResources(resources); sender.captureMethod = CaptureMethod.Texture; sender.sourceTexture = target;
            sender.keepAlpha = true; sender.spoutName = "VURST"; sender.enabled = false; senderObject.SetActive(true);
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "/UI/Studio.tss");
            panel.scaleMode = PanelScaleMode.ConstantPixelSize; panel.scale = 1;
            AssetDatabase.CreateAsset(panel, Root + "/Settings/StudioPanel.asset");
            var ui = new GameObject("Studio UI"); ui.SetActive(false);
            ui.AddComponent<UIDocument>().panelSettings = panel;
            var controller = ui.AddComponent<StudioUI>();
            Set(controller,"_avatar",avatar); Set(controller,"_camera",rig); Set(controller,"_mic",mic);
            Set(controller,"_sender",sender); Set(controller,"_output",target);
            Set(controller,"_style",AssetDatabase.LoadAssetAtPath<StyleSheet>(Root + "/UI/Studio.uss"));
            ui.SetActive(true);
            PlayerSettings.productName = "VURST"; PlayerSettings.companyName = "NakaKoma";
            PlayerSettings.SplashScreen.show = false; PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
            IncludeRuntimeShaders();
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] {new EditorBuildSettingsScene(Scene,true)};
            AssetDatabase.SaveAssets();
            Debug.Log("VURST foundation scene created.");
        }
        static void IncludeRuntimeShaders()
        {
            // Runtime VRM import finds shaders by name; ensure they survive player stripping.
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var shaders = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (var name in new[] {"VRM10/Universal Render Pipeline/MToon10", "Universal Render Pipeline/Lit",
                        "Universal Render Pipeline/Unlit", "UniGLTF/UniUnlit", "Hidden/UniGLTF/StandardMapImporter"})
            {
                var shader = Shader.Find(name);
                if (!shader) throw new InvalidOperationException("Missing shader: " + name);
                bool present = false;
                for (int i = 0; i < shaders.arraySize; i++) if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader) present = true;
                if (!present) { var i = shaders.arraySize; shaders.InsertArrayElementAtIndex(i); shaders.GetArrayElementAtIndex(i).objectReferenceValue = shader; }
            }
            graphics.ApplyModifiedPropertiesWithoutUndo();
        }
        static void Set(UnityEngine.Object target,string key,UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(key).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        public static void BuildWindows()
        {
            string output="Build/VURST.exe";
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-vurst-build-path");
            if(index>=0&&index+1<args.Length)output=args[index+1];
            PlayerSettings.productName = "VURST";
            var options=Array.IndexOf(args,"-vurst-development-build")>=0?BuildOptions.Development:BuildOptions.None;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { Scene }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = options
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            // Keep the distributed notices beside the executable and readable offline in About.
            string directory=System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output));
            foreach(var notice in new[]{"LICENSE.md","THIRD_PARTY_NOTICES.md"})
                System.IO.File.Copy(notice,System.IO.Path.Combine(directory,notice),true);
        }
    }
}
