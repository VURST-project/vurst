using System;
using System.Collections;
using Klak.Spout;
using Vurst.PluginSdk;
using UniVRM10;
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
            var studio=FindFirstObjectByType<StudioUI>();
            // A slow synthetic discovery must never block the render thread, must
            // detect changes, and must not report the same topology twice.
            using(var releaseScan=new System.Threading.ManualResetEventSlim(false))
            {
                var topology=new CameraTopologyProbe(()=>{
                    releaseScan.Wait(3000);
                    return new[]{new CameraDevice("native-b","B"),new CameraDevice("native-a","A")};
                });
                topology.Seed(new[]{new CameraDevice("mf:native-a","A")});
                var started=FramePacingWindow.Stamp();topology.Schedule();bool early=topology.Poll();
                if(early||FramePacingWindow.Elapsed(started)>100||!topology.Pending)
                {releaseScan.Set();Fail("Native topology probe blocked or completed prematurely.");yield break;}
                releaseScan.Set();double deadline=Time.realtimeSinceStartupAsDouble+3;bool changed=false;
                while(topology.Pending&&Time.realtimeSinceStartupAsDouble<deadline){changed|=topology.Poll();yield return null;}
                if(!changed||topology.Pending){Fail("Native hotplug change was not observed.");yield break;}
                topology.Seed(new[]{new CameraDevice("mf:native-a","A"),new CameraDevice("mf:native-b","B")});
                topology.Schedule();deadline=Time.realtimeSinceStartupAsDouble+3;changed=false;
                while(topology.Pending&&Time.realtimeSinceStartupAsDouble<deadline){changed|=topology.Poll();yield return null;}
                if(changed||topology.Pending){Fail("Unchanged native topology incorrectly requested a rescan.");yield break;}
            }
            Debug.Log("VURST_CAMERA_TOPOLOGY_PASS: nonblocking discovery, hotplug, unchanged list");
            var root=ui.rootVisualElement;
            var inspector=root.Q<VisualElement>("studio-inspector");
            if(inspector==null||root.Q<Button>("inspector-toggle")==null||root.Q<Button>("header-camera-toggle")==null||
                root.Q<Button>("header-tracking-toggle")==null||root.Q<Button>("header-mic-toggle")==null||root.Q<Button>("header-spout-toggle")==null)
            {Fail("Inspector or header capture toggles missing.");yield break;}
            studio.SetInspectorVisible(false);
            if(inspector.style.display.value!=DisplayStyle.None||studio.SnapshotSettings().inspectorVisible)
            {Fail("Inspector did not collapse.");yield break;}
            studio.SetInspectorVisible(true);
            if(inspector.style.display.value!=DisplayStyle.Flex||!studio.SnapshotSettings().inspectorVisible)
            {Fail("Inspector did not restore.");yield break;}
            var badge=new Button();var caption=new Label();
            StudioUI.SetCaptureIndicator(badge,caption,"Camera",true,true);
            if(!badge.ClassListContains("live")||caption.text!="Camera ON"){Fail("Live capture indicator failed.");yield break;}
            StudioUI.SetCaptureIndicator(badge,caption,"Camera",false,false);
            if(badge.ClassListContains("live")||caption.text!="Camera OFF"||badge.enabledSelf)
            {Fail("Off capture indicator failed.");yield break;}
            Debug.Log("VURST_HEADER_INSPECTOR_PASS: collapse and live indicator states");
            var appInfo=root.Q<Button>("app-info-button");
            var infoDialog=root.Q<VisualElement>("app-info-dialog");
            var header=root.Q<VisualElement>("brand-group").parent;
            var drawer=root.Q<VisualElement>("settings-drawer");
            var splitter=root.Q<VisualElement>("inspector-resize-handle");
            void ClickSettings(Button button){button.Focus();using var submit=NavigationSubmitEvent.GetPooled();submit.target=button;button.SendEvent(submit);}
            if(Application.productName!="VURST"||root.Q<Label>("brand")?.text!="VURST"||
                appInfo==null||appInfo.parent!=header||root.Q("studio-footer")!=null||
                root.Q("studio-tabs")?.parent!=header||splitter==null||
                infoDialog==null||infoDialog.style.display.value!=DisplayStyle.None)
            {Fail("Single header, settings entry, inspector splitter or hidden app information invalid.");yield break;}
            ClickSettings(appInfo);
            for(int i=0;i<3;i++)yield return new WaitForEndOfFrame();
            var mitText=root.Q<Label>("app-info-mit")?.text??"";
            if(infoDialog.style.display.value!=DisplayStyle.Flex||
                root.Q<Label>("app-info-version")?.text!="v"+Application.version||
                !mitText.Contains("Copyright (c) 2027 NakaKoma and VURST Project contributors"))
            {Fail("About version or bundled MIT license missing.");yield break;}
            var noticeTab=root.Q<Button>("settings-notice-tab");
            ClickSettings(noticeTab);
            var noticeLabel=root.Q<Label>("app-info-notices");
            if(!noticeLabel.text.Contains("Third-party software")||!noticeLabel.text.Contains("LINE Seed JP")||
                root.Q<Button>("settings-notice-entry-0")==null)
            {Fail("Bundled third-party notices missing.");yield break;}
            ClickSettings(root.Q<Button>("settings-notice-entry-0"));
            if(!noticeLabel.text.Contains("Unity")||noticeLabel.text.Contains("LINE Seed JP"))
            {Fail("Individual notice selection invalid.");yield break;}
            ClickSettings(root.Q<Button>("settings-notice-full"));
            if(!noticeLabel.text.Contains("LINE Seed JP")){Fail("Full notice text could not be restored.");yield break;}
            ClickSettings(root.Q<Button>("settings-general-tab"));
            var widthControl=root.Q<SliderInt>("settings-inspector-width");widthControl.value=410;
            if(Mathf.Abs(studio.SnapshotSettings().inspectorWidth-410)>1){Fail("Inspector width setting not applied.");yield break;}
            widthControl.value=345;
            var closeInfo=root.Q<Button>("app-info-close");ClickSettings(closeInfo);
            if(infoDialog.style.display.value!=DisplayStyle.None||!appInfo.enabledInHierarchy)
            {Fail("Settings drawer could not close.");yield break;}
            Debug.Log($"VURST_APP_INFO_PASS: {Application.productName} {Application.version}, full and individual local notices, settings controls, development={Debug.isDebugBuild}");
            // Verify one logical UI unit per target pixel, the single header and drawer bounds.
            var scalePanel=ui.panelSettings;
            if(scalePanel.scaleMode!=PanelScaleMode.ConstantPixelSize||Mathf.Abs(scalePanel.scale-1)>.001f)
            {Fail("UI panel still scales by resolution.");yield break;}
            var priorScaleTarget=scalePanel.targetTexture;
            foreach(var size in new[]{new Vector2Int(960,720),new Vector2Int(1460,600),new Vector2Int(1920,1080)})
            {
                var displayTarget=new RenderTexture(size.x,size.y,24,RenderTextureFormat.ARGB32);displayTarget.Create();
                scalePanel.targetTexture=displayTarget;
                try{
                    for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
                    if(Mathf.Abs(root.worldBound.width-size.x)>2||Mathf.Abs(root.worldBound.height-size.y)>2||
                        Mathf.Abs(header.worldBound.height-39)>1||Mathf.Abs(inspector.worldBound.width-345)>1||
                        appInfo.worldBound.xMax>header.worldBound.xMax||root.Q<Button>("studio-tab-5").worldBound.xMax>root.Q<Button>("header-camera-toggle").worldBound.xMin+1)
                    {Fail($"Fixed UI scale/layout mismatch at {size}: {root.worldBound}, header {header.worldBound}, inspector {inspector.worldBound}, settings {appInfo.worldBound}");yield break;}
                    var start=splitter.worldBound.center;var end=start+new Vector2(-60,0);
                    using(var down=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,button=0,mousePosition=start})){down.target=splitter;splitter.SendEvent(down);}
                    using(var move=PointerMoveEvent.GetPooled(new Event{type=EventType.MouseDrag,button=0,mousePosition=end,delta=end-start})){move.target=splitter;splitter.SendEvent(move);}
                    using(var up=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,button=0,mousePosition=end})){up.target=splitter;splitter.SendEvent(up);}
                    for(int i=0;i<3;i++)yield return new WaitForEndOfFrame();
                    if(Mathf.Abs(inspector.worldBound.width-405)>2||Mathf.Abs(studio.SnapshotSettings().inspectorWidth-405)>2)
                    {Fail($"Inspector drag failed at {size}: {inspector.worldBound.width}");yield break;}
                    studio.SetInspectorWidth(345);
                    ClickSettings(appInfo);ClickSettings(noticeTab);
                    for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
                    if(drawer.worldBound.xMax>root.worldBound.xMax+1||drawer.worldBound.xMin<0||
                        Mathf.Abs(drawer.worldBound.yMin-header.worldBound.yMax)>2||
                        drawer.worldBound.yMax>root.worldBound.yMax+1||
                        root.Q("app-info-scroll").worldBound.height<100)
                    {Fail($"Settings drawer layout mismatch at {size}: {drawer.worldBound}");yield break;}
                    var noticeScroller=root.Q<ScrollView>("app-info-scroll");
                    if(noticeScroller.verticalScrollerVisibility!=ScrollerVisibility.Hidden){Fail("Notice scrollbar is not compact.");yield break;}
                    studio.SetInspectorWidth(345);
                    if(noticeScroller.contentContainer.layout.height>noticeScroller.contentViewport.layout.height+20){
                        noticeScroller.scrollOffset=new Vector2(0,25);yield return null;
                        if(noticeScroller.scrollOffset.y<1){Fail("Notice body cannot scroll.");yield break;}
                        noticeScroller.scrollOffset=Vector2.zero;
                    }
                    ClickSettings(closeInfo);
                }finally{
                    scalePanel.targetTexture=priorScaleTarget;displayTarget.Release();Destroy(displayTarget);
                }
            }
            for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
            Debug.Log("VURST_FIXED_UI_SCALE_PASS: 960x720, 1460x600, 1920x1080, header and inspector fixed pixels, drag resize and settings drawer");

            if(!ValidateCameraRestart(studio,root)){Fail("Camera header restart state did not recover.");yield break;}
            Debug.Log("VURST_CAMERA_RESTART_PASS: header ON/OFF/ON, queued cancellation and stop fence");
            if(!ValidateTrackingHeader(studio,root)){Fail("Tracking header dependency or state synchronization failed.");yield break;}
            Debug.Log("VURST_TRACKING_HEADER_PASS: default off, camera/model dependency, inspector and header sync, stop fence, camera off");
            if(!SensingShutdownValidation.ValidateSynthetic()){Fail("Nonblocking sensing shutdown fence failed.");yield break;}
            if(!SplitSensingValidation.Validate()){Fail("Independent sensing session test failed.");yield break;}
            var splitArgs=System.Environment.GetCommandLineArgs();
            int splitIndex=System.Array.IndexOf(splitArgs,"-vurst-split-fixture");
            if(splitIndex>=0 && (splitIndex+1>=splitArgs.Length||!SplitSensingValidation.ValidateNative(splitArgs[splitIndex+1]))){Fail("Independent native sensing fixture failed.");yield break;}
            Debug.Log("VURST_SENSING_SHUTDOWN_PASS: nonblocking stop, stale result rejected, native close fence");

            if(!ValidateSettings(studio,sender,mic))
            {Fail("Studio preferences round-trip, fallback or privacy defaults failed.");yield break;}
            Debug.Log("VURST_SETTINGS_PASS: atomic local save, corrupted file fallback, restored values and capture OFF");
            var tuningBaseline=studio.SnapshotSettings();
            var controls=new[]{"response-head","response-gaze","response-expression","response-torso","response-arms","response-fingers","response-legs"};
            var values=new[]{10,20,30,40,50,60,70};
            for(int i=0;i<controls.Length;i++){
                var slider=root.Q<SliderInt>(controls[i]);
                if(slider==null||slider.lowValue!=0||slider.highValue!=100){Fail("Regional response control missing.");yield break;}
                slider.value=values[i];
            }
            var configured=studio.SnapshotSettings().trackingTuning;
            if(Mathf.Abs(configured.head-.1f)>.001f||Mathf.Abs(configured.gaze-.2f)>.001f||Mathf.Abs(configured.expression-.3f)>.001f||
                Mathf.Abs(configured.torso-.4f)>.001f||Mathf.Abs(configured.arms-.5f)>.001f||Mathf.Abs(configured.fingers-.6f)>.001f||Mathf.Abs(configured.legs-.7f)>.001f)
            {Fail("Regional response controls are not independent.");yield break;}
            studio.RestoreSettings(tuningBaseline);
            if(TrackingTuning.Response(0)>=TrackingTuning.Response(1)||TrackingTuning.Stability(0)<=TrackingTuning.Stability(1)||
                TrackingTuning.Blend(0,.03f)>=TrackingTuning.Blend(1,.03f))
            {Fail("Regional response mapping is not monotonic.");yield break;}
            var slowFace=FacePose.Blend(default,new FacePose(1,1,1,20),0,0,1);
            var fastHead=FacePose.Blend(default,new FacePose(1,1,1,20),1,0,0);
            if(slowFace.Jaw<.99f||Quaternion.Angle(slowFace.Rotation,Quaternion.identity)>.01f||
                fastHead.Jaw>.01f||Quaternion.Angle(fastHead.Rotation,Quaternion.identity)<19)
            {Fail("Face response groups are coupled.");yield break;}
            Debug.Log("VURST_REGIONAL_TUNING_PASS: seven independent UI controls, monotonic mapping, separated face groups");
            try{FaceCorrespondenceValidation.Run();}
            catch(Exception e){Fail("Face correspondence validation: "+e.Message);yield break;}

            var font=Resources.Load<Font>("VurstUI/LINESeedJP-Regular");
            if(!font||!font.HasCharacter('校')||!Resources.Load<Texture2D>("VurstUI/ic_system_move_01") ||
                root.Q<VisualElement>("context-help-popup")?.style.display.value!=DisplayStyle.None || root.Query<Button>("context-help").ToList().Count<8)
            {Fail("Studio UI font, icons or Tips defaults failed.");yield break;}
            var brandIcon=root.Q<VurstBrandMark>("brand-icon");
            if(brandIcon==null){Fail("VURST header icon missing.");yield break;}
            bool wheelAccess=false;
            for(int tab=0;tab<6;tab++)
            {
                studio.SelectTab(tab);
                for(int j=0;j<6;j++)
                {
                    var page=root.Q<VisualElement>("studio-page-"+j);
                    if(page==null||page.style.display.value!=(tab==j?DisplayStyle.Flex:DisplayStyle.None))
                    {Fail("Studio tab visibility failed.");yield break;}
                }
                for(int j=0;j<3;j++)yield return new WaitForEndOfFrame();
                var scroll=root.Q<ScrollView>("studio-page-"+tab);
                if(scroll==null||scroll.horizontalScrollerVisibility!=ScrollerVisibility.Hidden||
                    scroll.verticalScrollerVisibility!=ScrollerVisibility.Hidden||scroll.mode!=ScrollViewMode.Vertical||
                    scroll.contentContainer.worldBound.xMax>scroll.contentViewport.worldBound.xMax+2)
                {Fail("Inspector scrollbar or horizontal overflow: tab "+tab);yield break;}
                float overflow=scroll.contentContainer.layout.height-scroll.contentViewport.layout.height;
                if(overflow>20){
                    scroll.scrollOffset=new Vector2(0,Mathf.Min(30,overflow));
                    yield return null;
                    if(scroll.scrollOffset.y<1||Mathf.Abs(scroll.scrollOffset.x)>1)
                    {Fail("Hidden scrollbar prevented vertical Inspector access.");yield break;}
                    scroll.scrollOffset=Vector2.zero;wheelAccess=true;
                }
            }
            studio.SelectTab(1);
            var historyBaseline=studio.SnapshotSettings();
            var historyExample=studio.SnapshotSettings();
            historyExample.avatarPath="C:/fixtures/"+new string('L',120)+".vrm";
            historyExample.avatarHistory=new[]{historyExample.avatarPath,"C:/fixtures/Second.vrm","C:/fixtures/second.vrm","invalid.txt"};
            studio.RestoreSettings(historyExample);
            for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
            var vrmPicker=root.Q<Button>("vrm-history-load");
            var vrmName=root.Q<Label>("vrm-file-name");
            if(vrmPicker==null||vrmName==null||vrmName.text.Contains("/")||vrmName.text.Length!=124||
                vrmPicker.worldBound.xMax>inspector.worldBound.xMax||vrmName.worldBound.xMax>vrmPicker.worldBound.xMax||
                root.Query<Button>("vrm-history-load").ToList().Count!=2||
                !vrmPicker.ClassListContains("selected")||studio.SnapshotSettings().avatarHistory.Length!=2)
            {Fail("VRM history layout, migration or case-insensitive deduplication failed.");yield break;}
            studio.RemoveAvatarHistory("C:/fixtures/Second.vrm");
            studio.RemoveAvatarHistory(historyExample.avatarPath);
            if(studio.SnapshotSettings().avatarHistory.Length!=1)
            {Fail("History removal removed the current avatar or failed to remove an inactive entry.");yield break;}
            studio.RestoreSettings(historyBaseline);
            Debug.Log("VURST_INSPECTOR_LAYOUT_PASS: header mark, hidden scrollbars, no horizontal overflow, compact long filename, vertical access="+wheelAccess);
            studio.SelectTab(3);yield return null;
            var fovAuto=root.Q<Toggle>("fov-auto-toggle");
            var fovH=root.Q<FloatField>("physical-horizontal-fov");
            if(fovAuto==null||!fovAuto.value||fovH==null||!fovH.enabledSelf)
            {Fail("Native FOV fallback is not available with capture off.");yield break;}
            fovH.value=85;
            fovAuto.value=false;fovAuto.value=true;
            if(Math.Abs(fovH.value-85)>.01f||!fovH.enabledSelf)
            {Fail("Manual FOV was lost when intrinsics are absent.");yield break;}
            var nativeIntrinsics=new Vurst.Camera.CameraIntrinsics(640,480,400,420,319.5f,239.5f,Vurst.Camera.CameraIntrinsicsSource.Sample);
            studio.ApplyCameraIntrinsics(nativeIntrinsics);
            if(Math.Abs(fovH.value-nativeIntrinsics.HorizontalFov)>.01f||fovH.enabledSelf)
            {Fail("Camera intrinsics did not populate/lock physical FOV.");yield break;}
            studio.ApplyCameraIntrinsics(null);
            if(Math.Abs(fovH.value-85)>.01f||!fovH.enabledSelf)
            {Fail("Manual FOV fallback was not restored after loss of metadata.");yield break;}
            Debug.Log("VURST_CAMERA_INTRINSICS_UI_PASS: optional measured FOV and manual fallback");
            var physical=root.Q<VisualElement>("physical-camera-viewport");
            if(physical==null||physical.style.display.value!=DisplayStyle.Flex||!studio.CalibrationPreviewTexture||
                studio.CalibrationPreviewTexture==rig.Camera.targetTexture||sender.sourceTexture!=rig.Camera.targetTexture)
            {Fail("Physical camera authoring view is not isolated from output.");yield break;}
            var comparisonPanel=root.Q<VisualElement>("calibration-comparison-panel");
            var comparisonImage=root.Q<Image>("calibration-comparison-image");
            var comparison=studio.CalibrationViewport;
            var compareTarget=comparison.ComparisonTexture;
            if(comparisonPanel==null||comparisonPanel.style.display.value!=DisplayStyle.Flex||
                comparisonImage?.image!=compareTarget||compareTarget==rig.Camera.targetTexture||
                compareTarget==studio.CalibrationPreviewTexture||studio.LatestCameraFrame!=null)
            {Fail("Physical comparison UI or target isolation failed.");yield break;}
            var compareFrame=new CameraFrame(640,360,90,false,999,Time.realtimeSinceStartupAsDouble,new byte[640*360*4]);
            studio.UpdatePreviewFrame(compareFrame,true);
            var raw=root.Q(className:"camera-debug-image") as Image;
            for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
            var compareCam=comparison.ComparisonCamera;
            float hfov=fovH.value;
            var vfov=root.Q<FloatField>("physical-vertical-fov").value;
            if(!compareTarget.IsCreated()||Mathf.Abs((float)compareTarget.width/compareTarget.height-360f/640)>.01f||
                raw?.image==null||Mathf.Abs((float)raw.image.width/raw.image.height-360f/640)>.01f||
                Mathf.Abs(compareCam.projectionMatrix.m00-1/Mathf.Tan(hfov*.5f*Mathf.Deg2Rad))>.01f||
                Mathf.Abs(compareCam.projectionMatrix.m11-1/Mathf.Tan(vfov*.5f*Mathf.Deg2Rad))>.01f)
            {Fail("Comparison input aspect or independent calibrated FOV incorrect.");yield break;}
            var compareCube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var compareMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            compareMaterial.SetColor("_BaseColor",Color.red);
            compareCube.GetComponent<Renderer>().sharedMaterial=compareMaterial;
            compareCube.transform.position=compareCam.transform.position+compareCam.transform.forward*.6f;
            compareCube.transform.localScale=Vector3.one*.15f;
            for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
            var comparePixel=Read(compareTarget,compareTarget.width/2,compareTarget.height/2);
            if(comparePixel.r<.8f||comparePixel.g>.2f||sender.sourceTexture!=rig.Camera.targetTexture)
            {Fail("Physical camera render did not show the scene through calibrated pose.");yield break;}
            Destroy(compareCube);Destroy(compareMaterial);
            studio.SelectTab(2);yield return null;
            if(comparisonPanel.style.display.value!=DisplayStyle.None||raw.image!=null)
            {Fail("Comparison remained active outside calibration.");yield break;}
            Debug.Log("VURST_CALIBRATION_COMPARISON_PASS: upright input aspect, calibrated projection, actual render pixels, isolated output, tab visibility");
            // Synthetic camera and worker exercise the same matched preview path, without opening hardware.
            var previewState=new CameraLifecycleState{EmitFrames=true,ControlsEnabled=true};
            CameraSession MakePreviewCamera(int w,int h,int f)=>new CameraSession(new Vurst.Camera.CameraService(new CameraLifecycleDriver(previewState)));
            using(var previewSensing=new SensingSession(()=>new TrackingPreviewProvider()))
            {
                var previewToggle=root.Q<Toggle>("camera-debug-toggle");
                var overlayToggle=root.Q<Toggle>("tracking-preview-toggle");
                var overlay=root.Q<TrackingPreviewOverlay>("tracking-preview-overlay");
                var data=root.Q<Label>("tracking-preview-data");
                bool previousPreview=previewToggle.value;
                studio.InstallTestCamera(MakePreviewCamera(640,480,30),MakePreviewCamera);
                studio.InstallTestSensing(previewSensing,()=>true);
                try
                {
                    previewToggle.value=true;overlayToggle.value=true;
                    studio.ToggleCameraFromHeader();studio.ToggleTrackingFromHeader();
                    double until=Time.realtimeSinceStartupAsDouble+5;
                    while((overlay.Frame==null||overlay.ImageRect.width<1)&&Time.realtimeSinceStartupAsDouble<until)yield return null;
                    studio.SelectTab(3);yield return null;
                    double controlsDeadline=Time.realtimeSinceStartupAsDouble+3;
                    while(root.Q<IntegerField>("device-value-Exposure")==null&&Time.realtimeSinceStartupAsDouble<controlsDeadline)yield return null;
                    var deviceValue=root.Q<IntegerField>("device-value-Exposure");
                    var deviceApply=root.Q<Button>("device-apply-Exposure");
                    var deviceExpand=root.Q<Button>("device-expand-Exposure");
                    var deviceAuto=root.Q<Button>("device-auto-Exposure");
                    var deviceManual=root.Q<Button>("device-manual-Exposure");
                    var section=root.Query<Button>("inspector-section-toggle").ToList().Find(b=>
                        (string)b.userData=="studio-page-3:機器制御");
                    if(deviceValue==null||deviceApply==null||deviceExpand==null||deviceAuto==null||deviceManual==null||section==null||previewState.ControlWrites!=0)
                    {Fail("Calibration device controls capability discovery or write-free startup failed.");yield break;}
                    void Click(Button button){using var submit=NavigationSubmitEvent.GetPooled();submit.target=button;button.SendEvent(submit);}
                    var content=section.parent.parent.Q("inspector-section-content");
                    Click(section);
                    if(content.style.display.value!=DisplayStyle.None||Array.IndexOf(studio.SnapshotSettings().collapsedSections,(string)section.userData)<0)
                    {Fail("Inspector section did not collapse or persist.");yield break;}
                    Click(section);
                    if(content.style.display.value!=DisplayStyle.Flex)
                    {Fail("Inspector section did not expand.");yield break;}
                    Click(deviceExpand);yield return null;
                    Click(deviceAuto);
                    if(previewState.ControlWrites!=0||deviceValue.enabledSelf)
                    {Fail("Auto mode should disable manual value without writing before Apply.");yield break;}
                    Click(deviceApply);
                    if(previewState.ControlWrites!=1||previewState.ControlMode!=Vurst.Camera.CameraControlMode.Auto)
                    {Fail("Explicit Auto Apply did not reach synthetic provider.");yield break;}
                    Click(deviceManual);deviceValue.value=7;yield return null;
                    if(previewState.ControlWrites!=1){Fail("Editing a device value wrote before Apply.");yield break;}
                    Click(deviceApply);
                    if(previewState.ControlWrites!=2||previewState.ControlValue!=7||previewState.ControlMode!=Vurst.Camera.CameraControlMode.Manual)
                    {Fail("Explicit manual Apply did not reach synthetic provider.");yield break;}
                    Click(deviceExpand);
                    Debug.Log("VURST_DEVICE_UI_PASS: calibration section collapse/state, supported auto/manual, explicit Apply");
                    studio.SelectTab(2);yield return null;
                    until=Time.realtimeSinceStartupAsDouble+5;
                    while((overlay.Frame==null||overlay.ImageRect.width<1)&&Time.realtimeSinceStartupAsDouble<until)yield return null;
                    var detected=previewSensing.Latest;
                    if(detected?.Source==null||overlay.Frame==null||
                        detected.Source.Sequence!=detected.Frame.Sequence||detected.Source.TimestampSeconds!=detected.Frame.TimestampSeconds||
                        overlay.Frame.FaceLandmarks.Count!=3||overlay.Frame.Hands.Count!=1||
                        raw.image==null||Mathf.Abs((float)raw.image.width/raw.image.height-.75f)>.01f||
                        data.style.display.value!=DisplayStyle.Flex||!data.text.Contains("頭部")||!data.text.Contains("3"))
                    {Fail("Tracking preview did not display matched rotated source and applied values.");yield break;}
                    if(!TrackingPreviewOverlay.TryProject(overlay.ImageRect,new SensingPoint(.5f,.5f,0),out var markerCenter)||
                        Vector2.Distance(markerCenter,overlay.ImageRect.center)>.01f||
                        TrackingPreviewOverlay.TryProject(overlay.ImageRect,new SensingPoint(-.1f,.5f,0),out _))
                    {Fail("Tracking landmark letterbox transform failed.");yield break;}
                    // Render actual UI geometry to a transient offscreen panel. No real camera pixels.
                    var panel=ui.panelSettings;var original=panel.targetTexture;
                    var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);target.Create();
                    panel.targetTexture=target;
                    try
                    {
                        for(int i=0;i<5;i++)yield return new WaitForEndOfFrame();
                        var local=overlay.ImageRect.center;var logical=overlay.LocalToWorld(local);
                        var pixel=new Vector2(logical.x*target.width/root.worldBound.width,logical.y*target.height/root.worldBound.height);
                        bool found=false;
                        for(int x=-2;x<=2&&!found;x++)for(int y=-2;y<=2&&!found;y++)
                        {
                            var color=Read(target,Mathf.Clamp(Mathf.RoundToInt(pixel.x)+x,0,target.width-1),
                                Mathf.Clamp(target.height-1-Mathf.RoundToInt(pixel.y)+y,0,target.height-1));
                            found=color.g>.55f&&color.b>.4f&&color.r<.5f;
                        }
                        var args=Environment.GetCommandLineArgs();int previewDir=Array.IndexOf(args,"-vurst-overlay-preview-dir");
                        if(previewDir>=0&&previewDir+1<args.Length){
                            System.IO.Directory.CreateDirectory(args[previewDir+1]);
                            var old=RenderTexture.active;RenderTexture.active=target;
                            var image=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
                            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();RenderTexture.active=old;
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(args[previewDir+1],"tracking.png"),image.EncodeToPNG());Destroy(image);
                        }
                        Debug.Log($"VURST_TRACKING_PREVIEW_BOUNDS root={root.worldBound} overlay={overlay.worldBound} image={overlay.ImageRect} pixel={pixel} target={target.width}x{target.height}");
                        if(!found){Fail("Tracking overlay landmark did not render over matched preview.");yield break;}
                    }
                    finally{panel.targetTexture=original;target.Release();Destroy(target);}
                    detected=previewSensing.Latest;
                    if(studio.TryShowTrackingPreview(detected,default,detected.Frame.TimestampSeconds+1)||overlay.Frame!=null)
                    {Fail("Stale tracking result remained visible.");yield break;}
                    yield return null;
                    overlayToggle.value=false;
                    if(overlay.Frame!=null||data.style.display.value!=DisplayStyle.None)
                    {Fail("Tracking preview toggle did not clear overlay.");yield break;}
                    overlayToggle.value=true;yield return null;
                    studio.SelectTab(3);yield return null;
                    if(overlay.Frame!=null||data.style.display.value!=DisplayStyle.None||sender.sourceTexture!=rig.Camera.targetTexture)
                    {Fail("Tracking overlay leaked into calibration or changed Spout target.");yield break;}
                    studio.SelectTab(2);yield return null;
                    var cropEdit=root.Q<Button>("crop-edit");cropEdit.Focus();yield return null;
                    using(var submit=NavigationSubmitEvent.GetPooled()){submit.target=cropEdit;cropEdit.SendEvent(submit);}
                    if(overlay.Frame!=null||overlayToggle.style.display.value!=DisplayStyle.None)
                    {Fail("Tracking overlay interfered with crop editing.");yield break;}
                    using(var submit=NavigationSubmitEvent.GetPooled()){submit.target=cropEdit;cropEdit.SendEvent(submit);}
                    studio.ToggleTrackingFromHeader();
                    if(overlay.Frame!=null||data.style.display.value!=DisplayStyle.None)
                    {Fail("Tracking stop retained overlay data.");yield break;}
                    Debug.Log("VURST_TRACKING_PREVIEW_PASS: matched rotated source, face and hand points, applied values, rendered pixels, stale/stop/toggle/tab isolation");
                }
                finally
                {
                    studio.ToggleCameraFromHeader();previewSensing.Stop();
                    System.Threading.SpinWait.SpinUntil(()=>!previewSensing.IsStopping,3000);
                    studio.InstallTestSensing(null,null);
                    previewState.Busy=false;studio.InstallTestCamera(new CameraSession(),(w,h,f)=>new CameraSession(w,h,f));
                    previewToggle.value=previousPreview;
                }
            }

            // Exercise the same UI event paths as editable fields and keyboard commands.
            studio.SelectTab(3);
            for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
            var previewBounds=physical.parent.worldBound;
            if(physical.worldBound.height<80||comparisonPanel.worldBound.height<80||
                comparisonPanel.worldBound.yMax>previewBounds.yMax+2)
            {Fail($"Calibration layout overflow: viewer={physical.worldBound.height}, comparison={comparisonPanel.worldBound.height}, bottom={comparisonPanel.worldBound.yMax}, limit={previewBounds.yMax}");yield break;}
            Debug.Log($"VURST_COMPARISON_LAYOUT_PASS: {Screen.width}x{Screen.height}; both comparison and placement views inside preview bounds");
            float priorFov=fovH.value;fovH.value=priorFov+5;
            VisualElement keyTarget=physical;
            keyTarget.Focus();yield return null;
            void Key(KeyCode code,EventModifiers modifiers=EventModifiers.None){
                using var ev=KeyDownEvent.GetPooled('\0',code,modifiers);
                ev.target=keyTarget;keyTarget.SendEvent(ev);
            }
            Key(KeyCode.E);
            if(!physical.Q<Button>("calibration-rotate").ClassListContains("selected"))
            {Fail("Physical E shortcut failed.");yield break;}
            Key(KeyCode.W);
            if(!physical.Q<Button>("calibration-move").ClassListContains("selected"))
            {Fail("Physical W shortcut failed.");yield break;}
            Key(KeyCode.Z,EventModifiers.Control);
            if(Mathf.Abs(fovH.value-priorFov)>.01f){Fail("Ctrl+Z shortcut failed.");yield break;}
            Key(KeyCode.Z,EventModifiers.Control|EventModifiers.Shift);
            if(Mathf.Abs(fovH.value-priorFov-5)>.01f)
            {Fail("Calibration field undo/redo failed.");yield break;}
            studio.SelectTab(0);
            keyTarget=root.Q(className:"viewport");keyTarget.Focus();yield return null;
            var priorPosition=rig.Position;
            studio.BeginEdit();rig.Pan(new Vector2(40,20));rig.Pan(new Vector2(40,20));studio.EndEdit();
            var changedPosition=rig.Position;
            Key(KeyCode.Z,EventModifiers.Control);
            if(Vector3.Distance(priorPosition,changedPosition)<.01f||Vector3.Distance(priorPosition,rig.Position)>.001f)
            {Fail("Grouped drag undo failed.");yield break;}
            Key(KeyCode.Y,EventModifiers.Control);
            if(Vector3.Distance(changedPosition,rig.Position)>.001f)
            {Fail("Grouped drag undo/redo failed.");yield break;}
            studio.UndoEdit();
            studio.SelectTab(3);fovH.value=priorFov;
            if(studio.UndoEdit(true)){Fail("Redo branch was not cleared after fresh edit.");yield break;}
            studio.SelectTab(2);
            Debug.Log("VURST_EDIT_HISTORY_PASS: field undo/redo, grouped drag, redo invalidation");
            // A panned view still orbits around the subject, without changing its screen offset.
            var anchor=new Vector3(0,.92f,0);
            rig.Pan(new Vector2(80,35));
            var initialLocal=Quaternion.Inverse(rig.Rotation)*(anchor-rig.Position);
            rig.OrbitAround(new Vector2(90,20),anchor);
            if(Vector3.Distance(initialLocal,Quaternion.Inverse(rig.Rotation)*(anchor-rig.Position))>.001f)
            {Fail("Target-centered orbit changed subject framing.");yield break;}
            rig.ResetPose();
            studio.SelectTab(0);keyTarget=root.Q(className:"viewport");keyTarget.Focus();yield return null;
            rig.Pan(new Vector2(140,100));Key(KeyCode.F);
            if(Vector3.Distance(rig.Focus,new Vector3(0,.92f,0))>.001f)
            {Fail("Scene F did not frame the avatar reference.");yield break;}
            var frameTool=keyTarget.Q<Button>("scene-frame");var resetTool=keyTarget.Q<Button>("scene-reset");
            bool CompactTool(Button button,string key)
            {
                return button!=null&&button.Q("scene-tool-icon")!=null&&button.Q<Label>("scene-tool-key")?.text==key&&
                    !string.IsNullOrEmpty(button.tooltip)&&button.worldBound.width>=28&&button.worldBound.width<=38;
            }
            if(!CompactTool(frameTool,"F")||!CompactTool(resetTool,null)||
                keyTarget.Q("scene-tool-bar").Query<Button>().ToList().Count!=2)
            {Fail("Scene toolbar must contain only focus and reset.");yield break;}
            rig.Pan(new Vector2(80,30));
            resetTool.Focus();yield return null;
            using(var submit=NavigationSubmitEvent.GetPooled()){submit.target=resetTool;resetTool.SendEvent(submit);}
            if(Vector3.Distance(rig.Focus,anchor)>.001f||Mathf.Abs(rig.Distance-3.35f)>.001f)
            {Fail("Scene reset button did not restore the default view.");yield break;}
            keyTarget.Focus();yield return null;
            // Exercise right and Alt-left drags in both projections using UI events.
            void OrbitDrag(VisualElement view,int button,bool alt=false)
            {
                var start=view.worldBound.center;
                var end=start+new Vector2(60,20);
                var modifiers=alt?EventModifiers.Alt:EventModifiers.None;
                var evt=new Event{type=EventType.MouseDown,button=button,mousePosition=start,modifiers=modifiers};
                using(var pointerEvent=PointerDownEvent.GetPooled(evt)){pointerEvent.target=view;view.SendEvent(pointerEvent);}
                var drag=new Event{type=EventType.MouseDrag,button=button,mousePosition=end,delta=end-start,modifiers=modifiers};
                using(var pointerEvent=PointerMoveEvent.GetPooled(drag)){pointerEvent.target=view;view.SendEvent(pointerEvent);}
                var up=new Event{type=EventType.MouseUp,button=button,mousePosition=end,modifiers=modifiers};
                using(var pointerEvent=PointerUpEvent.GetPooled(up)){pointerEvent.target=view;view.SendEvent(pointerEvent);}
            }
            Key(KeyCode.Q);Key(KeyCode.E);Key(KeyCode.W);
            foreach(int button in new[]{0,2})
            {
                var beforeRotation=rig.Rotation;var beforePosition=rig.Position;
                OrbitDrag(keyTarget,button);
                if(Quaternion.Angle(beforeRotation,rig.Rotation)>.001f||
                    Vector3.Distance(beforePosition,rig.Position)<.01f||!studio.UndoEdit())
                {Fail("Scene direct pan after obsolete shortcuts failed.");yield break;}
            }
            var beforeZoom=rig.Distance;var beforeZoomRotation=rig.Rotation;
            OrbitDrag(keyTarget,1,true);
            if(Mathf.Abs(rig.Distance-beforeZoom)<.01f||Quaternion.Angle(beforeZoomRotation,rig.Rotation)>.001f||!studio.UndoEdit())
            {Fail("Scene Alt-right zoom failed.");yield break;}
            Debug.Log("VURST_SCENE_TOOLBAR_PASS: focus and reset only, direct pan/zoom without modes");
            foreach(bool ortho in new[]{false,true})
            {
                rig.Orthographic=ortho;
                foreach(int button in new[]{1,0})
                {
                    rig.Pan(new Vector2(32,18));
                    var previousRotation=rig.Rotation;var previousPosition=rig.Position;
                    var previousLocal=Quaternion.Inverse(previousRotation)*(anchor-previousPosition);
                    OrbitDrag(keyTarget,button,button==0);
                    if(Quaternion.Angle(previousRotation,rig.Rotation)<5||
                        Vector3.Distance(previousLocal,Quaternion.Inverse(rig.Rotation)*(anchor-rig.Position))>.001f||
                        !studio.UndoEdit()||Vector3.Distance(previousPosition,rig.Position)>.001f)
                    {Fail("Scene orbit input, stable target or undo failed.");yield break;}
                }
            }
            rig.ResetPose();
            Debug.Log("VURST_SCENE_ORBIT_PASS: perspective and orthographic right/Alt-left orbit, panned subject framing, undo");
            var sceneAxes=keyTarget.Q<SceneOrientationGizmo>("scene-orientation-gizmo");
            if(sceneAxes==null){Fail("Scene orientation widget missing.");yield break;}
            bool OverlayFits(VisualElement view,SceneOrientationGizmo axes)
            {
                var bar=view.Q("scene-tool-bar");
                if(bar==null||axes.Q<Button>("scene-projection-toggle")==null)return false;
                var b=bar.worldBound;var a=axes.worldBound;var v=view.worldBound;
                return b.xMin>=v.xMin&&b.yMin>=v.yMin&&b.xMax<=a.xMin+1&&b.yMax<=v.yMax&&
                    a.xMax<=v.xMax+1&&a.yMax<=v.yMax+1;
            }
            if(!OverlayFits(keyTarget,sceneAxes)){Fail("Scene toolbar overlaps or clips orientation gizmo.");yield break;}
            for(int i=0;i<6;i++)if(sceneAxes.HitAxis(sceneAxes.Endpoint(i))!=i)
            {Fail("Scene direction axis hit target is ambiguous.");yield break;}

            float originalYaw=rig.Yaw,originalPitch=rig.Pitch;
            rig.Yaw=45;rig.Pitch=0;sceneAxes.Refresh();
            for(int i=0;i<6;i++)if(sceneAxes.HitAxis(sceneAxes.Endpoint(i))!=i)
            {Fail("Overlapping projected axes cannot be selected.");yield break;}
            rig.Yaw=originalYaw;rig.Pitch=originalPitch;sceneAxes.Refresh();
            sceneAxes.SelectAxis(0);sceneAxes.ToggleProjection();
            if(!rig.Orthographic||Quaternion.Angle(rig.Rotation,Quaternion.Euler(0,-90,0))>.01f||
                !studio.UndoEdit()||rig.Orthographic||!studio.UndoEdit())
            {Fail("Scene axis snap, projection or undo failed.");yield break;}
            rig.ResetPose();
            studio.SelectTab(3);yield return null;
            var originalCalibratedPosition=comparison.ComparisonCamera.transform.position;
            var originalViewRotation=comparison.ViewRotation;
            keyTarget=physical;keyTarget.Focus();yield return null;Key(KeyCode.Q);
            if(!physical.Q<Button>("calibration-hand").ClassListContains("selected"))
            {Fail("Calibration Q did not choose hand navigation.");yield break;}
            Key(KeyCode.F);
            for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
            if(Vector3.Distance(originalCalibratedPosition,comparison.ComparisonCamera.transform.position)>.001f||
                Quaternion.Angle(originalViewRotation,comparison.ViewRotation)>.001f)
            {Fail("Calibration focus altered the placed camera or viewing angle.");yield break;}
            var calibrationAxes=physical.Q<SceneOrientationGizmo>("scene-orientation-gizmo");
            if(calibrationAxes==null){Fail("Calibration orientation widget missing.");yield break;}
            if(!OverlayFits(physical,calibrationAxes)){Fail("Calibration toolbar overlaps or clips orientation gizmo.");yield break;}
            for(int i=0;i<6;i++)if(calibrationAxes.HitAxis(calibrationAxes.Endpoint(i))!=i)
            {Fail("Calibration direction axis hit target is ambiguous.");yield break;}

            if(!CompactTool(physical.Q<Button>("calibration-hand"),"Q")||!CompactTool(physical.Q<Button>("calibration-frame"),"F")||
                !CompactTool(physical.Q<Button>("calibration-move"),"W")||!CompactTool(physical.Q<Button>("calibration-rotate"),"E"))
            {Fail("Calibration icon or shortcut badge missing.");yield break;}
            foreach(bool ortho in new[]{false,true})
            {
                if(ortho)calibrationAxes.ToggleProjection();
                var calibrationAnchor=comparison.OrbitAnchor;
                var beforeRotation=comparison.ViewRotation;
                var beforeLocal=Quaternion.Inverse(beforeRotation)*(calibrationAnchor-comparison.ViewPosition);
                OrbitDrag(physical,1);
                if(Quaternion.Angle(beforeRotation,comparison.ViewRotation)<5||
                    Vector3.Distance(beforeLocal,Quaternion.Inverse(comparison.ViewRotation)*(calibrationAnchor-comparison.ViewPosition))>.001f)
                {Fail("Calibration right drag did not orbit around placement.");yield break;}
            }
            calibrationAxes.SelectAxis(1);
            for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
            if(Quaternion.Angle(comparison.ViewRotation,Quaternion.Euler(90,0,0))>.01f||
                Vector3.Distance(originalCalibratedPosition,comparison.ComparisonCamera.transform.position)>.001f||
                comparison.ComparisonCamera.orthographic||rig.Orthographic)
            {Fail("Calibration orientation widget altered another camera.");yield break;}
            comparison.ResetView();
            Debug.Log("VURST_SCENE_OVERLAY_PASS: shared toolbar layout, clear projection command, six direction hit targets");
            // Optional visual proof from synthetic scene only, before any user model is loaded.
            var previewArgs=Environment.GetCommandLineArgs();
            int overlayPreviewIndex=Array.IndexOf(previewArgs,"-vurst-overlay-preview-dir");
            if(overlayPreviewIndex>=0&&overlayPreviewIndex+1<previewArgs.Length)
            {
                string dir=previewArgs[overlayPreviewIndex+1];System.IO.Directory.CreateDirectory(dir);
                var overlayMarker=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                var previewMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                previewMaterial.SetColor("_BaseColor",new Color(.42f,.48f,.54f,1));
                overlayMarker.GetComponent<Renderer>().sharedMaterial=previewMaterial;
                overlayMarker.transform.position=new Vector3(0,.9f,0);
                overlayMarker.transform.localScale=new Vector3(.66f,.85f,.5f);
                for(int i=0;i<4;i++)yield return new WaitForEndOfFrame();
                // Batch-mode back buffers are not presented; render the actual UI panel to a local RT.
                var panelSettings=ui.panelSettings;var originalTarget=panelSettings.targetTexture;
                var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);target.Create();
                panelSettings.targetTexture=target;
                void CaptureOverlay(string name){
                    var oldTarget=RenderTexture.active;RenderTexture.active=target;
                    var image=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
                    image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();RenderTexture.active=oldTarget;
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir,name),image.EncodeToPNG());Destroy(image);
                }
                for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
                CaptureOverlay("calibration.png");studio.SelectTab(0);
                for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
                CaptureOverlay("scene.png");
                ClickSettings(appInfo);ClickSettings(root.Q<Button>("settings-about-tab"));
                for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
                CaptureOverlay("settings-about.png");ClickSettings(noticeTab);
                for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
                CaptureOverlay("settings-notice.png");ClickSettings(closeInfo);
                studio.SelectTab(1);
                var previewBaseline=studio.SnapshotSettings();var previewHistory=studio.SnapshotSettings();
                previewHistory.avatarPath="C:/fixtures/SampleAvatar.vrm";
                previewHistory.avatarHistory=new[]{"C:/fixtures/SampleAvatar.vrm","C:/fixtures/SecondAvatar.vrm","C:/fixtures/ThirdAvatar.vrm"};
                studio.RestoreSettings(previewHistory);
                for(int i=0;i<8;i++)yield return new WaitForEndOfFrame();
                CaptureOverlay("avatar.png");studio.RestoreSettings(previewBaseline);
                panelSettings.targetTexture=originalTarget;
                Destroy(target);Destroy(overlayMarker);Destroy(previewMaterial);
                yield return null;
            }
            studio.SelectTab(2);
            Debug.Log("VURST_SCENE_NAVIGATION_PASS: target-centered orbit, calibration Q/W/E and F, axis snap, projection, independent calibration");

            var knownCamera=new Vector3(.1f,1.6f,.7f);
            var knownRotation=Quaternion.Euler(-9,180,0);
            var eye1=new Vector3(-.035f,1.5f,0);var eye2=new Vector3(.035f,1.5f,0);
            Vector2 ProjectEye(Vector3 eye){
                var rel=Quaternion.Inverse(knownRotation)*(eye-knownCamera);
                return new Vector2(.5f+.5f*rel.x/(rel.z*Mathf.Tan(35*Mathf.Deg2Rad)),.5f-.5f*rel.y/(rel.z*Mathf.Tan(21.5f*Mathf.Deg2Rad)));
            }
            if(!PhysicalCameraViewport.TryFitEyeRays(eye1,eye2,ProjectEye(eye1),ProjectEye(eye2),knownRotation,70,43,out var fit)||
                Vector3.Distance(fit,knownCamera)>.002f||
                PhysicalCameraViewport.TryFitEyeRays(eye1,eye2,Vector2.one*.5f,Vector2.one*.5f,knownRotation,70,43,out _))
            {Fail("Eye-ray framing estimation failed.");yield break;}
            Debug.Log("VURST_CALIBRATION_ESTIMATE_PASS: recover synthetic camera translation, reject degenerate landmarks");
            var cropWidth=root.Q<FloatField>("crop-field-2");
            if(cropWidth==null){Fail("Crop control missing.");yield break;}
            cropWidth.value=50;
            if(Math.Abs(studio.CropBounds.width-.5f)>.01f)
            {Fail("Crop control not connected.");yield break;}
            if(!studio.UndoEdit()||studio.CropBounds!=new Rect(0,0,1,1)||!studio.UndoEdit(true)||Mathf.Abs(studio.CropBounds.width-.5f)>.01f)
            {Fail("Crop undo/redo failed.");yield break;}
            cropWidth.value=100;
            if(studio.CropBounds!=new Rect(0,0,1,1))
            {Fail("Crop full-frame reset failed.");yield break;}
            var contextButton=root.Query<Button>("context-help").ToList()[0];
            studio.ContextHelp.Show(contextButton,"Test Tip",true);
            if(!studio.ContextHelp.Visible){Fail("Context help did not open.");yield break;}
            studio.SelectTab(0);
            if(studio.ContextHelp.Visible||physical.style.display.value!=DisplayStyle.None)
            {Fail("Context help or physical authoring view remained visible.");yield break;}
            Debug.Log("VURST_CALIBRATION_VIEW_PASS: independent target, crop fields, contextual help");
            var startPosition=rig.Position;
            rig.Orbit(new Vector2(80,20));rig.Pan(new Vector2(20,10));rig.Zoom(-.1f);
            if(Vector3.Distance(rig.Position,startPosition)<.2f||rig.Distance>=3.35f)
            {Fail("Virtual camera gizmo transformation failed.");yield break;}
            rig.ResetPose();
            if(Vector3.Distance(rig.Position,startPosition)>.001f||Quaternion.Angle(default(FacePose).Rotation,Quaternion.identity)>.01f)
            {Fail("Virtual camera or default face reset failed.");yield break;}
            Debug.Log("VURST_STUDIO_UI_PASS: LINE Seed JP, icons, six tabs, contextual help, virtual camera controls");
            var cameraToggle = ui.rootVisualElement.Q<Toggle>("camera-input-toggle");
            if (cameraToggle == null || cameraToggle.value ||
                FindFirstObjectByType<StudioUI>().LatestCameraFrame != null)
            { Fail("Camera input must remain off until explicitly enabled."); yield break; }
            var firstDevices=new[]{new CameraDevice("a","A"),new CameraDevice("b","B")};
            var reordered=new[]{new CameraDevice("b","B"),new CameraDevice("a","A")};
            if(CameraDeviceSelection.SameList(firstDevices,reordered)||!CameraDeviceSelection.SameList(firstDevices,firstDevices)||
               CameraDeviceSelection.PreferredIndex(reordered,"a")!=1||CameraDeviceSelection.PreferredIndex(new CameraDevice[0],"a")!=-1)
            {Fail("Camera device refresh selection failed.");yield break;}
            if(!VrmFilePicker.ValidateLayout()){Fail("Native file picker layout is invalid.");yield break;}
            if(!CameraInputCropValidation.ValidateSynthetic()){Fail("Camera crop orientation or cache failed.");yield break;}
            if(!CropDragGeometry.ValidateSynthetic()){Fail("Crop drag handles, move, resize or bounds failed.");yield break;}
            Debug.Log("VURST_CROP_DRAG_PASS: eight handles, move, resize, redraw and boundaries");
            var debugToggle=ui.rootVisualElement.Q<Toggle>("camera-debug-toggle");
            if(debugToggle==null||debugToggle.value){Fail("Camera debug must be off by default.");yield break;}
            var marker=new byte[24];
            for(int i=0;i<6;i++){marker[i*4]=(byte)(i+1);marker[i*4+3]=255;}
            var corrected=new byte[24];
            CameraDebugPreview.CopyUpright(new CameraFrame(2,3,90,false,0,0,marker),corrected);
            byte[] expected={2,4,6,1,3,5};
            for(int i=0;i<6;i++)if(corrected[i*4]!=expected[i]){Fail("Camera preview orientation incorrect.");yield break;}
            using(var debugPreview=new CameraDebugPreview())
            {
                for(int i=0;i<6;i++)marker[i*4]=(byte)((i+1)*36);
                debugPreview.UpdateFrame(new CameraFrame(2,3,90,false,0,0,marker));
                var gpu=debugPreview.Texture as RenderTexture;
                if(!gpu){Fail("GPU preview shader unavailable.");yield break;}
                var old=RenderTexture.active;RenderTexture.active=gpu;
                var readback=new Texture2D(3,2,TextureFormat.RGBA32,false);
                readback.ReadPixels(new Rect(0,0,3,2),0,0);readback.Apply();
                RenderTexture.active=old;
                var gpuPixels=readback.GetPixels32();Destroy(readback);
                for(int i=0;i<6;i++)if(Mathf.Abs(gpuPixels[i].r-expected[i]*36)>4)
                {Fail("GPU preview orientation or color incorrect: "+i+" value "+gpuPixels[i].r);yield break;}
            }
            Debug.Log("VURST_CAMERA_DEBUG_PASS: native layout, default off, CPU and GPU rotated pixels");
            var trackingToggle=ui.rootVisualElement.Q<Toggle>("tracking-toggle");
            if(trackingToggle==null||trackingToggle.value){Fail("Tracking must be off by default.");yield break;}
            var points=new SensingPoint[478];
            points[33]=new SensingPoint(.3f,.4f,0);points[263]=new SensingPoint(.7f,.5f,0);
            var synthetic=new SensingFrame(1,0,points,new System.Collections.Generic.Dictionary<string,float>{
                ["jawOpen"]=.6f,["eyeBlinkLeft"]=.4f,["eyeBlinkRight"]=.2f,["mouthSmileLeft"]=.8f,["mouthSmileRight"]=.4f},null);
            var pose=FacePose.From(new SensingSample(synthetic,4f/3f));
            if(Mathf.Abs(pose.Jaw-.6f)>.001f||Mathf.Abs(pose.BlinkLeft-.4f)>.001f||pose.Roll>=0||FacePose.From(null).Jaw!=0)
            {Fail("Face pose mapping failed.");yield break;}
            var smileLeftKey=ExpressionKey.CreateCustom("mouthSmileLeft");var smileRightKey=ExpressionKey.CreateCustom("mouthSmileRight");
            var smileWeights=new System.Collections.Generic.Dictionary<ExpressionKey,float>{{smileLeftKey,0},{smileRightKey,0},{ExpressionKey.Happy,0}};
            if(!AvatarSession.ApplySmile(smileWeights,pose,(k,v)=>smileWeights[k]=v)||Mathf.Abs(smileWeights[smileLeftKey]-.8f)>.001f||
                Mathf.Abs(smileWeights[smileRightKey]-.4f)>.001f||smileWeights[ExpressionKey.Happy]!=0)
            {Fail("Independent mouth-corner expression mapping failed.");yield break;}
            AvatarSession.ApplySmile(smileWeights,pose.WithChannels(true,true,true,false),(k,v)=>smileWeights[k]=v);
            if(smileWeights[smileLeftKey]!=0||smileWeights[smileRightKey]!=0)
            {Fail("Disabled smile channel retained expression.");yield break;}
            smileWeights.Remove(smileLeftKey);smileWeights.Remove(smileRightKey);
            if(AvatarSession.ApplySmile(smileWeights,pose,(k,v)=>smileWeights[k]=v)||smileWeights[ExpressionKey.Happy]!=0)
            {Fail("Whole-face Happy must not substitute for mouth-corner shape.");yield break;}
            var smileMesh=new Mesh();smileMesh.vertices=new[]{new Vector3(-1,0,0),Vector3.zero,new Vector3(1,0,0)};
            smileMesh.triangles=new[]{0,1,2};
            var smileDelta=new[]{Vector3.up,Vector3.up,Vector3.up};
            smileMesh.AddBlendShapeFrame("testJoy",100,smileDelta,new Vector3[3],new Vector3[3]);
            if(!SmileShapeRig.TrySplit(smileMesh,0,Vector3.left,out var leftShape,out var rightShape))
            {Fail("Runtime mouth shape split failed.");yield break;}
            var splitLeft=new Vector3[3];var splitRight=new Vector3[3];
            smileMesh.GetBlendShapeFrameVertices(leftShape,0,splitLeft,new Vector3[3],new Vector3[3]);
            smileMesh.GetBlendShapeFrameVertices(rightShape,0,splitRight,new Vector3[3],new Vector3[3]);
            if(splitLeft[0].y<.99f||splitRight[2].y<.99f||Mathf.Abs(splitLeft[1].y-.5f)>.001f||
                Vector3.Distance(splitLeft[1]+splitRight[1],smileDelta[1])>.001f)
            {Fail("Split smile weights did not preserve the original deltas.");yield break;}
            Destroy(smileMesh);
            var adjustment=new CameraImageAdjustments();
            var inputFrame=new CameraFrame(2,1,90,true,555,1,new byte[]{32,96,192,255,32,96,192,128});
            if(!ReferenceEquals(adjustment.Apply(inputFrame),inputFrame))
            {Fail("Neutral image adjustment must be zero-copy.");yield break;}
            adjustment.Set(new Vector4(.2f,1.1f,1.2f,0));
            var adjusted=adjustment.Apply(inputFrame);
            if(adjusted==inputFrame||!ReferenceEquals(adjustment.Apply(inputFrame),adjusted)||
                adjusted.Sequence!=inputFrame.Sequence||adjusted.TimestampSeconds!=inputFrame.TimestampSeconds||
                adjusted.RotationDegrees!=90||!adjusted.VerticallyMirrored||
                adjusted.Rgba[0]!=adjusted.Rgba[1]||adjusted.Rgba[1]!=adjusted.Rgba[2]||
                adjusted.Rgba[3]!=255||adjusted.Rgba[7]!=128||inputFrame.Rgba[0]!=32)
            {Fail("Color preprocessing, metadata, cache or immutability failed.");yield break;}
            adjustment.Set(CameraImageAdjustments.Neutral);
            if(!ReferenceEquals(adjustment.Apply(inputFrame),inputFrame))
            {Fail("Image adjustment reset failed.");yield break;}
            Debug.Log("VURST_INPUT_ADJUSTMENT_PASS: neutral zero-copy, color LUT, saturation, metadata, cache and reset");
            var measuredRotation=Quaternion.Euler(12,25,8);
            var measuredFrame=new SensingFrame(2,0,points,null,null,
                new SensingRotation(measuredRotation.x,measuredRotation.y,measuredRotation.z,measuredRotation.w),
                new SensingGaze(.4f,.3f),new SensingGaze(.4f,.3f));
            var measuredSample=new SensingSample(measuredFrame,4f/3f);
            var calibration=new CameraCalibration();
            var measuredPose=FacePose.From(measuredSample,calibration);
            if(!measuredPose.HasGaze||Quaternion.Angle(measuredPose.Rotation,Quaternion.identity)<20||Mathf.Abs(measuredPose.GazeDegrees.x+10)>.01f)
            {Fail("Measured head/gaze mapping failed.");yield break;}
            calibration.GazeGain=.5f;calibration.InvertGazeX=true;calibration.InvertGazeY=true;
            if(!calibration.TryGaze(measuredFrame,out var adjustedGaze)||Mathf.Abs(adjustedGaze.x-5)>.01f||Mathf.Abs(adjustedGaze.y+3)>.01f)
            {Fail("Gaze scale and axis inversion failed.");yield break;}
            calibration.GazeDeadZone=.45f;
            if(!calibration.TryGaze(measuredFrame,out var deadGaze)||deadGaze.sqrMagnitude>.0001f)
            {Fail("Gaze dead zone failed.");yield break;}
            calibration.GazeGain=1;calibration.GazeDeadZone=0;calibration.InvertGazeX=false;calibration.InvertGazeY=false;
            Debug.Log("VURST_SMILE_GAZE_PASS: smile channels, runtime shape split, no Happy fallback, gaze gain, inversion and dead zone");
            calibration.SetPlacement(12,60,-11,20,5,70,43,false);
            if(!calibration.CaptureNeutral(measuredFrame)||Quaternion.Angle(calibration.CorrectHead(measuredFrame.HeadRotation.Value),Quaternion.identity)>.1f||
                !calibration.TryGaze(measuredFrame,out var neutralGaze)||neutralGaze.sqrMagnitude>.01f)
            {Fail("Neutral camera calibration failed.");yield break;}
            Debug.Log("VURST_FACE_CHANNELS_PASS: 3D pose, gaze and neutral correction");
            // Stationary alternating landmark noise must be reduced while a deliberate move follows promptly.
            var stabilizer=new BodyLandmarkStabilizer();
            SensingSample JitterSample(float x,int i)
            {
                var world=new SensingBodyPoint[33];
                world[(int)BodyLandmark.LeftWrist]=new SensingBodyPoint(new SensingPoint(x,.1f,0),.99f,.99f);
                return new SensingSample(new SensingFrame(i,1+i/30.0,null,null,null,null,null,null,new SensedBody(world,world)),1);
            }
            stabilizer.Update(JitterSample(.2f,0),.7f);
            float rawRms=0,filteredRms=0;
            for(int i=1;i<=30;i++){
                float rawValue=.2f+(i%2==0 ? .007f : -.007f);
                stabilizer.Update(JitterSample(rawValue,i),.7f);
                float filtered=stabilizer.Point(BodyLandmark.LeftWrist).Value.x;
                rawRms+=Mathf.Pow(rawValue-.2f,2);filteredRms+=Mathf.Pow(filtered-.2f,2);
            }
            if(filteredRms>rawRms*.40f){Fail("Adaptive body stabilization did not reduce stationary jitter.");yield break;}
            for(int i=31;i<=35;i++)stabilizer.Update(JitterSample(.5f,i),.7f);
            if(stabilizer.Point(BodyLandmark.LeftWrist).Value.x<.42f)
            {Fail("Adaptive body stabilization lagged a deliberate movement.");yield break;}
            stabilizer.Update(null,.7f);
            if(stabilizer.Point(BodyLandmark.LeftWrist).HasValue)
            {Fail("Lost detection retained filtered landmark visibility.");yield break;}
            var yawDelta=Quaternion.Euler(0,30,0);
            if(!BodyRig.TryHeadBasis(Vector3.left*.08f,Vector3.right*.08f,Vector3.forward*.1f,Vector3.forward*.06f,out var headBasis)||
                !BodyRig.TryHeadBasis(yawDelta*(Vector3.left*.08f),yawDelta*(Vector3.right*.08f),yawDelta*(Vector3.forward*.1f),yawDelta*(Vector3.forward*.06f),out var turnedHead)||
                Mathf.Abs(Quaternion.Angle(headBasis,turnedHead)-30)>.1f)
            {Fail("Independent body head basis failed.");yield break;}
            Debug.Log($"VURST_BODY_STABILITY_PASS: stationary RMS ratio {Mathf.Sqrt(filteredRms/rawRms):F2}, deliberate motion and body head basis");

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
                var loading = studio.LoadAvatarAsync(arg[vrmIndex + 1]);
                while (!loading.IsCompleted) yield return null;
                if (loading.IsFaulted || !loading.Result || !session.Avatar||
                    studio.SnapshotSettings().avatarPath!=arg[vrmIndex+1]||
                    root.Q<Label>("vrm-file-name").text!=System.IO.Path.GetFileName(arg[vrmIndex+1]))
                { Fail("VRM picker import or remembered filename failed."); yield break; }
                // The focus command and subsequent orbit use the loaded model, not a fixed person height.
                studio.SelectTab(0);keyTarget=root.Q(className:"viewport");keyTarget.Focus();yield return null;
                Key(KeyCode.F);
                var modelAnchor=rig.Focus;
                var renderers=session.Avatar.GetComponentsInChildren<Renderer>();
                bool hasBounds=false;Bounds modelBounds=default;
                foreach(var renderer in renderers) if(renderer.enabled){
                    if(!hasBounds){modelBounds=renderer.bounds;hasBounds=true;}else modelBounds.Encapsulate(renderer.bounds);
                }
                if(!hasBounds||Vector3.Distance(modelAnchor,modelBounds.center)>.08f)
                {Fail("Loaded avatar focus did not follow model bounds.");yield break;}
                rig.Pan(new Vector2(45,25));
                var modelLocal=Quaternion.Inverse(rig.Rotation)*(modelAnchor-rig.Position);
                var oldRotation=rig.Rotation;
                OrbitDrag(keyTarget,1);
                if(Quaternion.Angle(oldRotation,rig.Rotation)<5||
                    Vector3.Distance(modelLocal,Quaternion.Inverse(rig.Rotation)*(modelAnchor-rig.Position))>.001f||
                    !studio.UndoEdit()||!studio.UndoEdit())
                {Fail("Loaded avatar orbit did not preserve framing and undo.");yield break;}
                Debug.Log("VURST_VRM_ORBIT_PASS: loaded avatar bounds, panned framing, right drag and undo");
                var retained = session.Avatar;
                var invalid = studio.LoadAvatarAsync("missing.vrm");
                while (!invalid.IsCompleted) yield return null;
                if (invalid.IsFaulted||invalid.Result||session.Avatar!=retained||
                    studio.SnapshotSettings().avatarPath!=arg[vrmIndex+1]||
                    root.Q<Label>("vrm-file-name").text!=System.IO.Path.GetFileName(arg[vrmIndex+1]))
                { Fail("Invalid import did not preserve current avatar and name."); yield break; }
                Debug.Log("VURST_VRM_PICKER_PASS: filename-only selection, remembered successful path, failed import preserves avatar");
                // Two distinct local paths to the supplied fixture demonstrate real imports,
                // row selection, current indicator, MRU order and non-destructive removal.
                string secondPath=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"vurst-history-"+Guid.NewGuid().ToString("N")+".vrm");
                try{
                    System.IO.File.Copy(arg[vrmIndex+1],secondPath);
                    var second=studio.LoadAvatarAsync(secondPath);
                    while(!second.IsCompleted)yield return null;
                    if(second.IsFaulted||!second.Result||studio.SnapshotSettings().avatarHistory[0]!=secondPath)
                    {Fail("Second VRM was not added to history.");yield break;}
                    studio.SelectTab(1);yield return null;
                    var previousRow=root.Query<Button>("vrm-history-load").ToList()[1];
                    previousRow.Focus();
                    using(var submit=NavigationSubmitEvent.GetPooled()){submit.target=previousRow;previousRow.SendEvent(submit);}
                    double switchDeadline=Time.realtimeSinceStartupAsDouble+25;
                    while(studio.SnapshotSettings().avatarPath!=arg[vrmIndex+1]&&Time.realtimeSinceStartupAsDouble<switchDeadline)yield return null;
                    var history=studio.SnapshotSettings().avatarHistory;
                    if(history.Length!=2||history[0]!=arg[vrmIndex+1]||history[1]!=secondPath||!session.Avatar)
                    {Fail("Clicking a saved avatar did not switch and reorder it.");yield break;}
                    studio.RemoveAvatarHistory(secondPath);
                    if(studio.SnapshotSettings().avatarHistory.Length!=1||!System.IO.File.Exists(secondPath))
                    {Fail("History removal deleted the actual file or failed.");yield break;}
                    studio.SelectTab(0);
                }finally{if(System.IO.File.Exists(secondPath))System.IO.File.Delete(secondPath);}
                Debug.Log("VURST_VRM_HISTORY_PASS: successful imports, row selection, MRU dedup, removal preserves original file");
                session.ApplyFace(pose,false);
                yield return null;
                if(Mathf.Abs(session.Avatar.Runtime.Expression.GetWeight(ExpressionKey.Aa)-.6f)>.001f)
                {Fail("VRM mouth did not follow face expression.");yield break;}
                var head=session.Avatar.Runtime.ControlRig?.GetBoneTransform(HumanBodyBones.Head);
                if(!head)session.Avatar.TryGetBoneTransform(HumanBodyBones.Head,out head);
                var tilted=head?head.localRotation:Quaternion.identity;
                session.ApplyFace(default,false);
                if(!head||Quaternion.Angle(tilted,head.localRotation)<1||session.Avatar.Runtime.Expression.GetWeight(ExpressionKey.Aa)>.001f)
                {Fail("VRM head reset or mouth reset failed.");yield break;}
                session.ApplyFace(measuredPose,false);
                yield return null;
                if(Quaternion.Angle(head.localRotation,Quaternion.identity)<10||
                    Mathf.Abs(session.Avatar.Runtime.LookAt.Yaw-measuredPose.GazeDegrees.x)>.1f)
                {Fail("Measured head and gaze did not reach VRM.");yield break;}
                session.ApplyFace(default,false);
                Debug.Log("VURST_FACE_RIG_PASS: mouth, head rotation, gaze and reset");
                var handPoints=new SensingPoint[21];handPoints[0]=new SensingPoint(.5f,.75f,0);
                for(int f=0;f<5;f++)
                {
                    int j=1+f*4;float x=.3f+.1f*f;
                    handPoints[j]=new SensingPoint(x,.55f,0);handPoints[j+1]=new SensingPoint(x,.42f,0);
                    handPoints[j+2]=new SensingPoint(x,.42f,-.1f);handPoints[j+3]=new SensingPoint(x,.49f,-.15f);
                }
                var handSample=new SensingSample(new SensingFrame(2,0,null,null,new[]{
                    new SensedHand(HandSide.Left,.95f,handPoints),new SensedHand(HandSide.Right,.95f,handPoints)}),4f/3f);
                if(HandPose.From(handSample,HandSide.Left)[4]<50||HandPose.From(null,HandSide.Right)[4]!=0)
                {Fail("Hand angle mapping failed.");yield break;}
                var control=session.Avatar.Runtime.ControlRig;
                var left=control?.GetBoneTransform(HumanBodyBones.LeftIndexIntermediate);var right=control?.GetBoneTransform(HumanBodyBones.RightIndexIntermediate);
                if(!left||!right){Fail("Fixture avatar lacks index finger control bones.");yield break;}
                var neutralLeft=left.localRotation;var neutralRight=right.localRotation;
                var leftTarget=control.Bones[HumanBodyBones.LeftIndexDistal].ControlTarget;
                var rightTarget=control.Bones[HumanBodyBones.RightIndexDistal].ControlTarget;
                var leftStart=leftTarget.position;var rightStart=rightTarget.position;
                session.ApplyHands(handSample);
                if(Quaternion.Angle(left.localRotation,neutralLeft)<50||Quaternion.Angle(right.localRotation,neutralRight)<50)
                {Fail("Hand flexion did not reach both rig controls.");yield break;}
                yield return null;
                if(Vector3.Distance(leftStart,leftTarget.position)<.0001f||Vector3.Distance(rightStart,rightTarget.position)<.0001f)
                {Fail("Control rig did not move the rendered skeleton.");yield break;}
                session.ApplyHands(null);
                if(Quaternion.Angle(left.localRotation,neutralLeft)>.1f||Quaternion.Angle(right.localRotation,neutralRight)>.1f)
                {Fail("Lost hand did not restore neutral pose.");yield break;}
                Debug.Log("VURST_HAND_RIG_PASS: both index joints flex, target skeleton moves and resets");
                // Body landmark retargeting drives normalised rig limbs without translating the avatar root.
                var bodyPoints=new SensingBodyPoint[33];
                void B(BodyLandmark index,float x,float y,float z)=>bodyPoints[(int)index]=new SensingBodyPoint(new SensingPoint(x,y,z),.99f,.99f);
                B(BodyLandmark.LeftHip,.15f,0,0); B(BodyLandmark.RightHip,-.15f,0,0);
                B(BodyLandmark.LeftShoulder,.24f,-.45f,0);B(BodyLandmark.RightShoulder,-.24f,-.45f,0);
                B(BodyLandmark.LeftElbow,.40f,-.60f,0);B(BodyLandmark.LeftWrist,.42f,-.80f,0);
                B(BodyLandmark.RightElbow,-.40f,-.25f,0);B(BodyLandmark.RightWrist,-.50f,-.10f,0);
                B(BodyLandmark.LeftKnee,.25f,.34f,-.16f);B(BodyLandmark.LeftAnkle,.26f,.75f,0);
                B(BodyLandmark.RightKnee,-.17f,.40f,0);B(BodyLandmark.RightAnkle,-.17f,.81f,0);
                var bodyFrame=new SensingFrame(4,0,null,null,null,null,null,null,new SensedBody(bodyPoints,bodyPoints));
                var bodySample=new SensingSample(bodyFrame,1);
                var upperArm=control.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                var upperLeg=control.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                var armNeutral=upperArm.localRotation;var legNeutral=upperLeg.localRotation;var rootPosition=session.Avatar.transform.position;
                session.ApplyBody(bodySample,new CameraCalibration(),0,25);
                if(Quaternion.Angle(armNeutral,upperArm.localRotation)<15||Quaternion.Angle(legNeutral,upperLeg.localRotation)<5||
                    Vector3.Distance(rootPosition,session.Avatar.transform.position)>.001f)
                {Fail("Body limb retargeting or root isolation failed.");yield break;}
                session.ApplyBody(null,new CameraCalibration(),0,25,BodyTrackingMode.Off);
                if(Quaternion.Angle(armNeutral,upperArm.localRotation)>.01f||Quaternion.Angle(legNeutral,upperLeg.localRotation)>.01f)
                {Fail("Body lost detection did not reset limbs.");yield break;}
                Debug.Log("VURST_BODY_RIG_PASS: estimated arm and leg orientation, root isolation, lost-body reset");
                var stableArms=new TrackingTuning{arms=0,legs=0,torso=.37f};
                var fastArms=stableArms.Clone();fastArms.arms=1;
                session.ApplyBody(bodySample,new CameraCalibration(),.03f,25,BodyTrackingMode.Full,true,.7f,stableArms);
                float slowArmMotion=Quaternion.Angle(armNeutral,upperArm.localRotation),slowLegMotion=Quaternion.Angle(legNeutral,upperLeg.localRotation);
                session.ApplyBody(null,new CameraCalibration(),0,25,BodyTrackingMode.Off);
                session.ApplyBody(bodySample,new CameraCalibration(),.03f,25,BodyTrackingMode.Full,true,.7f,fastArms);
                if(Quaternion.Angle(armNeutral,upperArm.localRotation)<slowArmMotion+3||
                    Mathf.Abs(Quaternion.Angle(legNeutral,upperLeg.localRotation)-slowLegMotion)>.1f)
                {Fail("Arm tuning affects unrelated legs or does not change arm response.");yield break;}
                session.ApplyBody(null,new CameraCalibration(),0,25,BodyTrackingMode.Off);
                Debug.Log("VURST_REGIONAL_BODY_PASS: arm response independent of leg response");
                var bodyDropdown=root.Q<DropdownField>("body-mode");
                if(bodyDropdown==null||bodyDropdown.choices.Count!=3||bodyDropdown.choices[0]!="OFF")
                {Fail("Body mode dropdown missing.");yield break;}
                var chest=control.GetBoneTransform(HumanBodyBones.Chest);
                if(!chest)chest=control.GetBoneTransform(HumanBodyBones.Spine);
                var hip=control.GetBoneTransform(HumanBodyBones.Hips);
                var chestNeutral=chest.localRotation;var hipNeutral=hip.localRotation;
                // Seated subject: hips/legs are not visible, shoulders imply forward lean.
                B(BodyLandmark.LeftShoulder,.24f,-.41f,-.22f);B(BodyLandmark.RightShoulder,-.24f,-.41f,-.22f);
                B(BodyLandmark.LeftElbow,.40f,-.56f,-.22f);B(BodyLandmark.LeftWrist,.42f,-.77f,-.22f);
                foreach(var joint in new[]{BodyLandmark.LeftHip,BodyLandmark.RightHip,BodyLandmark.LeftKnee,BodyLandmark.RightKnee,BodyLandmark.LeftAnkle,BodyLandmark.RightAnkle})
                    bodyPoints[(int)joint]=new SensingBodyPoint(new SensingPoint(0,0,0),0,0);
                var seatedFrame=new SensingFrame(5,0,null,null,null,null,null,null,new SensedBody(bodyPoints,bodyPoints));
                var seated=new SensingSample(seatedFrame,1);
                session.ApplyBody(seated,new CameraCalibration(),0,25,BodyTrackingMode.Upper);
                if(Quaternion.Angle(hipNeutral,hip.localRotation)>.01f||Quaternion.Angle(legNeutral,upperLeg.localRotation)>.01f||
                    Quaternion.Angle(chestNeutral,chest.localRotation)<8||Quaternion.Angle(armNeutral,upperArm.localRotation)<10)
                {Fail("Upper-body mode did not preserve hips/legs or estimate chest lean.");yield break;}
                var heldArm=upperArm.localRotation;
                session.ApplyBody(null,new CameraCalibration(),.1f,25,BodyTrackingMode.Upper);
                if(Quaternion.Angle(heldArm,upperArm.localRotation)>.01f)
                {Fail("Short occlusion did not hold the previous arm pose.");yield break;}
                for(int i=0;i<15;i++)session.ApplyBody(null,new CameraCalibration(),.1f,25,BodyTrackingMode.Upper);
                if(Quaternion.Angle(heldArm,upperArm.localRotation)<10||Quaternion.Angle(armNeutral,upperArm.localRotation)<10||
                    Quaternion.Angle(legNeutral,upperLeg.localRotation)>.01f)
                {Fail("Long occlusion did not ease to A-pose while keeping legs fixed.");yield break;}
                session.ApplyBody(null,new CameraCalibration(),0,25,BodyTrackingMode.Off);
                if(Quaternion.Angle(armNeutral,upperArm.localRotation)>.01f||Quaternion.Angle(chestNeutral,chest.localRotation)>.01f)
                {Fail("Disabling body tracking did not restore authored pose.");yield break;}
                Debug.Log("VURST_BODY_MODE_PASS: seated lean, stationary lower body, short hold, A-pose rest, authored pose reset");
                // Body-only head/neck reference, no face landmarks or expression data.
                var neckControl=control.GetBoneTransform(HumanBodyBones.Neck);
                var headControl=control.GetBoneTransform(HumanBodyBones.Head);
                if(neckControl&&headControl)
                {
                    B(BodyLandmark.LeftShoulder,.24f,-.45f,0);B(BodyLandmark.RightShoulder,-.24f,-.45f,0);
                    Vector3 earCenter=new Vector3(0,-.67f,-.01f);
                    var headLandmarks=new[]{BodyLandmark.LeftEar,BodyLandmark.RightEar,BodyLandmark.Nose,BodyLandmark.LeftEye,BodyLandmark.RightEye};
                    var headOffsets=new[]{new Vector3(.075f,0,0),new Vector3(-.075f,0,0),new Vector3(0,.02f,-.09f),new Vector3(.035f,-.02f,-.06f),new Vector3(-.035f,-.02f,-.06f)};
                    SensingSample BodyHeadSample(Quaternion turn,Vector3 shift,long sequence){
                        for(int i=0;i<headLandmarks.Length;i++){
                            var v=earCenter+shift+turn*headOffsets[i];B(headLandmarks[i],v.x,v.y,v.z);
                        }
                        return new SensingSample(new SensingFrame(sequence,sequence*.03,null,null,null,null,null,null,new SensedBody(bodyPoints,bodyPoints)),1);
                    }
                    session.ApplyBody(BodyHeadSample(Quaternion.identity,Vector3.zero,6),new CameraCalibration(),0,25,BodyTrackingMode.Upper);
                    var neckRest=neckControl.localRotation;var headWorldRest=headControl.rotation;
                    session.ApplyBody(BodyHeadSample(Quaternion.Euler(0,30,12),new Vector3(.05f,0,-.04f),7),new CameraCalibration(),0,25,BodyTrackingMode.Upper);
                    if(!session.BodyHeadActive||!session.BodyNeckTracked||Quaternion.Angle(neckRest,neckControl.localRotation)<5||
                        Quaternion.Angle(headWorldRest,headControl.rotation)<15)
                    {Fail("Body-only head/neck did not drive independent skeleton joints.");yield break;}
                    var bodyDrivenHead=headControl.localRotation;session.ApplyFace(default,false,true);
                    if(Quaternion.Angle(bodyDrivenHead,headControl.localRotation)>.01f)
                    {Fail("Facial head channel overrode body head pose.");yield break;}
                    session.ApplyBody(null,new CameraCalibration(),.1f,25,BodyTrackingMode.Upper);
                    if(!session.BodyHeadActive){Fail("Body head did not hold briefly on occlusion.");yield break;}
                    for(int i=0;i<7;i++)session.ApplyBody(null,new CameraCalibration(),.1f,25,BodyTrackingMode.Upper);
                    if(session.BodyHeadActive){Fail("Body head failed to release to face tracking after loss.");yield break;}
                    session.ApplyBody(null,new CameraCalibration(),0,25,BodyTrackingMode.Off);
                    Debug.Log("VURST_BODY_HEAD_NECK_PASS: loaded model separate head/neck, no facial override, occlusion handoff");
                }


                // If the loaded model has a mouth-only morph, verify local shape values on the live renderer.
                if(session.SmileBinding=="左右シェイプ")
                {
                    session.ApplyFace(pose,false);yield return new WaitForEndOfFrame();
                    bool smileApplied=false;
                    foreach(var renderer in session.Avatar.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var mesh=renderer.sharedMesh;if(!mesh)continue;
                        int li=mesh.GetBlendShapeIndex("__VURST_Smile_Left"),ri=mesh.GetBlendShapeIndex("__VURST_Smile_Right");
                        if(li>=0&&ri>=0&&Mathf.Abs(renderer.GetBlendShapeWeight(li)-80)<.1f&&Mathf.Abs(renderer.GetBlendShapeWeight(ri)-40)<.1f)smileApplied=true;
                    }
                    if(!smileApplied){Fail("Loaded avatar runtime split smile did not reach render mesh.");yield break;}
                    session.ApplyFace(default,false);yield return new WaitForEndOfFrame();
                    Debug.Log("VURST_SMILE_SHAPE_PASS: runtime-only split morph applied to loaded model");
                }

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
                studio.SelectTab(3);
                for(int i=0;i<12;i++)yield return new WaitForEndOfFrame();
                old=RenderTexture.active;
                RenderTexture.active=compareTarget;
                var comparisonReadback=new Texture2D(compareTarget.width,compareTarget.height,TextureFormat.RGBA32,false);
                comparisonReadback.ReadPixels(new Rect(0,0,compareTarget.width,compareTarget.height),0,0);
                comparisonReadback.Apply();
                RenderTexture.active=old;
                var colors=new System.Collections.Generic.HashSet<int>();
                foreach(var pixel in comparisonReadback.GetPixels32())colors.Add((pixel.r/16)*256+(pixel.g/16)*16+pixel.b/16);
                Destroy(comparisonReadback);
                if(colors.Count<8||sender.sourceTexture!=rig.Camera.targetTexture)
                {Fail("Loaded avatar did not render in the physical camera comparison.");yield break;}
                studio.SelectTab(0);
                Debug.Log("VURST_CALIBRATION_AVATAR_PASS: loaded VRM rendered in independent physical camera view");
                try{
                    if(!FaceCorrespondenceValidation.CheckAvatar(session,comparison.ComparisonCamera))
                        Debug.Log("VURST_FACE_ANCHORS_UNAVAILABLE: fixture eye bones or projected points unavailable");
                }
                catch(Exception e){Fail("Face avatar correspondence: "+e.Message);yield break;}

            }
            int fixtureIndex=Array.IndexOf(arg,"-vurst-sensing-fixtures");
            if(fixtureIndex>=0&&fixtureIndex+1<arg.Length)
            {
                string models=System.IO.Path.Combine(Application.streamingAssetsPath,"Models");
                if(!SensingProvider.IsAvailable(models)){Fail("Optional Sensing provider not available in player.");yield break;}
                using var sensing=new SensingSession(()=>SensingProvider.Create(models));
                if(!sensing.TryStart()){Fail("Sensing startup rejected.");yield break;}
                long sequence=1;
                foreach(string name in new[]{"portrait.jpg","thumb_up.jpg"})
                {
                    var fixture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                    if(!ImageConversion.LoadImage(fixture,System.IO.File.ReadAllBytes(System.IO.Path.Combine(arg[fixtureIndex+1],name))))
                    {Destroy(fixture);Fail("Fixture image decode failed.");yield break;}
                    var colors=fixture.GetPixels32();var rgba=new byte[colors.Length*4];
                    for(int i=0;i<colors.Length;i++){var c=colors[i];rgba[4*i]=c.r;rgba[4*i+1]=c.g;rgba[4*i+2]=c.b;rgba[4*i+3]=c.a;}
                    sensing.Submit(new CameraFrame(fixture.width,fixture.height,0,false,sequence,Time.realtimeSinceStartupAsDouble,rgba));
                    Destroy(fixture);
                    double deadline=Time.realtimeSinceStartupAsDouble+20;
                    while(sensing.Active&&(sensing.Latest==null||sensing.Latest.Frame.Sequence!=sequence)&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                    var sample=sensing.Latest;
                    if(sample==null||sample.Frame.Sequence!=sequence||(sequence==1&&!sample.Frame.HasFace)||(sequence==2&&sample.Frame.Hands.Count==0))
                    {Fail("Sensing worker failed: "+sensing.Status);yield break;}
                    Debug.Log($"VURST_SENSING_PLAYER_PASS {name}: face {sample.Frame.FaceLandmarks.Count}, hands {sample.Frame.Hands.Count}");
                    if(sequence==1)
                    {
                        var avatar=FindFirstObjectByType<AvatarSession>();
                        if(avatar.Avatar){avatar.ApplyFace(FacePose.From(sample),false);yield return null;avatar.ApplyFace(default,false);}
                    }
                    if(sequence==2)
                    {
                        var avatar=FindFirstObjectByType<AvatarSession>();
                        if(avatar.Avatar){avatar.ApplyHands(sample);yield return null;avatar.ApplyHands(null);}
                    }
                    sequence++;
                }
                sensing.Stop();
                double closeDeadline=Time.realtimeSinceStartupAsDouble+8;
                while(sensing.IsStopping&&Time.realtimeSinceStartupAsDouble<closeDeadline)yield return null;
                if(sensing.IsStopping){Fail("Sensing shutdown did not finish.");yield break;}
                if(sensing.Active||sensing.Latest!=null){Fail("Sensing stop retained stale result.");yield break;}
            }
            Debug.Log("VURST_SMOKE_PASS: UI, defaults, tracking contract, transparent and solid pixels");
            Application.Quit(0);
        }
        sealed class CameraLifecycleState
        {
            internal bool Busy;
            internal int Starts;
            internal bool EmitFrames,ControlsEnabled;
            internal int ControlWrites,ControlValue=5;
            internal Vurst.Camera.CameraControlMode ControlMode=Vurst.Camera.CameraControlMode.Manual;
        }
        sealed class CameraLifecycleDriver : Vurst.Camera.ICameraDriver,Vurst.Camera.ICameraStatusProvider,Vurst.Camera.ICameraControlProvider
        {
            readonly CameraLifecycleState _state;
            public CameraLifecycleDriver(CameraLifecycleState state)=>_state=state;
            public bool IsRunning{get;private set;}
            public bool IsStopping=>!IsRunning&&_state.Busy;
            public string CameraStatus=>IsRunning?"Active":IsStopping?"Stopping":"Off";
            public System.Collections.Generic.IReadOnlyList<Vurst.Camera.CameraControlInfo> Controls=>IsRunning&&_state.ControlsEnabled?
                new[]{new Vurst.Camera.CameraControlInfo(Vurst.Camera.CameraControlKind.Exposure,0,10,1,5,_state.ControlValue,_state.ControlMode,true,true)}:
                Array.Empty<Vurst.Camera.CameraControlInfo>();
            public string ControlStatus=>_state.ControlWrites>0?"Camera control applied":"";
            public bool TrySetControl(Vurst.Camera.CameraControlKind kind,int value,Vurst.Camera.CameraControlMode mode)
            {
                if(!IsRunning||!_state.ControlsEnabled||kind!=Vurst.Camera.CameraControlKind.Exposure)return false;
                _state.ControlValue=value;_state.ControlMode=mode;_state.ControlWrites++;return true;
            }

            public System.Collections.Generic.IReadOnlyList<CameraDevice> ListDevices()=>new[]{new CameraDevice("synthetic","Synthetic Camera")};
            public bool TryStart(string id)
            {
                if(_state.Busy||id!="synthetic")return false;
                _state.Starts++;IsRunning=true;return true;
            }
            long _sequence;double _next;
            readonly byte[] _pixels=new byte[160*120*4];
            public bool TryReadFrame(out CameraFrame frame){
                frame=null;double now=Time.realtimeSinceStartupAsDouble;
                if(!IsRunning||!_state.EmitFrames||now<_next)return false;
                _next=now+.04;frame=new CameraFrame(160,120,90,false,++_sequence,now,_pixels);return true;
            }
            public void Stop(){if(IsRunning){IsRunning=false;_state.Busy=true;}}
            public void Dispose()=>Stop();
        }
        sealed class TrackingPreviewProvider:ISensingService
        {
            public ServiceDescriptor Descriptor {get;}=new ServiceDescriptor("test.preview",new Version(0,1,0),new Version(0,1,0),"sensing.frame");
            public bool IsRunning{get;private set;}
            public bool TryStart(){IsRunning=true;return true;}
            public bool TryProcess(CameraFrame input,out SensingFrame result)
            {
                var face=new[]{new SensingPoint(.5f,.5f,0),new SensingPoint(.4f,.4f,0),new SensingPoint(.6f,.4f,0)};
                var hand=new SensingPoint[21];hand[0]=new SensingPoint(.75f,.83f,0);
                for(int f=0;f<5;f++)for(int j=0;j<4;j++)
                    hand[1+f*4+j]=new SensingPoint(.58f+f*.07f,.78f-j*.06f,0);
                var expressions=new System.Collections.Generic.Dictionary<string,float>{{"jawOpen",.5f},{"eyeBlinkLeft",.25f}};
                result=new SensingFrame(input.Sequence,input.TimestampSeconds,face,expressions,new[]{new SensedHand(HandSide.Right,.95f,hand)});
                return IsRunning;
            }
            public void Stop(){IsRunning=false;}
            public void Dispose()=>Stop();
        }
        sealed class TrackingHeaderProvider:ISensingService
        {
            public ServiceDescriptor Descriptor {get;}=new ServiceDescriptor("test.header",new Version(0,1,0),new Version(0,1,0),"sensing.frame");
            public bool IsRunning{get;private set;}
            public readonly System.Threading.ManualResetEventSlim Started=new(),Release=new();
            public bool TryStart(){IsRunning=true;Started.Set();return true;}
            public bool TryProcess(CameraFrame input,out SensingFrame result){result=null;return false;}
            public void Stop(){IsRunning=false;}
            public void Dispose(){Release.Wait(3000);Stop();}
        }
        static bool ValidateTrackingHeader(StudioUI studio,VisualElement root)
        {
            bool TraceFailure(int stage){Debug.LogError("VURST_TRACKING_HEADER_STAGE "+stage);return false;}
            var state=new CameraLifecycleState();
            CameraSession Make(int w,int h,int f)=>new CameraSession(new Vurst.Camera.CameraService(new CameraLifecycleDriver(state)));
            var first=new TrackingHeaderProvider();var second=new TrackingHeaderProvider();
            int created=0;bool available=false;
            var session=new SensingSession(()=>System.Threading.Interlocked.Increment(ref created)==1?first:second);
            var header=root.Q<Button>("header-tracking-toggle");
            var toggle=root.Q<Toggle>("tracking-toggle");
            var caption=header.Q<Label>();
            studio.InstallTestCamera(Make(640,480,30),Make);
            studio.InstallTestSensing(session,()=>available);
            try
            {
                if(header.enabledSelf||toggle.value||header.ClassListContains("live"))return TraceFailure(1);
                studio.ToggleTrackingFromHeader();if(toggle.value||session.Active)return TraceFailure(2);
                studio.ToggleCameraFromHeader();
                if(header.enabledSelf)return TraceFailure(3);
                available=true;studio.SyncCaptureHeader();
                if(!header.enabledSelf||!toggle.enabledSelf)return TraceFailure(4);
                studio.ToggleTrackingFromHeader();
                if(!first.Started.Wait(2000)||!session.Active||!toggle.value||!header.ClassListContains("live"))return TraceFailure(5);
                toggle.value=false;
                if(header.ClassListContains("live")||header.enabledSelf||!session.IsStopping||!caption.text.Contains("停止中"))return TraceFailure(6);
                studio.ToggleTrackingFromHeader();if(toggle.value||session.Active)return TraceFailure(7);
                first.Release.Set();
                if(!System.Threading.SpinWait.SpinUntil(()=>!session.IsStopping,3000))return TraceFailure(8);
                studio.SyncCaptureHeader();if(!header.enabledSelf)return TraceFailure(9);
                studio.ToggleTrackingFromHeader();
                if(!second.Started.Wait(2000)||!header.ClassListContains("live"))return TraceFailure(10);
                studio.ToggleCameraFromHeader();
                if(toggle.value||session.Active||header.enabledSelf||header.ClassListContains("live"))return TraceFailure(11);
                return true;
            }
            finally
            {
                first.Release.Set();second.Release.Set();session.Stop();
                System.Threading.SpinWait.SpinUntil(()=>!session.IsStopping,3000);
                state.Busy=false;studio.InstallTestSensing(null,null);
                studio.InstallTestCamera(new CameraSession(),(w,h,f)=>new CameraSession(w,h,f));
            }
        }
        static bool ValidateCameraRestart(StudioUI studio,VisualElement root)
        {
            var state=new CameraLifecycleState();
            CameraSession Make(int w,int h,int f)=>new CameraSession(new Vurst.Camera.CameraService(new CameraLifecycleDriver(state)));
            var toggle=root.Q<Toggle>("camera-input-toggle");
            var header=root.Q<Button>("header-camera-toggle");
            studio.InstallTestCamera(Make(640,480,30),Make);
            try
            {
                studio.ToggleCameraFromHeader();
                if(state.Starts!=1||!toggle.value||!header.ClassListContains("live"))return false;
                studio.ToggleCameraFromHeader();
                if(!state.Busy||toggle.value||!header.enabledSelf)return false;
                studio.ToggleCameraFromHeader();
                studio.PollCameraRestart();
                if(!toggle.value||state.Starts!=1||header.ClassListContains("live"))return false;
                // Cancel the pending restart while the previous camera still owns the device.
                studio.ToggleCameraFromHeader();state.Busy=false;studio.PollCameraRestart();
                if(toggle.value||state.Starts!=1)return false;
                studio.ToggleCameraFromHeader();
                if(state.Starts!=2||!header.ClassListContains("live"))return false;
                studio.ToggleCameraFromHeader();studio.ToggleCameraFromHeader();
                if(!toggle.value||state.Starts!=2)return false;
                state.Busy=false;studio.PollCameraRestart();
                if(state.Starts!=3||!header.ClassListContains("live"))return false;
                studio.ToggleCameraFromHeader();state.Busy=false;studio.PollCameraRestart();
                return !toggle.value&&!header.ClassListContains("live");
            }
            finally
            {
                state.Busy=false;
                studio.InstallTestCamera(new CameraSession(),(w,h,f)=>new CameraSession(w,h,f));
            }
        }

        static bool ValidateSettings(StudioUI studio,SpoutSender sender,MicrophoneLipSync mic)
        {
            var baseline=studio.SnapshotSettings();
            string testPath=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"vurst-settings-smoke-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var settings=new StudioSettings{
                    avatarPath="fixture.vrm",cameraId="fixture-camera",captureWidth=1280,captureFps=60,
                    sensingEdge=480,sensingFps=15,bodyFps=10,outputWidth=1280,renderFps=120,activeTab=2,
                    transparent=false,orthographic=true,preview=true,autoFov=false,mirror=true,inspectorVisible=false,inspectorWidth=423,
                    head=false,gaze=false,blink=false,hands=false,background=new Color(.2f,.4f,.6f,1),
                    virtualFocus=new Vector3(.3f,1.4f,.2f),virtualAngles=new Vector3(15,45,5),virtualDistance=2.4f,virtualFov=48,
                    smoothing=12,trackingTuning=new TrackingTuning{head=.11f,gaze=.22f,expression=.33f,torso=.44f,arms=.55f,fingers=.66f,legs=.77f},micGain=19,physicalPosition=new Vector3(8,15,90),physicalAngles=new Vector3(-12,6,3),
                    manualHorizontalFov=92,manualVerticalFov=61,crop=new Rect(.1f,.15f,.7f,.6f)
                };
                string encoded=StudioSettingsStore.Encode(settings);
                if(!StudioSettingsStore.Save(testPath,encoded))return false;
                var restored=StudioSettingsStore.Load(testPath);
                studio.RestoreSettings(restored);
                if(StudioSettingsStore.Encode(studio.SnapshotSettings())!=encoded||
                    sender.enabled||mic.Active||studio.LatestCameraFrame!=null)return false;
                restored.outputWidth=960;
                if(!StudioSettingsStore.Save(testPath,StudioSettingsStore.Encode(restored))||StudioSettingsStore.Load(testPath).outputWidth!=960)return false;
                System.IO.File.WriteAllText(testPath,"{broken");
                var broken=StudioSettingsStore.Load(testPath);
                if(broken.outputWidth!=1920||broken.avatarPath!="")return false;
                System.IO.File.WriteAllText(testPath,"{\"version\":999,\"outputWidth\":960}");
                if(StudioSettingsStore.Load(testPath).outputWidth!=1920)return false;
                System.IO.File.WriteAllText(testPath,"{\"version\":1,\"captureWidth\":0,\"activeTab\":999,\"micGain\":-5}");
                var partial=StudioSettingsStore.Load(testPath);
                System.IO.File.WriteAllText(testPath,"{\"version\":1,\"smoothing\":5,\"poseStability\":1}");
                var legacy=StudioSettingsStore.Load(testPath).trackingTuning;
                System.IO.File.WriteAllText(testPath,"{\"version\":1,\"sensingFps\":15}");
                if(StudioSettingsStore.Load(testPath).bodyFps!=15)return false;
                if(legacy==null||legacy.head!=0||legacy.legs!=0||legacy.gaze!=0)return false;
                if(partial.captureWidth!=640||partial.activeTab!=5||partial.micGain!=1||partial.outputWidth!=1920||partial.inspectorWidth!=345)return false;
                return true;
            }
            finally{
                studio.RestoreSettings(baseline);
                try{if(System.IO.File.Exists(testPath))System.IO.File.Delete(testPath);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            }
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
