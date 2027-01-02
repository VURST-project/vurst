using Klak.Spout;
using System.Linq;
using Vurst.PluginSdk;
using Vurst.Camera;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Rendering;

namespace Vurst
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class StudioUI : MonoBehaviour
    {
        [SerializeField] AvatarSession _avatar;
        [SerializeField] StudioCamera _camera;
        [SerializeField] MicrophoneLipSync _mic;
        [SerializeField] SpoutSender _sender;
        [SerializeField] RenderTexture _output;
        [SerializeField] StyleSheet _style;
        Label _status, _meter, _renderMetric, _cameraBadge, _trackingBadge, _micBadge, _spoutBadge, _calibrationState;
        Button _cameraHeaderButton,_trackingHeaderButton,_micHeaderButton,_spoutHeaderButton,_inspectorToggle;
        Toggle _micToggle,_spoutToggle;
        VisualElement _inspector,_inspectorSplitter,_workspaceBody,_keyRoot;
        float _inspectorWidth=345;
        int _resizePointer=-1;
        float _resizeOriginX,_resizeOriginWidth;
        bool _inspectorVisible=true,_shutdownRequested,_quitReady,_quitInterceptEnabled,_spoutDrainDone;
        int _shutdownFrame;
        bool _shutdownStarted,_spoutFencePending;
        AsyncGPUReadbackRequest _spoutFence;
        double _nextShutdownReport;
        string _lastShutdownPending;

        readonly System.Collections.Generic.List<VisualElement> _pages=new();
        readonly System.Collections.Generic.List<Button> _tabs=new();
        ContextTips _contextTips;
        int _activeTab;
        // Only reversible framing preferences, never capture/device lifecycle or avatar identity.
        readonly System.Collections.Generic.List<EditState> _undo=new(),_redo=new();
        EditState? _editStart;
        bool _applyingEdit;
        System.Action _cancelVirtualNavigation;
        UnityEngine.Object _orbitBoundsAvatar;
        Bounds _orbitBounds=new Bounds(new Vector3(0,.92f,0),new Vector3(1,1.8f,.6f));
        struct EditState
        {
            public Vector3 Focus,VirtualAngles,PhysicalPosition,PhysicalAngles;
            public float VirtualDistance,VirtualFov,ManualHfov,ManualVfov;
            public bool Orthographic,AutoFov,Mirror;
            public Rect Crop;
        }
        EditState CurrentEdit()=>new EditState{
            Focus=_camera.Focus, VirtualAngles=new Vector3(_camera.Pitch,_camera.Yaw,_camera.Roll),
            VirtualDistance=_camera.Distance,VirtualFov=_camera.Fov,Orthographic=_camera.Orthographic,
            PhysicalPosition=new Vector3(_calibration.SideOffsetCm,_calibration.HeightOffsetCm,_calibration.DistanceCm),
            PhysicalAngles=new Vector3(_calibration.Pitch,_calibration.Yaw,_calibration.Roll),
            ManualHfov=_manualHfov,ManualVfov=_manualVfov,AutoFov=_autoFov,Mirror=_calibration.Mirror,Crop=_crop.Bounds
        };
        internal void BeginEdit(){if(!_applyingEdit&&_settingsReady&&!_editStart.HasValue)_editStart=CurrentEdit();}
        internal void EndEdit(){
            if(!_editStart.HasValue)return;
            var before=_editStart.Value;_editStart=null;
            if(before.Equals(CurrentEdit()))return;
            _undo.Add(before);if(_undo.Count>100)_undo.RemoveAt(0);_redo.Clear();
        }
        void Edit(System.Action action){
            bool own=!_editStart.HasValue; if(own)BeginEdit();
            try{action();}finally{if(own)EndEdit();}
        }
        internal bool UndoEdit(bool redo=false){
            if(_shutdownRequested||_editStart.HasValue||_cropDragging)return false;
            var from=redo?_redo:_undo;var to=redo?_undo:_redo;
            if(from.Count==0)return false;
            var state=from[from.Count-1];from.RemoveAt(from.Count-1);to.Add(CurrentEdit());
            _applyingEdit=true;
            try{
                _camera.FocusX=state.Focus.x;_camera.Height=state.Focus.y;_camera.FocusZ=state.Focus.z;
                _camera.Pitch=state.VirtualAngles.x;_camera.Yaw=state.VirtualAngles.y;_camera.Roll=state.VirtualAngles.z;
                _camera.Distance=state.VirtualDistance;_camera.Fov=state.VirtualFov;_camera.Orthographic=state.Orthographic;
                SyncCameraFields();
                _manualHfov=state.ManualHfov;_manualVfov=state.ManualVfov;
                _autoFov=state.AutoFov;_autoFovToggle.SetValueWithoutNotify(_autoFov);
                // Reapply current native metadata, not historical device state.
                _calibration.SetPlacement(state.PhysicalPosition.y,state.PhysicalPosition.z,state.PhysicalAngles.x,state.PhysicalAngles.y,state.PhysicalAngles.z,
                    _manualHfov,_manualVfov,state.Mirror,state.PhysicalPosition.x);
                _syncCalibrationFields?.Invoke();UpdateCameraIntrinsics();
                SetCrop(state.Crop);
            }finally{_applyingEdit=false;}
            return true;
        }
        static bool TextEditing(VisualElement target){
            for(var element=target;element!=null;element=element.parent)
                if(element.ClassListContains("unity-text-input")||element.ClassListContains("unity-base-text-field__input"))return true;
            return false;
        }
        void HandleEditorKeys(KeyDownEvent e){
            if(_appInfo?.Visible==true){if(e.keyCode==KeyCode.Escape){_appInfo.Close();e.StopPropagation();}return;}
            if(_shutdownRequested||TextEditing(e.target as VisualElement))return;
            if(e.ctrlKey&&!e.altKey&&(e.keyCode==KeyCode.Z||e.keyCode==KeyCode.Y)){
                if(UndoEdit(e.keyCode==KeyCode.Y||e.shiftKey)){e.StopPropagation();}
                return;
            }
            if(e.ctrlKey||e.altKey||e.shiftKey||e.commandKey)return;
            if(_activeTab==3&&_physicalViewport!=null&&_physicalViewport.HandleShortcut(e.keyCode)){
                e.StopPropagation();return;
            }
            if(_activeTab!=3&&_virtualViewport!=null&&_virtualViewport.style.display.value!=DisplayStyle.None){
                if(e.keyCode==KeyCode.F){FrameAvatar();e.StopPropagation();}

            }
        }
        AppInformationView _appInfo;
        FloatField[] _virtualPosition,_virtualRotation;
        DropdownField _projection;
        Slider _fov;
        SceneOrientationGizmo _orientation;
        bool _syncingCamera;
        Toggle _headChannel,_bodyHeadNeck,_gazeChannel,_blinkChannel,_handChannel,_smileChannel,_gazeInvertX,_gazeInvertY;
        DropdownField _bodyModeChoice;
        bool _bodyStartQueued;
        BodyTrackingMode BodyMode=>(BodyTrackingMode)Mathf.Clamp(_bodyModeChoice?.index??0,0,2);
        Slider _gazeGainControl,_gazeDeadZoneControl,_smileGainControl;
        Label _smileBinding;
        DropdownField _smileShapeChoice;
        string _smileShape="";
        float _smileGain=1;
        TrackingTuning _trackingTuning=new();
        PhysicalCameraViewport _physicalViewport;
        VisualElement _virtualViewport,_diagnosticRow,_cameraPreviewSurface,_cropLayer;
        System.Action _syncCalibrationFields;
        readonly CameraInputCrop _crop=new();
        readonly CameraImageAdjustments _inputAdjustment=new();
        Slider[] _inputSliders;
        FloatField[] _cropFields;
        Button _cropEditButton;
        bool _cropEditing,_cropDragging;
        Rect _cropDraft;
        CropDragMode _cropHover=CropDragMode.None,_cropDragMode=CropDragMode.None;
        int _cropPointer=-1;
        double _cropChangedAt;

        VisualElement _avatarHistoryList;
        string[] _avatarHistory=System.Array.Empty<string>();
        Toggle _transparent;
        Color _background = new Color(.12f, .15f, .18f);
        Button _load,_cameraRefreshButton;
        bool _micWasActive;
        CameraSession _capture;
        System.Func<int,int,int,CameraSession> _cameraSessionFactory=(w,h,f)=>new CameraSession(w,h,f);
        bool _cameraStartQueued;
        System.Collections.Generic.IReadOnlyList<CameraDevice> _devices;
        DropdownField _deviceChoice;
        Toggle _captureToggle;
        Label _cameraStatus, _cameraDebugStatus, _cameraProvider, _fovSource;
        FloatField _horizontalFovField,_verticalFovField;
        bool _autoFov=true,_driverFovApplied;
        Toggle _autoFovToggle;
        Slider _micGainControl;
        SliderInt _headResponse,_gazeResponse,_expressionResponse,_torsoResponse,_armResponse,_fingerResponse,_legResponse;
        DropdownField _outputRateChoice,_sensingRateChoice,_bodyRateChoice;
        string _preferredDeviceId="",_loadedAvatarPath="",_settingsPath,_lastSettingsJson;
        bool _refreshingDevices,_settingsEnabled,_settingsReady;
        double _nextSettingsSave;
        float _manualHfov=70,_manualVfov=43;

        Toggle _cameraDebugToggle;
        VisualElement _cameraDebugPanel,_calibrationComparisonPanel;
        readonly FaceCorrespondence _faceCorrespondence=new FaceCorrespondence();
        FaceCorrespondenceOverlay _observedFaceOverlay,_avatarFaceOverlay;
        Toggle _faceCorrespondenceToggle;
        Label _faceCorrespondenceStatus;
        bool _showingFaceInput;
        bool WantsFaceCorrespondence=>_activeTab==3&&(_faceCorrespondenceToggle?.value??false);
        Label _cameraPreviewTitle,_comparisonStatus,_trackingPreviewData;
        Toggle _trackingPreviewToggle;
        DropdownField _trackingPreviewChannel;
        TrackingPreviewOverlay _trackingPreviewOverlay;
        double _nextTrackingReadout;
        SensingSample _shownTrackingSample;

        Image _comparisonImage;
        Image _cameraDebugImage;
        CameraDebugPreview _cameraDebug;
        CameraDeviceControlsView _deviceControls;
        double _captureStarted,_nextDeviceRefresh,_nextFallbackRefresh;
        CameraTopologyProbe _topology;
        bool _perfBaseline,_testCameraInstalled,_refreshAfterStop,_legacyDiscoveryNeeded;
        readonly FramePacingWindow _pacing=new();
        double _nextSensingSubmit,_nextBodySubmit,_metricStart;
        int _renderFrames,_capturedFrames;
        long _lastCaptured=-1,_lastResultIndex,_lastBodyResultIndex;
        double _captureCost;
        int _sensingEdge=640,_sensingRate=30,_bodyRate=30;
        FacePose _smoothedFace;
        readonly CameraCalibration _calibration=new CameraCalibration();
        Label _performance;
        DropdownField _cameraResolution,_cameraRate,_sensingResolution,_outputResolution;
        static readonly int[] CameraWidths={320,640,1280,1920};
        static readonly int[] CameraHeights={240,480,720,1080};
        static readonly int[] CameraRates={15,30,60};
        static readonly int[] SensingEdges={320,480,640,1280,0};
        static readonly int[] SensingRates={10,15,30,60};
        static readonly int[] OutputWidths={960,1280,1920,2560};
        static readonly int[] OutputHeights={540,720,1080,1440};
        SensingSession _sensing,_bodySensing;
        System.Func<bool> _sensingAvailable;
        Toggle _trackingToggle;
        Label _trackingStatus;
        bool _trackingWasActive;
        string _models;
        public CameraFrame LatestCameraFrame => _capture?.LatestFrame;
        internal RenderTexture CalibrationPreviewTexture=>_physicalViewport?.LocalTexture;
        internal PhysicalCameraViewport CalibrationViewport=>_physicalViewport;
        internal ContextTips ContextHelp=>_contextTips;
        internal Rect CropBounds=>_crop.Bounds;


        VisualElement LeftLabel(string title)
        {
            var label=new Label(title){name="section"};var font=Resources.Load<Font>("VurstUI/LINESeedJP-Bold");
            if(font)label.style.unityFontDefinition=FontDefinition.FromFont(font);return label;
        }
        static Texture2D Art(string id)=>Resources.Load<Texture2D>("VurstUI/"+id);
        static Image Icon(string id)=>new Image{image=Art(id),scaleMode=ScaleMode.ScaleToFit, pickingMode=PickingMode.Ignore};
        Button IconButton(string id,string tooltip,System.Action action,string label=null)
        {
            var b=new Button(action){tooltip=tooltip};
            b.AddToClassList("icon-button");var i=Icon(id);i.AddToClassList("ui-icon");b.Add(i);
            if(!string.IsNullOrEmpty(label))b.Add(new Label(label));
            return b;
        }
        readonly System.Collections.Generic.HashSet<string> _collapsedSections=new();
        readonly System.Collections.Generic.Dictionary<string,System.Action<bool>> _sectionOpen=new();
        VisualElement Section(VisualElement parent,string title)
        {
            var panel=new VisualElement();panel.AddToClassList("section-panel");
            var frame=Art("panel_rect_simple_02");
            if(frame){panel.style.backgroundImage=new StyleBackground(frame);panel.style.unitySliceLeft=4;panel.style.unitySliceRight=4;panel.style.unitySliceTop=4;panel.style.unitySliceBottom=4;panel.style.unityBackgroundImageTintColor=new Color(.13f,.15f,.18f);}
            string key=parent.name+":"+title;
            var headingRow=new VisualElement();headingRow.AddToClassList("inspector-section-head-row");
            var header=new Button{name="inspector-section-toggle",tooltip="設定枠を開閉"};header.AddToClassList("inspector-section-heading");
            header.userData=key;
            var arrow=new Label();arrow.AddToClassList("section-arrow");header.Add(arrow);
            var label=(Label)LeftLabel(title);label.name="";label.AddToClassList("inspector-section-title");header.Add(label);
            var content=new VisualElement{name="inspector-section-content"};content.AddToClassList("inspector-section-content");
            void SetOpen(bool open){
                if(open)_collapsedSections.Remove(key);else _collapsedSections.Add(key);
                arrow.text=open?"−":"+";
                content.style.display=open?DisplayStyle.Flex:DisplayStyle.None;
                panel.EnableInClassList("collapsed",!open);
            }
            _sectionOpen[key]=SetOpen;header.clicked+=()=>SetOpen(_collapsedSections.Contains(key));
            headingRow.Add(header);var actions=new VisualElement{name="section-actions"};actions.AddToClassList("section-actions");headingRow.Add(actions);panel.Add(headingRow);panel.Add(content);parent.Add(panel);SetOpen(!_collapsedSections.Contains(key));return content;
        }
        ScrollView Page(VisualElement parent,VisualElement tabs,string title,string icon,int index)
        {
            var page=new ScrollView(ScrollViewMode.Vertical){name="studio-page-"+index,
                horizontalScrollerVisibility=ScrollerVisibility.Hidden,verticalScrollerVisibility=ScrollerVisibility.Hidden};
            page.AddToClassList("inspector-page");
            page.contentContainer.style.minWidth=0;
            page.contentContainer.style.width=Length.Percent(100);
            page.contentContainer.style.maxWidth=Length.Percent(100);
            var button=IconButton(icon,title,()=>ToggleTabInspector(index),title);button.name="studio-tab-"+index;button.AddToClassList("studio-tab");
            _pages.Add(page);_tabs.Add(button);tabs.Add(button);parent.Add(page);return page;
        }
        void ToggleTabInspector(int index)
        {
            if(index==_activeTab&&_inspectorVisible){SetInspectorVisible(false);return;}
            SelectTab(index);SetInspectorVisible(true);
        }
        internal void SetInspectorVisible(bool show)
        {
            _inspectorVisible=show;
            if(_inspector!=null)_inspector.style.display=show?DisplayStyle.Flex:DisplayStyle.None;
            if(_inspectorToggle!=null){_inspectorToggle.EnableInClassList("selected",show);_inspectorToggle.tooltip=show?"Inspectorを隠す":"Inspectorを表示";}
            if(_inspectorSplitter!=null)_inspectorSplitter.style.display=show?DisplayStyle.Flex:DisplayStyle.None;
            if(!show){CancelInspectorResize();_contextTips?.Hide();}
        }
        internal void SetInspectorWidth(float width)
        {
            _inspectorWidth=float.IsFinite(width)?Mathf.Clamp(width,300,540):345;
            ApplyInspectorWidth();
        }
        void ApplyInspectorWidth()
        {
            if(_inspector==null)return;
            float bodyWidth=_workspaceBody?.resolvedStyle.width??0;
            float available=float.IsFinite(bodyWidth)&&bodyWidth>0?Mathf.Max(300,bodyWidth-330):540;
            _inspector.style.width=Mathf.Min(_inspectorWidth,available);
        }
        void CancelInspectorResize()
        {
            if(_resizePointer<0)return;
            int pointer=_resizePointer;_resizePointer=-1;
            if(_inspectorSplitter?.HasPointerCapture(pointer)==true)_inspectorSplitter.ReleasePointer(pointer);
            _inspectorSplitter?.RemoveFromClassList("resizing");
        }
        void BindInspectorResize(VisualElement splitter)
        {
            splitter.RegisterCallback<PointerDownEvent>(evt=>{
                if(evt.button!=0||_resizePointer>=0)return;
                _resizePointer=evt.pointerId;_resizeOriginX=evt.position.x;_resizeOriginWidth=_inspector.resolvedStyle.width;
                splitter.CapturePointer(evt.pointerId);splitter.AddToClassList("resizing");_contextTips?.Hide();evt.StopPropagation();
            });
            splitter.RegisterCallback<PointerMoveEvent>(evt=>{
                if(evt.pointerId!=_resizePointer)return;
                SetInspectorWidth(_resizeOriginWidth+_resizeOriginX-evt.position.x);evt.StopPropagation();
            });
            splitter.RegisterCallback<PointerUpEvent>(evt=>{if(evt.pointerId==_resizePointer){CancelInspectorResize();evt.StopPropagation();}});
            splitter.RegisterCallback<PointerCaptureOutEvent>(evt=>{if(evt.pointerId==_resizePointer){_resizePointer=-1;splitter.RemoveFromClassList("resizing");}});
        }
        Button CaptureHeader(string name,string title,System.Action action,out Label caption)
        {
            var button=new Button(action){name=name,tooltip=title+"のON/OFF"};
            button.AddToClassList("capture-header");
            var dot=new VisualElement{pickingMode=PickingMode.Ignore};dot.AddToClassList("capture-dot");button.Add(dot);
            caption=new Label(title+" OFF"){pickingMode=PickingMode.Ignore};caption.AddToClassList("capture-caption");button.Add(caption);
            return button;
        }
        void ToggleFromHeader(Toggle target)
        {
            if(_shutdownRequested||target==null||!target.enabledInHierarchy)return;
            target.value=!target.value;
            SyncCaptureHeader();
        }
        internal void ToggleCameraFromHeader()=>ToggleFromHeader(_captureToggle);
        internal void ToggleTrackingFromHeader()=>ToggleFromHeader(_trackingToggle);
        internal void SyncCaptureHeader()
        {
            if(_cameraHeaderButton==null)return;
            SetCaptureIndicator(_cameraHeaderButton,_cameraBadge,"カメラ",_capture?.Active??false,!_shutdownRequested&&_captureToggle!=null&&_captureToggle.enabledSelf);
            if(_cameraStartQueued)_cameraBadge.text="カメラ 起動待ち";
            else if(_capture?.IsStopping??false)_cameraBadge.text="カメラ 停止中";
            if(_trackingHeaderButton!=null&&_trackingToggle!=null)
            {
                bool active=(_sensing?.Active??false)||(_bodySensing?.Active??false);
                bool stopping=!active&&((_sensing?.IsStopping??false)||(_bodySensing?.IsStopping??false));
                bool cameraReady=_capture?.Active??false,available=_sensingAvailable?.Invoke()??false;
                bool enabled=!_shutdownRequested&&!stopping&&(active||(cameraReady&&available));
                SetCaptureIndicator(_trackingHeaderButton,_trackingBadge,"トラッキング",active,enabled);
                if(stopping)_trackingBadge.text="トラッキング 停止中";
                _trackingHeaderButton.tooltip=stopping?"停止処理中":!available?"モデル未導入":!cameraReady?"カメラをONにしてください":"トラッキングのON/OFF";
                _trackingToggle.SetEnabled(enabled);
            }
            SetCaptureIndicator(_micHeaderButton,_micBadge,"マイク",_mic&&_mic.Active,!_shutdownRequested&&_micToggle!=null&&_micToggle.enabledSelf);
            SetCaptureIndicator(_spoutHeaderButton,_spoutBadge,"Spout",_sender&&_sender.enabled,!_shutdownRequested&&_spoutToggle!=null&&_spoutToggle.enabledSelf);
        }
        internal static void SetCaptureIndicator(Button button,Label caption,string title,bool on,bool enabled)
        {
            button.EnableInClassList("live",on);button.SetEnabled(enabled);
            caption.text=title+(on?" ON":" OFF");
        }
        public void SelectTab(int index)
        {
            if(index<0||index>=_pages.Count)return;
            _activeTab=index;
            for(int i=0;i<_pages.Count;i++){_pages[i].style.display=i==index?DisplayStyle.Flex:DisplayStyle.None;_tabs[i].EnableInClassList("selected",i==index);}
            _cancelVirtualNavigation?.Invoke();_physicalViewport?.CancelNavigation();EndEdit();_contextTips?.Hide();
            if(_cropEditing&&index!=2)SetCropEditing(false);
            SyncDiagnostics();RefreshCameraPreview(true);
            if(_settingsReady&&(index==2||index==3)&&_capture!=null&&!_capture.Active&&
                _legacyDiscoveryNeeded&&Time.realtimeSinceStartupAsDouble>=_nextFallbackRefresh)RefreshCameras(false);
        }
        void SyncDiagnostics()
        {
            bool fullCrop=_cropEditing && _activeTab==2;
            if(_virtualViewport!=null){if(_activeTab==3||fullCrop)_cancelVirtualNavigation?.Invoke();_virtualViewport.style.display=_activeTab==3||fullCrop?DisplayStyle.None:DisplayStyle.Flex;}
            bool comparing=_activeTab==3;
            _physicalViewport?.SetActive(comparing);
            if(_calibrationComparisonPanel!=null)_calibrationComparisonPanel.style.display=comparing?DisplayStyle.Flex:DisplayStyle.None;
            _diagnosticRow?.EnableInClassList("calibration-comparison",comparing);
            if(_cameraPreviewTitle!=null)_cameraPreviewTitle.text=comparing?"実カメラ（全体）":"カメラプレビュー";
            if(_cameraDebugPanel!=null&&_cameraDebugToggle!=null){
                _cameraDebugPanel.style.display=(comparing||(_cameraDebugToggle.value&&_activeTab==2))?DisplayStyle.Flex:DisplayStyle.None;
                _cameraDebugPanel.EnableInClassList("crop-editor-active",fullCrop);
            }
            _diagnosticRow?.EnableInClassList("crop-editor-active",fullCrop);
            if(_cropLayer!=null){_cropLayer.style.display=fullCrop?DisplayStyle.Flex:DisplayStyle.None;_cropLayer.MarkDirtyRepaint();}
            if(_trackingPreviewToggle!=null)_trackingPreviewToggle.style.display=_activeTab==2&&!fullCrop?DisplayStyle.Flex:DisplayStyle.None;
            if(!WantsTrackingPreview)ClearTrackingPreview();
            if(!WantsFaceCorrespondence){ClearFaceInput();_avatarFaceOverlay?.SetPoints(null,null);}
        }
        void SyncCameraFields()
        {
            _syncingCamera=true;
            void Sync(FloatField[] fields,Vector3 value){if(fields==null)return;for(int i=0;i<3;i++)fields[i].SetValueWithoutNotify(Mathf.Round(value[i]*100)/100f);}
            Sync(_virtualPosition,_camera.Position);
            Sync(_virtualRotation,new Vector3(_camera.Pitch,_camera.Yaw,_camera.Roll));
            _projection?.SetValueWithoutNotify(_camera.Orthographic?"平行":"透視");
            _fov?.SetValueWithoutNotify(_camera.Fov);
            _orientation?.Refresh();
            _syncingCamera=false;
        }
        void CameraControls(VisualElement parent)
        {
            var box=Section(parent,"仮想カメラ");
            var titleRow=box.parent.Q("section-actions");
            var reset=IconButton("ic_system_rotate-counterclockwise_01","視点リセット",()=>Edit(()=>{_camera.ResetPose();SyncCameraFields();}));
            reset.AddToClassList("section-reset");titleRow.Add(reset);
            FloatField[] Coordinates(string label,string name,System.Action<Vector3> change)
            {
                var caption=new Label(label);caption.AddToClassList("coordinate-label");box.Add(caption);_contextTips.Attach(box,caption,name=="virtual-position"?"XYZの座標をメートル単位で指定します。":"XYZ軸の回転を度数で指定します。");
                var row=new VisualElement();row.AddToClassList("coordinate-row");row.name=name;box.Add(row);
                var result=new FloatField[3];
                for(int i=0;i<3;i++)
                {
                    var field=new FloatField(new[]{"X","Y","Z"}[i]){isDelayed=true};field.AddToClassList("axis-field");result[i]=field;row.Add(field);
                    field.RegisterValueChangedCallback(_=>{if(!_syncingCamera){Edit(()=>{change(new Vector3(result[0].value,result[1].value,result[2].value));SyncCameraFields();});}});
                }
                return result;
            }
            _virtualPosition=Coordinates("位置 (m)","virtual-position",v=>_camera.SetPosition(v));
            _virtualRotation=Coordinates("回転 (°)","virtual-rotation",v=>{_camera.Pitch=Mathf.Clamp(v.x,-89,89);_camera.Yaw=Mathf.Repeat(v.y+180,360)-180;_camera.Roll=Mathf.Repeat(v.z+180,360)-180;});
            _projection=Choice(box,"投影",new[]{"透視","平行"},0);_projection.RegisterValueChangedCallback(e=>{if(!_syncingCamera)Edit(()=>_camera.Orthographic=_projection.index==1);});
            _contextTips.Attach(box,_projection,"透視は遠近感があり、平行は距離で大きさが変わりません。");
            _fov=new Slider("FOV",15,90){value=_camera.Fov,showInputField=true};box.Add(_fov);
            _fov.RegisterValueChangedCallback(e=>{if(!_syncingCamera)Edit(()=>_camera.Fov=e.newValue);});
            _fov.RegisterCallback<PointerDownEvent>(_=>BeginEdit(),TrickleDown.TrickleDown);
            _fov.RegisterCallback<PointerUpEvent>(_=>EndEdit(),TrickleDown.TrickleDown);
            _fov.RegisterCallback<PointerCaptureOutEvent>(_=>EndEdit());
            _contextTips.Attach(box,_fov,"仮想カメラの垂直画角。小さいほど望遠になります。");
            SyncCameraFields();
        }
        Bounds AvatarOrbitBounds()
        {
            var model=_avatar?_avatar.Avatar:null;
            if(_orbitBoundsAvatar!=(UnityEngine.Object)model)
            {
                _orbitBoundsAvatar=model;
                _orbitBounds=new Bounds(new Vector3(0,.92f,0),new Vector3(1,1.8f,.6f));
                if(model){
                    bool found=false;
                    foreach(var renderer in model.GetComponentsInChildren<Renderer>())
                        if(renderer.enabled){if(!found){_orbitBounds=renderer.bounds;found=true;}else _orbitBounds.Encapsulate(renderer.bounds);}
                }
            }
            return _orbitBounds;
        }
        void FrameAvatar()
        {
            Edit(()=>{
                float aspect=_output?(float)_output.width/_output.height:1.7778f;
                _camera.Frame(AvatarOrbitBounds(),aspect);SyncCameraFields();
            });
        }
        void BindGizmo(VisualElement viewport)
        {
            var tools=SceneNavigationButton.Toolbar(viewport);
            var frame=SceneNavigationButton.Create(SceneNavigationButton.Tool.Frame,"アバターにフォーカス","F",FrameAvatar);frame.name="scene-frame";tools.Add(frame);
            var reset=SceneNavigationButton.Create(SceneNavigationButton.Tool.Reset,"仮想カメラをリセット",null,()=>Edit(()=>{_camera.ResetPose();SyncCameraFields();}));
            reset.name="scene-reset";tools.Add(reset);
            viewport.Add(tools);viewport.focusable=true;
            _orientation=new SceneOrientationGizmo(()=>_camera.Rotation,
                angles=>Edit(()=>{_camera.SetOrbitAngles(angles.x,angles.y,0,AvatarOrbitBounds().center);SyncCameraFields();}),
                ()=>_camera.Orthographic,()=>Edit(()=>{_camera.Orthographic=!_camera.Orthographic;SyncCameraFields();}));
            viewport.Add(_orientation);
            int pointer=-1,mode=0;Vector2 last=default;Vector3 orbitAnchor=default;
            void EndNavigation(){
                int id=pointer;pointer=-1;
                if(id>=0&&viewport.HasPointerCapture(id))viewport.ReleasePointer(id);
                if(id>=0)EndEdit();
            }
            _cancelVirtualNavigation=EndNavigation;
            viewport.RegisterCallback<FocusOutEvent>(_=>EndNavigation());
            viewport.RegisterCallback<DetachFromPanelEvent>(_=>EndNavigation());
            viewport.RegisterCallback<PointerDownEvent>(e=>{
                if(e.target!=viewport&&e.target is not Image)return;
                if(e.button!=0&&e.button!=1&&e.button!=2)return;
                if(pointer>=0)return;
                mode=e.button==2?1:e.altKey&&e.button==1?2:e.altKey?0:e.button==1?0:1;
                pointer=e.pointerId;last=e.position;orbitAnchor=AvatarOrbitBounds().center;viewport.Focus();BeginEdit();viewport.CapturePointer(pointer);e.StopPropagation();
            });
            viewport.RegisterCallback<PointerMoveEvent>(e=>{
                if(e.pointerId!=pointer||!viewport.HasPointerCapture(pointer))return;
                Vector2 d=(Vector2)e.position-last;last=e.position;
                if(mode==0)_camera.OrbitAround(d,orbitAnchor);else if(mode==1)_camera.Pan(d,Mathf.Min(viewport.contentRect.height,viewport.contentRect.width*_output.height/_output.width));else _camera.Zoom(-(d.x+d.y)*.015f);
                SyncCameraFields();e.StopPropagation();
            });
            viewport.RegisterCallback<PointerUpEvent>(e=>{if(pointer==e.pointerId){EndNavigation();e.StopPropagation();}});
            viewport.RegisterCallback<PointerCaptureOutEvent>(_=>EndNavigation());
            viewport.RegisterCallback<PointerCancelEvent>(_=>EndNavigation());
            viewport.RegisterCallback<WheelEvent>(e=>{
                Edit(()=>{_camera.Zoom(e.delta.y*.07f);SyncCameraFields();});
                e.StopPropagation();
            });
        }
        void CalibrationControls(VisualElement parent)
        {
            var box=Section(parent,"配置・FOV");
            FloatField Field(string label,float value,string tip=null){var f=new FloatField(label){value=value,isDelayed=true};box.Add(f);if(tip!=null)_contextTips.Attach(box,f,tip);return f;}
            var side=Field("左右位置 (cm)",_calibration.SideOffsetCm,"目の中心からの左右の距離です。");
            var height=Field("目との高低差 (cm)",_calibration.HeightOffsetCm,"目の高さより上なら正、下なら負で入力します。");
            var distance=Field("距離 (cm)",_calibration.DistanceCm,"顔の位置からカメラまでの前方距離です。");
            var pitch=Field("傾き (°)",_calibration.Pitch);
            var yaw=Field("左右回転 (°)",_calibration.Yaw);
            var roll=Field("回転 (°)",_calibration.Roll);
            var hfov=Field("水平FOV",_calibration.HorizontalFov,"カメラの水平画角。内部パラメータを取得できない場合は機種の仕様値を入力します。");_horizontalFovField=hfov;hfov.name="physical-horizontal-fov";
            var vfov=Field("垂直FOV",_calibration.VerticalFov,"カメラの垂直画角。内部パラメータを取得できない場合は機種の仕様値を入力します。");_verticalFovField=vfov;vfov.name="physical-vertical-fov";
            var auto=new Toggle("FOV自動取得"){value=_autoFov,name="fov-auto-toggle"};_autoFovToggle=auto;box.Add(auto);_fovSource=new Label("手動");box.Add(_fovSource);
            _contextTips.Attach(box,auto,"実際のカメラが内部パラメータを提供する場合は画角を自動算出します。非対応機種は手動入力できます。");
            auto.RegisterValueChangedCallback(e=>Edit(()=>{_autoFov=e.newValue;UpdateCameraIntrinsics();}));
            var mirror=new Toggle("反転"){value=_calibration.Mirror};box.Add(mirror);
            _syncCalibrationFields=()=>{
                side.SetValueWithoutNotify(_calibration.SideOffsetCm);height.SetValueWithoutNotify(_calibration.HeightOffsetCm);distance.SetValueWithoutNotify(_calibration.DistanceCm);
                pitch.SetValueWithoutNotify(_calibration.Pitch);yaw.SetValueWithoutNotify(_calibration.Yaw);roll.SetValueWithoutNotify(_calibration.Roll);
                hfov.SetValueWithoutNotify(_calibration.HorizontalFov);vfov.SetValueWithoutNotify(_calibration.VerticalFov);
                mirror.SetValueWithoutNotify(_calibration.Mirror);_physicalViewport?.Refresh();
            };
            void Change(){
                _calibration.SetPlacement(height.value,distance.value,pitch.value,yaw.value,roll.value,hfov.value,vfov.value,mirror.value,side.value);
                _syncCalibrationFields();
            }
            foreach(var f in new[]{side,height,distance,pitch,yaw,roll})f.RegisterValueChangedCallback(_=>Edit(Change));
            hfov.RegisterValueChangedCallback(_=>{if(!_driverFovApplied)Edit(()=>{_manualHfov=hfov.value;Change();_manualHfov=_calibration.HorizontalFov;});});
            vfov.RegisterValueChangedCallback(_=>{if(!_driverFovApplied)Edit(()=>{_manualVfov=vfov.value;Change();_manualVfov=_calibration.VerticalFov;});});
            mirror.RegisterValueChangedCallback(_=>Edit(Change));
            box.Add(new Button(()=>{pitch.value=_calibration.SuggestedPitch;}){text="配置から傾きを計算"});
            var estimate=new Button(()=>EstimatePlacement()){text="トラッキングから配置を推定",name="estimate-calibration"};
            box.Add(estimate);_contextTips.Attach(box,estimate,"検出した両目の位置と大きさから、アバターの配置を概算します。角度と画角は維持します。");
            var neutral=Section(parent,"ニュートラル校正");
            _calibrationState=new Label("未校正");neutral.Add(_calibrationState);
            var row=new VisualElement();row.AddToClassList("row");neutral.Add(row);
            var calibrate=new Button(()=>{
                var sample=_sensing?.Latest;
                if(_sensing!=null&&_sensing.Active&&sample!=null&&sample.Frame.TimestampSeconds>=_cropChangedAt&&Time.realtimeSinceStartupAsDouble-sample.Frame.TimestampSeconds<.75&&_calibration.CaptureNeutral(sample.Frame))
                {_calibrationState.text="校正済み";_avatar.ResetBodyHeadReference();_smoothedFace=default;}
                else _calibrationState.text="顔を検出できません";
            }){text="校正"};
            row.Add(calibrate);
            row.Add(new Button(()=>{_calibration.ResetNeutral();_calibrationState.text="未校正";}){text="リセット"});
            _contextTips.Attach(neutral,row,"カメラ正面を自然に見た状態で校正を押すと、姿勢と視線の基準を記録します。");
            FaceCorrespondenceControls(parent);
        }
        void FaceCorrespondenceControls(VisualElement parent)
        {
            var box=Section(parent,"顔の対応点");
            _faceCorrespondenceToggle=new Toggle("対応点表示"){name="face-correspondence-toggle"};
            box.Add(_faceCorrespondenceToggle);
            _faceCorrespondenceToggle.RegisterValueChangedCallback(e=>{
                if(e.newValue&&!_faceCorrespondence.HasAnchors)_faceCorrespondence.Bind(_avatar,_loadedAvatarPath);
                RefreshFaceCorrespondenceStatus();RefreshCameraPreview(true);
            });
            _faceCorrespondenceStatus=new Label("VRM未読込"){name="face-correspondence-status"};
            _faceCorrespondenceStatus.style.whiteSpace=WhiteSpace.Normal;box.Add(_faceCorrespondenceStatus);
            var auto=new Button(()=>{
                _faceCorrespondence.Bind(_avatar,_loadedAvatarPath,true);
                _faceCorrespondenceToggle.value=true;RefreshFaceCorrespondenceStatus();
            }){name="face-correspondence-auto",text="対応点を自動推定"};box.Add(auto);
            _contextTips.Attach(box,auto,"眼球ボーンと口角モーフの変形領域から推定。右のアバター画像の点をドラッグして補正できます。番号は1 左目、2 右目、3 左口角、4 右口角。目と口の推定点はモデル固有の座標で保存され、メッシュは編集しません。");
            var row=new VisualElement();row.AddToClassList("row");box.Add(row);
            var neutral=new Button(()=>{
                if(_faceCorrespondence.CaptureNeutral(FreshFaceSample()))RefreshFaceCorrespondenceStatus();
                else _faceCorrespondenceStatus.text="新しい顔の検出が必要";
            }){text="無表情を記録",name="face-correspondence-neutral"};
            var smile=new Button(()=>{
                if(_faceCorrespondence.CaptureReference(FreshFaceSample()))RefreshFaceCorrespondenceStatus();
                else _faceCorrespondenceStatus.text="無表情を記録し、同じ顔向きで笑顔に";
            }){text="笑顔を記録",name="face-correspondence-reference"};
            row.Add(neutral);row.Add(smile);
            box.Add(new Button(()=>{_faceCorrespondence.ResetResponse();RefreshFaceCorrespondenceStatus();}){text="反応校正をリセット",name="face-correspondence-reset"});
            _contextTips.Attach(box,row,"無表情と基準笑顔で口角の上昇量を個別に校正します。人の顔の検出値はこのセッションだけに保持。VRMのモーフがない場合は口角は変形しません。");
        }
        void RefreshFaceCorrespondenceStatus()
        {
            if(_faceCorrespondenceStatus==null)return;
            string model=!_faceCorrespondence.HasAnchors?"VRMと眼球ボーンが必要":_faceCorrespondence.EstimatedFromMorph?"推定済み（口角モーフ）":"概算（口角を手動補正）";
            string response=_faceCorrespondence.ReferenceReady?"反応校正済み":_faceCorrespondence.NeutralReady?"笑顔の記録待ち":"反応未校正";
            _faceCorrespondenceStatus.text=model+" / "+response;
        }
        SensingSample FreshFaceSample()
        {
            var sample=_sensing?.Latest;
            return _capture!=null&&_capture.Active&&_sensing!=null&&_sensing.Active&&sample!=null&&sample.Frame.HasFace&&
                sample.Frame.TimestampSeconds>=_cropChangedAt&&Time.realtimeSinceStartupAsDouble-sample.Frame.TimestampSeconds<=.75?sample:null;
        }
        bool ShowFaceInput(SensingSample sample)
        {
            if(!WantsFaceCorrespondence||sample?.Source==null||sample.Source.Sequence!=sample.Frame.Sequence||
                sample.Source.TimestampSeconds!=sample.Frame.TimestampSeconds||!FaceCorrespondence.TryObserved(sample,out var points))return false;
            if(!_showingFaceInput){_cameraDebugImage.image=null;_cameraDebug.Clear();_showingFaceInput=true;}
            _cameraDebug.UpdateFrame(sample.Source);_cameraDebugImage.image=_cameraDebug.Texture;
            CameraDebugPreview.Dimensions(sample.Source,out int w,out int h);
            _cameraDebugStatus.text=$"推論画像 {w} × {h}";
            _physicalViewport?.SetInputAspect((float)w/h);_physicalViewport?.SetComparisonCrop(_crop.Bounds);
            _cameraPreviewTitle.text="推論画像（顔対応点）";
            _observedFaceOverlay?.SetPoints(_cameraDebug.Texture,points);
            return true;
        }
        void ClearFaceInput()
        {
            _observedFaceOverlay?.SetPoints(null,null);
            if(_showingFaceInput){_showingFaceInput=false;if(_cameraDebugImage!=null)_cameraDebugImage.image=null;_cameraDebug?.Clear();}
            _physicalViewport?.SetComparisonCrop(new Rect(0,0,1,1));
            if(_activeTab==3&&_cameraPreviewTitle!=null)_cameraPreviewTitle.text="実カメラ（全体）";
        }
        void RefreshAvatarFacePoints()
        {
            if(_avatarFaceOverlay==null)return;
            if(WantsFaceCorrespondence&&_faceCorrespondence.TryProjected(_physicalViewport?.ComparisonCamera,_smoothedFace,out var points))
                _avatarFaceOverlay.SetPoints(_physicalViewport.ComparisonTexture,points);
            else _avatarFaceOverlay.SetPoints(null,null);
        }

        void UpdateCameraIntrinsics()=>ApplyCameraIntrinsics(_capture?.Intrinsics);
        internal void ApplyCameraIntrinsics(CameraIntrinsics? native)
        {
            if(_horizontalFovField==null||_verticalFovField==null)return;
            bool automatic=_autoFov&&native.HasValue&&native.Value.HorizontalFov>=1&&native.Value.HorizontalFov<=179&&native.Value.VerticalFov>=1&&native.Value.VerticalFov<=179;
            bool restore=_driverFovApplied&&!automatic;
            if(automatic){
                var data=native.Value;
                if(!_driverFovApplied||Mathf.Abs(_calibration.HorizontalFov-(float)data.HorizontalFov)>.01f||Mathf.Abs(_calibration.VerticalFov-(float)data.VerticalFov)>.01f){
                    _calibration.SetPlacement(_calibration.HeightOffsetCm,_calibration.DistanceCm,_calibration.Pitch,_calibration.Yaw,_calibration.Roll,(float)data.HorizontalFov,(float)data.VerticalFov,_calibration.Mirror,_calibration.SideOffsetCm);
                    _syncCalibrationFields?.Invoke();
                }
                _fovSource.text="自動";
                _fovSource.tooltip=$"{data.Width} × {data.Height} · {data.Source}";
            }
            else
            {
                if(restore){_calibration.SetPlacement(_calibration.HeightOffsetCm,_calibration.DistanceCm,_calibration.Pitch,_calibration.Yaw,_calibration.Roll,_manualHfov,_manualVfov,_calibration.Mirror,_calibration.SideOffsetCm);_syncCalibrationFields?.Invoke();}
                _fovSource.text=_autoFov?"手動（未取得）":"手動";
                _fovSource.tooltip=null;
            }
            if(_driverFovApplied!=automatic){_horizontalFovField.SetEnabled(!automatic);_verticalFovField.SetEnabled(!automatic);}
            _driverFovApplied=automatic;
        }
        void ApplyCalibrationPlacement(Vector3 position,Vector3 rotation)
        {
            _calibration.SetPlacement(position.y,position.z,rotation.x,rotation.y,rotation.z,_calibration.HorizontalFov,_calibration.VerticalFov,_calibration.Mirror,position.x);
            _syncCalibrationFields?.Invoke();
        }
        void EstimatePlacement(){
            var sample=_sensing?.Latest;
            if(_sensing==null||!_sensing.Active||sample==null||sample.Frame.TimestampSeconds<_cropChangedAt||
                Time.realtimeSinceStartupAsDouble-sample.Frame.TimestampSeconds>.75||
                !_physicalViewport.TryEstimatePlacement(sample,_crop.Bounds,out var placement)){
                SetStatus("推定できません：VRMと新しい顔トラッキングが必要");return;
            }
            Edit(()=>ApplyCalibrationPlacement(placement,new Vector3(_calibration.Pitch,_calibration.Yaw,_calibration.Roll)));
            SetStatus("配置を推定しました");
        }
        void CropControls(VisualElement tracking)
        {
            var box=Section(tracking,"入力Crop");
            _cropEditButton=new Button(()=>SetCropEditing(!_cropEditing)){text="範囲編集",name="crop-edit"};
            box.Add(_cropEditButton);
            _contextTips.Attach(box,_cropEditButton,"枠内をドラッグして移動し、角や辺をつかんでサイズ変更します。枠外をドラッグすると新しい範囲になります。");
            _cropFields=new FloatField[4];
            var labels=new[]{"X (%)","Y (%)","幅 (%)","高さ (%)"};
            for(int i=0;i<4;i++){
                var f=new FloatField(labels[i]){isDelayed=true,name="crop-field-"+i};_cropFields[i]=f;box.Add(f);
                f.RegisterValueChangedCallback(_=>SetCrop(new Rect(_cropFields[0].value/100,_cropFields[1].value/100,_cropFields[2].value/100,_cropFields[3].value/100)));
            }
            box.Add(new Button(()=>SetCrop(new Rect(0,0,1,1))){text="リセット"});
            SyncCropFields();
        }
        void InputAdjustmentControls(VisualElement tracking)
        {
            var box=Section(tracking,"入力補正");
            _inputSliders=new Slider[4];
            var names=new[]{"明るさ","コントラスト","ガンマ","彩度"};
            var ranges=new[]{new Vector2(-.5f,.5f),new Vector2(.5f,2),new Vector2(.5f,2),new Vector2(0,2)};
            var neutral=CameraImageAdjustments.Neutral;
            for(int i=0;i<4;i++){
                int index=i;
                _inputSliders[i]=AddSlider(box,names[i],ranges[i].x,ranges[i].y,neutral[i],value=>{
                    var next=_inputAdjustment.Values;next[index]=value;ApplyInputAdjustment(next);
                });
                _inputSliders[i].name="input-adjustment-"+i;
            }
            box.Add(new Button(()=>ApplyInputAdjustment(CameraImageAdjustments.Neutral)){text="リセット",name="input-adjustment-reset"});
        }
        void ApplyInputAdjustment(Vector4 values)
        {
            bool changed=_inputAdjustment.Set(values);
            if(_inputSliders!=null)for(int i=0;i<4;i++)_inputSliders[i].SetValueWithoutNotify(_inputAdjustment.Values[i]);
            if(!changed)return;
            // Previous inference belongs to the earlier image processing settings.
            _cropChangedAt=Time.realtimeSinceStartupAsDouble;
            _smoothedFace=default;RefreshCameraPreview(true);
        }
        CameraFrame ProcessInput(CameraFrame frame)=>_inputAdjustment.Apply(_crop.Apply(frame));
        void SyncCropFields(Rect? draft=null){
            if(_cropFields==null)return;var r=draft??_crop.Bounds;
            var values=new[]{r.x,r.y,r.width,r.height};
            for(int i=0;i<4;i++)_cropFields[i].SetValueWithoutNotify(Mathf.Round(values[i]*1000)/10);
        }
        void SetCrop(Rect r)=>Edit(()=>ApplyCrop(r));
        void ApplyCrop(Rect r)
        {
            var before=_crop.Bounds;
            try{_crop.SetBounds(r);}catch(System.ArgumentException){SyncCropFields();return;}
            SyncCropFields();_cropLayer?.MarkDirtyRepaint();
            if(before==_crop.Bounds)return;
            _cropChangedAt=Time.realtimeSinceStartupAsDouble;
            _calibration.ResetNeutral();_avatar.ResetBodyHeadReference();_faceCorrespondence.ResetResponse();RefreshFaceCorrespondenceStatus();if(_calibrationState!=null)_calibrationState.text="未校正";
            _smoothedFace=default;
            if(!_cropEditing)RefreshCameraPreview(true);
        }
        void SetCropEditing(bool edit){
            _cropEditing=edit;CancelCropDrag();
            if(_cropEditButton!=null)_cropEditButton.text=edit?"編集完了":"範囲編集";
            if(edit&&_cameraDebugToggle!=null)_cameraDebugToggle.value=true;
            SyncDiagnostics();RefreshCameraPreview(true);
        }
        bool WantsTrackingPreview=>_activeTab==2&&!_cropEditing&&(_cameraDebugToggle?.value??false)&&(_trackingPreviewToggle?.value??false);
        void ClearTrackingPreview()
        {
            _trackingPreviewOverlay?.SetFrame(null,null);
            _shownTrackingSample=null;_nextTrackingReadout=0;
            if(_trackingPreviewData!=null)_trackingPreviewData.style.display=DisplayStyle.None;
        }
        internal bool TryShowTrackingPreview(SensingSample sample,FacePose applied,double now)
        {
            if(!WantsTrackingPreview||sample?.Source==null||sample.Source.Sequence!=sample.Frame.Sequence||
                sample.Source.TimestampSeconds!=sample.Frame.TimestampSeconds||
                now-sample.Frame.TimestampSeconds>.75||sample.Frame.TimestampSeconds<_cropChangedAt)
            {ClearTrackingPreview();return false;}
            // Use the exact source snapshot, not a newer capture frame. A cropped source is already cropped.
            _cameraDebug.UpdateFrame(sample.Source);
            _cameraDebugImage.image=_cameraDebug.Texture;
            _trackingPreviewOverlay.SetFrame(sample.Frame,_cameraDebug.Texture);
            _trackingPreviewData.style.display=DisplayStyle.Flex;
            if(!ReferenceEquals(_shownTrackingSample,sample)||now>=_nextTrackingReadout)
            {
                _shownTrackingSample=sample;_nextTrackingReadout=now+.15;
                CameraDebugPreview.Dimensions(sample.Source,out int w,out int h);
                _cameraDebugStatus.text=$"推論画像 {w} × {h} · {sample.InferenceMilliseconds:F1}ms";
                var f=sample.Frame;
                var e=_avatar.BodyHeadActive?_avatar.BodyHeadAngles:applied.Rotation.eulerAngles;
                float Signed(float a)=>Mathf.DeltaAngle(0,a);
                string head=(_avatar.BodyHeadActive||_headChannel.value&&f.HasFace)?$"{Signed(e.x):F0} / {Signed(e.y):F0} / {Signed(e.z):F0}°":"—";
                string gaze=applied.HasGaze?$"{applied.GazeDegrees.x:F0} / {applied.GazeDegrees.y:F0}°":"—";
                string blink=_blinkChannel.value&&f.HasFace?$"{applied.BlinkLeft*100:F0} / {applied.BlinkRight*100:F0}%":"—";
                string smile=_smileChannel.value&&f.HasFace?$"{applied.SmileLeft*100:F0}/{applied.SmileRight*100:F0}%":"—";
                string jaw=_mic.Active?$"{_mic.Weight*100:F0}% (Mic)":_blinkChannel.value&&f.HasFace?$"{applied.Jaw*100:F0}%":"—";
                _trackingPreviewData.text=$"検出  顔 {f.FaceLandmarks.Count} · 手 {f.Hands.Count} · 体 {(f.HasBody?"✓":"—")}\n適用  頭部{(_avatar.BodyHeadActive?"（姿勢）":"（顔）")} {head}\n視線 XY {gaze}\n瞬き L/R {blink} · 口 {jaw}\n口角 {smile} · 手指 {(_handChannel.value?"ON":"OFF")}";
            }
            return true;
        }
        void RefreshCameraPreview(bool clear=false){
            if(_cameraDebug==null||_cameraDebugImage==null)return;
            if(clear){ClearTrackingPreview();ClearFaceInput();_cameraDebugImage.image=null;_cameraDebug.Clear();}
            bool comparing=_activeTab==3;
            if(comparing&&ShowFaceInput(FreshFaceSample()))return;
            ClearFaceInput();
            if(!comparing&&(_cameraDebugToggle==null||!_cameraDebugToggle.value||_activeTab!=2))return;
            var frame=_capture?.LatestFrame;
            if(frame==null||Time.realtimeSinceStartupAsDouble-frame.TimestampSeconds>1){ClearTrackingPreview();return;}
            if(WantsTrackingPreview&&_sensing!=null&&_sensing.Active&&TryShowTrackingPreview(_shownTrackingSample,_smoothedFace,Time.realtimeSinceStartupAsDouble))return;
            UpdatePreviewFrame(frame,comparing);
        }
        internal void UpdatePreviewFrame(CameraFrame frame,bool comparing)
        {
            ClearTrackingPreview();ClearFaceInput();
            if(comparing)
            {
                CameraDebugPreview.Dimensions(frame,out int w,out int h);
                _physicalViewport?.SetInputAspect((float)w/h);
            }
            _cameraDebug.UpdateFrame(comparing||_cropEditing?frame:ProcessInput(frame));
            _cameraDebugImage.image=_cameraDebug.Texture;
            _cropLayer?.MarkDirtyRepaint();
        }
        Rect CropImageRect(){
            if(_cropLayer==null||_cameraDebugImage?.image==null)return default;
            var size=_cropLayer.contentRect.size;var t=_cameraDebugImage.image;
            if(size.x<1||size.y<1||t.width<1||t.height<1)return default;
            float k=Mathf.Min(size.x/t.width,size.y/t.height);
            Vector2 dim=new Vector2(t.width*k,t.height*k);
            return new Rect((size-dim)*.5f,dim);
        }
        void CancelCropDrag()
        {
            _cropDragging=false;_cropDragMode=CropDragMode.None;_cropHover=CropDragMode.None;
            int pointer=_cropPointer;_cropPointer=-1;
            if(_cropLayer!=null&&pointer>=0&&_cropLayer.HasPointerCapture(pointer))_cropLayer.ReleasePointer(pointer);
            SyncCropFields();_cropLayer?.MarkDirtyRepaint();
        }
        void BindCropOverlay()
        {
            _cropLayer=new VisualElement(){name="camera-crop-overlay"};_cropLayer.AddToClassList("camera-crop-overlay");
            _cameraPreviewSurface.Add(_cropLayer);
            _cropLayer.generateVisualContent+=ctx=>{
                var r=CropImageRect();if(r.width<1||r.height<1)return;
                var c=_cropDragging?_cropDraft:_crop.Bounds;
                var box=CropDragGeometry.ToDisplay(r,c);
                var pen=ctx.painter2D;
                void Fill(Rect q,Color color){if(q.width<=0||q.height<=0)return;pen.fillColor=color;pen.BeginPath();pen.MoveTo(q.min);pen.LineTo(new Vector2(q.xMax,q.yMin));pen.LineTo(q.max);pen.LineTo(new Vector2(q.xMin,q.yMax));pen.ClosePath();pen.Fill();}
                var shade=new Color(0,0,0,.55f);
                Fill(new Rect(r.x,r.y,r.width,box.y-r.y),shade);
                Fill(new Rect(r.x,box.yMax,r.width,r.yMax-box.yMax),shade);
                Fill(new Rect(r.x,box.y,box.x-r.x,box.height),shade);
                Fill(new Rect(box.xMax,box.y,r.xMax-box.xMax,box.height),shade);
                var accent=new Color(.32f,.67f,1);
                pen.strokeColor=accent;pen.lineWidth=_cropHover==CropDragMode.Move||_cropDragMode==CropDragMode.Move?3:2;
                pen.BeginPath();pen.MoveTo(box.min);pen.LineTo(new Vector2(box.xMax,box.yMin));pen.LineTo(box.max);pen.LineTo(new Vector2(box.xMin,box.yMax));pen.ClosePath();pen.Stroke();
                void Handle(float x,float y,CropDragMode mode){
                    float size=CropDragGeometry.HandleSize;
                    var outer=new Rect(x-size*.5f-1,y-size*.5f-1,size+2,size+2);
                    Fill(outer,new Color(.07f,.09f,.12f,1));
                    Fill(new Rect(x-size*.5f,y-size*.5f,size,size),_cropHover==mode||_cropDragMode==mode?Color.white:accent);
                }
                if(box.width>1&&box.height>1){
                    Handle(box.xMin,box.yMin,CropDragMode.Left|CropDragMode.Top);
                    Handle(box.xMax,box.yMin,CropDragMode.Right|CropDragMode.Top);
                    Handle(box.xMin,box.yMax,CropDragMode.Left|CropDragMode.Bottom);
                    Handle(box.xMax,box.yMax,CropDragMode.Right|CropDragMode.Bottom);
                    Handle(box.center.x,box.yMin,CropDragMode.Top);Handle(box.center.x,box.yMax,CropDragMode.Bottom);
                    Handle(box.xMin,box.center.y,CropDragMode.Left);Handle(box.xMax,box.center.y,CropDragMode.Right);
                }
            };
            Vector2 first=default;Rect before=default;
            _cropLayer.RegisterCallback<PointerDownEvent>(e=>{
                var r=CropImageRect();if(!_cropEditing||e.button!=0||r.width<1)return;
                before=_crop.Bounds;
                _cropDragMode=CropDragGeometry.Hit(r,before,e.localPosition);
                if(_cropDragMode==CropDragMode.None)return;
                first=CropDragGeometry.ToNormalized(r,e.localPosition);
                _cropDraft=_cropDragMode==CropDragMode.New?new Rect(first,Vector2.zero):before;
                _cropDragging=true;_cropPointer=e.pointerId;_cropLayer.CapturePointer(_cropPointer);
                _cropLayer.MarkDirtyRepaint();e.StopPropagation();
            });
            _cropLayer.RegisterCallback<PointerMoveEvent>(e=>{
                var r=CropImageRect();
                if(r.width<1||r.height<1)return;
                if(!_cropDragging){
                    var hit=CropDragGeometry.Hit(r,_crop.Bounds,e.localPosition);
                    if(hit!=_cropHover){_cropHover=hit;_cropLayer.MarkDirtyRepaint();}
                    return;
                }
                if(e.pointerId!=_cropPointer||!_cropLayer.HasPointerCapture(_cropPointer))return;
                _cropDraft=CropDragGeometry.Apply(before,_cropDragMode,first,CropDragGeometry.ToNormalized(r,e.localPosition));
                SyncCropFields(_cropDraft);_cropLayer.MarkDirtyRepaint();e.StopPropagation();
            });
            _cropLayer.RegisterCallback<PointerLeaveEvent>(_=>{if(!_cropDragging){_cropHover=CropDragMode.None;_cropLayer.MarkDirtyRepaint();}});
            _cropLayer.RegisterCallback<PointerUpEvent>(e=>{
                if(!_cropDragging||e.pointerId!=_cropPointer)return;
                var draft=_cropDraft;var mode=_cropDragMode;
                var r=CropImageRect();
                if(r.width>=1&&r.height>=1)draft=CropDragGeometry.Apply(before,mode,first,CropDragGeometry.ToNormalized(r,e.localPosition));
                CancelCropDrag();
                if(CropDragGeometry.CanCommit(draft,mode))SetCrop(draft);
                e.StopPropagation();
            });
            _cropLayer.RegisterCallback<PointerCaptureOutEvent>(_=>{
                if(_cropDragging)CancelCropDrag();
            });
        }


        void OnEnable()
        {
            _cameraStartQueued=false;_settingsReady=false;_shutdownRequested=false;_shutdownStarted=false;_quitReady=false;_lastShutdownPending=null;
            var args=System.Environment.GetCommandLineArgs();
            bool perf=args.Contains("-vurst-perf-smoke");
            _pacing.Diagnostics=perf;_perfBaseline=perf&&args.Contains("-vurst-perf-baseline");
            _testCameraInstalled=false;_refreshAfterStop=false;_legacyDiscoveryNeeded=false;
            _topology=Application.platform==RuntimePlatform.WindowsPlayer?new CameraTopologyProbe():null;
            _camera.Pacing=_pacing;
            _settingsEnabled=!perf&&!args.Contains("-vurst-smoke")&&!args.Contains("-vurst-spout-validation")&&!args.Contains("-vurst-shutdown-smoke");
            _quitInterceptEnabled=!perf&&!args.Contains("-vurst-smoke")&&!args.Contains("-vurst-spout-validation")&&!args.Contains("-vurst-settings-restart-smoke");
            if(_quitInterceptEnabled)Application.wantsToQuit+=OnWantsToQuit;
            _settingsPath=StudioSettingsStore.DefaultPath;
            int settingsFile=System.Array.IndexOf(args,"-vurst-settings-file");
            if(settingsFile>=0&&settingsFile+1<args.Length&&!string.IsNullOrWhiteSpace(args[settingsFile+1]))
                _settingsPath=System.IO.Path.GetFullPath(args[settingsFile+1]);
            var initial=_settingsEnabled?StudioSettingsStore.Load(_settingsPath):new StudioSettings();
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=60;
            _metricStart=Time.realtimeSinceStartupAsDouble;
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();_keyRoot=root;root.focusable=true;root.RegisterCallback<KeyDownEvent>(HandleEditorKeys,TrickleDown.TrickleDown);
            if (_style) root.styleSheets.Add(_style);
            root.AddToClassList("studio");
            _contextTips=new ContextTips(root);
            _pages.Clear();_tabs.Clear();
            var font=Resources.Load<Font>("VurstUI/LINESeedJP-Regular");
            if(font)root.style.unityFontDefinition=FontDefinition.FromFont(font);
            var header = new VisualElement(); header.AddToClassList("header");
            var brandGroup=new VisualElement{name="brand-group"};brandGroup.AddToClassList("brand-group");
            var brandIcon=new VurstBrandMark();
            brandGroup.Add(brandIcon);
            var brand=new Label(Application.productName){name="brand"};var bold=Resources.Load<Font>("VurstUI/LINESeedJP-Bold");
            if(bold)brand.style.unityFontDefinition=FontDefinition.FromFont(bold);brandGroup.Add(brand);header.Add(brandGroup);
            var tabs=new VisualElement{name="studio-tabs"};tabs.AddToClassList("tabs");header.Add(tabs);
            var spacer=new VisualElement();spacer.style.flexGrow=1;spacer.style.minWidth=0;header.Add(spacer);
            _cameraHeaderButton=CaptureHeader("header-camera-toggle","カメラ",ToggleCameraFromHeader,out _cameraBadge);
            _trackingHeaderButton=CaptureHeader("header-tracking-toggle","トラッキング",ToggleTrackingFromHeader,out _trackingBadge);
            _micHeaderButton=CaptureHeader("header-mic-toggle","マイク",()=>ToggleFromHeader(_micToggle),out _micBadge);
            _spoutHeaderButton=CaptureHeader("header-spout-toggle","Spout",()=>ToggleFromHeader(_spoutToggle),out _spoutBadge);
            header.Add(_cameraHeaderButton);header.Add(_trackingHeaderButton);header.Add(_micHeaderButton);header.Add(_spoutHeaderButton);
            root.Add(header);
            var body = new VisualElement{name="studio-body"};_workspaceBody=body; body.AddToClassList("body"); root.Add(body);
            var preview = new VisualElement(); preview.AddToClassList("preview"); body.Add(preview);
            var viewport=new VisualElement();_virtualViewport=viewport;viewport.AddToClassList("viewport");preview.Add(viewport);
            var image = new Image { image = _output, scaleMode = ScaleMode.ScaleToFit, pickingMode=PickingMode.Ignore }; image.AddToClassList("frame"); viewport.Add(image);
            var local=new Label("ローカル"){pickingMode=PickingMode.Ignore};local.AddToClassList("local-tag");viewport.Add(local);
            BindGizmo(viewport);
            _physicalViewport=new PhysicalCameraViewport(_camera,_avatar,_calibration,()=>_calibration.SideOffsetCm,ApplyCalibrationPlacement,BeginEdit,EndEdit);
            preview.Add(_physicalViewport.Element);
            var splitter=new VisualElement{name="inspector-resize-handle",tooltip="Inspector の幅をドラッグで調整"};
            _inspectorSplitter=splitter;splitter.AddToClassList("inspector-resize-handle");body.Add(splitter);
            var inspector=new VisualElement(){name="studio-inspector"};_inspector=inspector;inspector.AddToClassList("inspector");body.Add(inspector);
            BindInspectorResize(splitter);body.RegisterCallback<GeometryChangedEvent>(_=>ApplyInspectorWidth());
            header.RegisterCallback<GeometryChangedEvent>(evt=>{
                header.EnableInClassList("compact-header",evt.newRect.width<1210);
                header.EnableInClassList("tight-header",evt.newRect.width<890);
            });
            var scene=Page(inspector,tabs,"シーン","ic_media_video-camera_01",0);
            var avatar=Page(inspector,tabs,"アバター","ic_social_user_01",1);
            var tracking=Page(inspector,tabs,"トラッキング","ic_system_eye_01",2);
            var calibration=Page(inspector,tabs,"校正","ic_system_settings-slider",3);
            var audio=Page(inspector,tabs,"音声","ic_media_microphone_01",4);
            var outputPage=Page(inspector,tabs,"出力","ic_system_import_01",5);
            _renderMetric=new Label("0 FPS"){name="render-metric",pickingMode=PickingMode.Ignore};_renderMetric.AddToClassList("metric");preview.Add(_renderMetric);
            _inspectorToggle=new Button(()=>SetInspectorVisible(!_inspectorVisible)){name="inspector-toggle",tooltip="Inspectorを表示"};
            _inspectorToggle.AddToClassList("icon-button");_inspectorToggle.AddToClassList("inspector-toggle");
            var inspectorGlyph=new VisualElement{pickingMode=PickingMode.Ignore};inspectorGlyph.AddToClassList("inspector-symbol");
            var inspectorGlyphPane=new VisualElement{pickingMode=PickingMode.Ignore};inspectorGlyphPane.AddToClassList("inspector-symbol-pane");inspectorGlyph.Add(inspectorGlyphPane);
            _inspectorToggle.Add(inspectorGlyph);header.Add(_inspectorToggle);
            var side=Section(avatar,"VRM");
            var vrmHeader=side.parent.Q("section-actions");
            _load=new Button(ChooseAvatar){name="vrm-file-picker",text="+",tooltip="VRMを追加して読み込む"};
            _load.AddToClassList("vrm-add-button");vrmHeader.Add(_load);
            _avatarHistoryList=new VisualElement{name="vrm-history"};side.Add(_avatarHistoryList);
            RefreshAvatarHistory();
            side=Section(outputPage,"出力");
            _outputResolution=Choice(side,"解像度",new[]{"960 x 540","1280 x 720","1920 x 1080","2560 x 1440"},2);
            _contextTips.Attach(side,_outputResolution,"Spout出力を停止してから解像度を変更できます。");
            _outputResolution.RegisterValueChangedCallback(_=>{
                if(!_sender.enabled)_camera.SetOutputResolution(OutputWidths[_outputResolution.index],OutputHeights[_outputResolution.index]);
            });
            var outputRate=Choice(side,"FPS",new[]{"30","60","120"},1);_outputRateChoice=outputRate;
            outputRate.RegisterValueChangedCallback(_=>Application.targetFrameRate=new[]{30,60,120}[outputRate.index]);
            CameraControls(scene);
            side=Section(scene,"背景");
            _transparent = new Toggle("透過") { value = true }; side.Add(_transparent);
            _contextTips.Attach(side,_transparent,"Spoutの背景を透過にします。");
            _transparent.RegisterValueChangedCallback(evt => _camera.SetBackground(evt.newValue, _background));
            var colors = new VisualElement(); colors.AddToClassList("row"); side.Add(colors);
            AddColor(colors, "暗色", new Color(.12f, .15f, .18f));
            AddColor(colors, "緑", new Color(0, .7f, 0));
            AddColor(colors, "白", Color.white);
            side=Section(tracking,"物理カメラ");

            _capture = new CameraSession();
            _cameraResolution=Choice(side,"取得解像度",new[]{"320 x 240","640 x 480","1280 x 720","1920 x 1080"},1);
            _cameraRate=Choice(side,"取得FPS",new[]{"15","30","60"},1);
            _deviceChoice = new DropdownField("デバイス", new System.Collections.Generic.List<string>{"検出中"}, 0);
            side.Add(_deviceChoice);
            _deviceChoice.RegisterValueChangedCallback(_=>{
                if(!_refreshingDevices&&_devices!=null&&_deviceChoice.index>=0&&_deviceChoice.index<_devices.Count)
                    _preferredDeviceId=_devices[_deviceChoice.index].Id;
            });
            var refresh = IconButton("ic_system_rotate-counterclockwise_01","カメラ一覧を更新",RefreshCameras,"更新"); side.Add(refresh);_cameraRefreshButton=refresh;
            _captureToggle = new Toggle("カメラ入力") { name = "camera-input-toggle" }; side.Add(_captureToggle);
            _cameraStatus = new Label("OFF") { name = "camera-input-status" }; side.Add(_cameraStatus);
            _cameraProvider=new Label("");_cameraProvider.style.display=DisplayStyle.None;side.Add(_cameraProvider);
            _captureToggle.RegisterValueChangedCallback(evt => {
                if (!evt.newValue)
                {
                    _cameraStartQueued=false;
                    _capture.Stop();_deviceControls?.Refresh(_capture);_crop.ClearCache();_inputAdjustment.Clear();_trackingToggle.value=false;
                    _cameraDebugImage.image=null;_cameraDebug.Clear();
                    _cameraStatus.text=_capture.IsStopping?"停止中":"OFF";
                    Debug.Log("VURST_CAMERA_OFF stopping="+_capture.IsStopping);
                    RefreshCameras();
                }
                else RequestCameraStart();
                SyncCameraControls();
            });
            _cameraDebug=new CameraDebugPreview();
            _cameraDebugToggle=new Toggle("カメラプレビュー") { name="camera-debug-toggle" };
            side.Add(_cameraDebugToggle);_contextTips.Attach(side,_cameraDebugToggle,"入力画像と検出点をローカル表示します。OBS出力には含まれません。");
            _deviceControls=new CameraDeviceControlsView(Section(calibration,"機器制御"));
            CropControls(tracking);InputAdjustmentControls(tracking);
            side=Section(tracking,"推論");
            _models=System.IO.Path.Combine(Application.streamingAssetsPath,"Models");
            _sensingResolution=Choice(side,"推論解像度",new[]{"320 max","480 max","640 max","1280 max","Native"},2);
            _contextTips.Attach(side,_sensingResolution,"推論画像の長辺の上限。小さくすると負荷は下がります。");
            var sensingRate=Choice(side,"顔・手FPS",new[]{"10","15","30","60"},2);_sensingRateChoice=sensingRate;
            sensingRate.RegisterValueChangedCallback(_=>{_sensingRate=SensingRates[sensingRate.index];_nextSensingSubmit=0;});
            _bodyRateChoice=Choice(side,"ボディFPS",new[]{"10","15","30","60"},2);
            _bodyRateChoice.RegisterValueChangedCallback(_=>{_bodyRate=SensingRates[_bodyRateChoice.index];_nextBodySubmit=0;});
            _sensing=new SensingSession(()=>SensingProvider.Create(_models,_sensingEdge));
            _sensingAvailable=()=>SensingProvider.IsAvailable(_models);
            _bodySensing=new SensingSession(()=>SensingProvider.CreateBody(_models,_sensingEdge));
            _bodyModeChoice=Choice(side,"ボディ",new[]{"OFF","上半身","全身"},0);_bodyModeChoice.name="body-mode";
            _bodyModeChoice.SetEnabled(SensingProvider.BodyAvailable(_models));
            _contextTips.Attach(side,_bodyModeChoice,"トラッキング中も切り替えられます。上半身は胴体と腕のみ。全身は脚も反映します。検出が途切れると腕は少し保持してAポーズへ戻ります。");
            _bodyModeChoice.RegisterValueChangedCallback(_=>{RefreshBodyMode();SyncCaptureHeader();});
            _trackingToggle=new Toggle("トラッキング") { name="tracking-toggle" }; side.Add(_trackingToggle);
            _trackingStatus=new Label(_sensingAvailable()?"OFF":"モデル未導入") { name="tracking-status" };side.Add(_trackingStatus);
            _contextTips.Attach(side,_trackingToggle,"カメラをONにしてから有効にします。");
            _trackingToggle.RegisterValueChangedCallback(evt=>{
                if(!evt.newValue){_sensing.Stop();StopBody();_faceCorrespondence.ResetResponse();RefreshFaceCorrespondenceStatus();ClearTrackingPreview();RefreshCameraPreview(true);_trackingStatus.text="OFF";_sensingResolution.SetEnabled(true);_bodyModeChoice?.SetEnabled(SensingProvider.BodyAvailable(_models));SyncCaptureHeader();return;}
                _sensingEdge=SensingEdges[_sensingResolution.index];
                if(!_capture.Active||!_sensingAvailable()||!_sensing.TryStart()){
                    _trackingToggle.SetValueWithoutNotify(false);
                    _trackingStatus.text=!_sensingAvailable()?"モデル未導入":!_capture.Active?"カメラをONにしてください":"停止中";
                    SyncCaptureHeader();return;
                }
                _nextSensingSubmit=0;_lastResultIndex=0;_sensingResolution.SetEnabled(false);RefreshBodyMode();
                _trackingStatus.text=_sensing.Status;SyncCaptureHeader();
            });
            var channels=Section(tracking,"部位・平滑化");
            _headChannel=new Toggle("顔向き"){value=true};_bodyHeadNeck=new Toggle("首・頭（ボディ）"){value=true,name="body-head-neck"};_gazeChannel=new Toggle("視線"){value=true};_blinkChannel=new Toggle("瞬き・顎"){value=true};_handChannel=new Toggle("手指"){value=true};
            _smileChannel=new Toggle("口角"){value=true,name="smile-channel"};
            foreach(var c in new[]{_bodyHeadNeck,_headChannel,_gazeChannel,_blinkChannel,_smileChannel,_handChannel})channels.Add(c);
            channels.Add(new Button(()=>_avatar.ResetBodyHeadReference()){text="姿勢基準を取り直す",name="body-head-reference"});
            _contextTips.Attach(channels,_bodyHeadNeck,"肩・耳・鼻から首と頭の姿勢を独立推定します。検出できないときは顔向きへ戻ります。");
            _smileBinding=new Label("VRM未読込");channels.Add(_smileBinding);
            _smileShapeChoice=Choice(channels,"口角シェイプ",new[]{"自動","なし"},0);
            _smileShapeChoice.RegisterValueChangedCallback(_=>{
                _smileShape=_smileShapeChoice.index==0?"":_smileShapeChoice.index==1?"__none":_smileShapeChoice.value;
                _avatar.SetSmileShape(_smileShape);_smileBinding.text=_avatar.SmileBinding;
                _faceCorrespondence.Bind(_avatar,_loadedAvatarPath);RefreshFaceCorrespondenceStatus();
            });
            _smileGainControl=AddSlider(channels,"口角の強さ",0,2,1,v=>_smileGain=v,"対応するBlendShapeを使用します。共通のシェイプは左右に分割します。");
            _gazeGainControl=AddSlider(channels,"視線の強さ",0,2,.65f,v=>_calibration.GazeGain=v,"値を下げると大きすぎる視線の動きを抑えます。");
            _gazeDeadZoneControl=AddSlider(channels,"視線の遊び",0,.3f,.04f,v=>_calibration.GazeDeadZone=v,"中心付近の小さな動きを無視します。");
            _gazeInvertX=new Toggle("視線の左右反転");_gazeInvertY=new Toggle("視線の上下反転");
            channels.Add(_gazeInvertX);channels.Add(_gazeInvertY);
            _gazeInvertX.RegisterValueChangedCallback(e=>_calibration.InvertGazeX=e.newValue);
            _gazeInvertY.RegisterValueChangedCallback(e=>_calibration.InvertGazeY=e.newValue);
            var tuning=Section(tracking,"追従調整（安定 ↔ 追従）");
            SliderInt Region(string label,string id,System.Action<float> setter){
                var slider=new SliderInt(label,0,100){name=id,value=Mathf.RoundToInt(TrackingTuning.Default*100),showInputField=true};
                slider.RegisterValueChangedCallback(e=>setter(e.newValue/100f));tuning.Add(slider);
                _contextTips.Attach(tuning,slider,"左は安定重視、右は素早い追従。揺れ抑制と反応速度を連動させます。");
                return slider;
            }
            _headResponse=Region("首・頭","response-head",v=>_trackingTuning.head=v);
            _gazeResponse=Region("視線","response-gaze",v=>_trackingTuning.gaze=v);
            _expressionResponse=Region("表情","response-expression",v=>_trackingTuning.expression=v);
            _torsoResponse=Region("胴体","response-torso",v=>_trackingTuning.torso=v);
            _armResponse=Region("腕","response-arms",v=>_trackingTuning.arms=v);
            _fingerResponse=Region("手指","response-fingers",v=>_trackingTuning.fingers=v);
            _legResponse=Region("脚","response-legs",v=>_trackingTuning.legs=v);
            CalibrationControls(calibration);
            side=Section(tracking,"計測");
            _performance=new Label("計測待ち");_performance.style.whiteSpace=WhiteSpace.Normal;side.Add(_performance);
            side=Section(audio,"マイク");
            var mic = new Toggle("リップシンク"){name="microphone-toggle"};_micToggle=mic; side.Add(mic);
            mic.RegisterValueChangedCallback(evt => {
                if (!evt.newValue) _mic.StopCapture();
                else if (!_mic.StartCapture()) { mic.SetValueWithoutNotify(false); SetStatus("マイクがありません"); }
                SyncCaptureHeader();
            });
            _micGainControl=AddSlider(side, "感度", 1, 40, 12, v => _mic.Gain = v,"マイク音量に対する口の開き具合です。");
            _meter = new Label("口 0%"); side.Add(_meter);
            side=Section(outputPage,"Spout");
            var output = new Toggle("Spout出力"){name="spout-output-toggle"};_spoutToggle=output;side.Add(output);
            _contextTips.Attach(side,output,"ONにして、OBSのSpoutソースでVURSTを選択します。");
            output.RegisterValueChangedCallback(evt => {
                if (evt.newValue && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D12)
                {
                    output.SetValueWithoutNotify(false); SetStatus("SpoutにはDirect3Dが必要");SyncCaptureHeader(); return;
                }
                // Klak's texture blit can leave its private buffer active.
                if(!evt.newValue) RenderTexture.active=null;
                _sender.enabled = evt.newValue;
                _outputResolution.SetEnabled(!evt.newValue);
                SetStatus(evt.newValue ? "Spout ON" : "Spout OFF");SyncCaptureHeader();
            });
            var diagnosticRow=new VisualElement();_diagnosticRow=diagnosticRow;diagnosticRow.AddToClassList("diagnostic-row");preview.Add(diagnosticRow);
            _cameraDebugPanel=new VisualElement();_cameraDebugPanel.AddToClassList("camera-debug-panel");
            _cameraDebugPanel.style.display=DisplayStyle.None;
            var previewHeader=new VisualElement();previewHeader.AddToClassList("tracking-preview-header");
            _cameraPreviewTitle=(Label)LeftLabel("カメラプレビュー");previewHeader.Add(_cameraPreviewTitle);
            _trackingPreviewToggle=new Toggle("検出点"){name="tracking-preview-toggle",value=true,tooltip="推論に使った画像と検出点・適用値をローカル表示"};
            previewHeader.Add(_trackingPreviewToggle);_cameraDebugPanel.Add(previewHeader);
            _trackingPreviewToggle.RegisterValueChangedCallback(_=>RefreshCameraPreview(true));
            _trackingPreviewChannel=Choice(previewHeader,"",new[]{"顔・手","ボディ"},0);
            _trackingPreviewChannel.RegisterValueChangedCallback(_=>RefreshCameraPreview(true));
            _cameraDebugImage=new Image{scaleMode=ScaleMode.ScaleToFit};_cameraDebugImage.AddToClassList("camera-debug-image");
            var previewBody=new VisualElement();previewBody.AddToClassList("tracking-preview-body");_cameraDebugPanel.Add(previewBody);
            _cameraPreviewSurface=new VisualElement();_cameraPreviewSurface.AddToClassList("camera-preview-surface");previewBody.Add(_cameraPreviewSurface);
            _cameraDebugImage.pickingMode=PickingMode.Ignore;_cameraPreviewSurface.Add(_cameraDebugImage);
            _trackingPreviewOverlay=new TrackingPreviewOverlay();_cameraPreviewSurface.Add(_trackingPreviewOverlay);BindCropOverlay();
            _observedFaceOverlay=new FaceCorrespondenceOverlay("observed-face-overlay",false);_cameraPreviewSurface.Add(_observedFaceOverlay);
            _trackingPreviewData=new Label{name="tracking-preview-data"};_trackingPreviewData.AddToClassList("tracking-preview-data");
            _trackingPreviewData.style.display=DisplayStyle.None;previewBody.Add(_trackingPreviewData);
            _cameraDebugStatus=new Label("入力待ち");_cameraDebugPanel.Add(_cameraDebugStatus);
            diagnosticRow.Add(_cameraDebugPanel);
            _calibrationComparisonPanel=new VisualElement{name="calibration-comparison-panel"};
            _calibrationComparisonPanel.AddToClassList("camera-debug-panel");
            _calibrationComparisonPanel.style.display=DisplayStyle.None;
            _calibrationComparisonPanel.Add(LeftLabel("アバター（物理カメラ）"));
            _comparisonImage=new Image{name="calibration-comparison-image",image=_physicalViewport.ComparisonTexture,scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};
            _comparisonImage.AddToClassList("camera-debug-image");
            var comparisonSurface=new VisualElement();comparisonSurface.AddToClassList("camera-preview-surface");
            comparisonSurface.style.flexBasis=0;comparisonSurface.style.flexGrow=1;comparisonSurface.style.minWidth=0;comparisonSurface.style.minHeight=0;
            comparisonSurface.Add(_comparisonImage);
            _avatarFaceOverlay=new FaceCorrespondenceOverlay("avatar-face-overlay",true);
            _avatarFaceOverlay.Correct=(index,point)=>{
                if(_faceCorrespondence.CorrectProjected(_physicalViewport.ComparisonCamera,_smoothedFace,index,point))RefreshAvatarFacePoints();
            };
            comparisonSurface.Add(_avatarFaceOverlay);_calibrationComparisonPanel.Add(comparisonSurface);
            _comparisonStatus=new Label("VRM未読込");_calibrationComparisonPanel.Add(_comparisonStatus);
            diagnosticRow.Add(_calibrationComparisonPanel);

            _cameraDebugToggle.RegisterValueChangedCallback(evt=>{
                SyncDiagnostics();
                if(!evt.newValue){if(_cropEditing)SetCropEditing(false);_cameraDebugImage.image=null;_cameraDebug.Clear();} else RefreshCameraPreview(true);
            });
            _status = new Label("VRM未読込") { name = "status",pickingMode=PickingMode.Ignore };
            preview.Add(_status);
            _appInfo=new AppInformationView(root,header,body,()=>_inspectorWidth,SetInspectorWidth);
            RestoreSettings(initial);
            RefreshCameras();SyncCaptureHeader();
            _lastSettingsJson=StudioSettingsStore.Encode(SnapshotSettings());
            _nextSettingsSave=Time.realtimeSinceStartupAsDouble+.5;
            _settingsReady=true;
            if(_settingsEnabled&&!string.IsNullOrWhiteSpace(_loadedAvatarPath))
            {
                if(System.IO.File.Exists(_loadedAvatarPath)&&string.Equals(System.IO.Path.GetExtension(_loadedAvatarPath),".vrm",System.StringComparison.OrdinalIgnoreCase))
                    {
                    var remembered=_loadedAvatarPath;
                    root.schedule.Execute(async ()=>{if(_settingsReady&&_loadedAvatarPath==remembered&&!_avatar.IsLoading)await LoadAvatarAsync(remembered);}).StartingIn(50);
                }
                else SetStatus("前回のVRMが見つかりません");
            }

        }
        internal StudioSettings SnapshotSettings()
        {
            return new StudioSettings {
                avatarPath=_loadedAvatarPath,avatarHistory=(string[])_avatarHistory.Clone(),avatarFaceProfiles=_faceCorrespondence.Snapshot(),cameraId=_preferredDeviceId,
                captureWidth=CameraWidths[_cameraResolution.index],captureFps=CameraRates[_cameraRate.index],
                sensingEdge=SensingEdges[_sensingResolution.index],sensingFps=SensingRates[_sensingRateChoice.index],bodyFps=SensingRates[_bodyRateChoice.index],
                outputWidth=OutputWidths[_outputResolution.index],renderFps=Application.targetFrameRate,activeTab=_activeTab,inspectorVisible=_inspectorVisible,inspectorWidth=_inspectorWidth,collapsedSections=_collapsedSections.OrderBy(x=>x).ToArray(),
                transparent=_transparent.value,background=_background,
                virtualFocus=_camera.Focus,virtualAngles=new Vector3(_camera.Pitch,_camera.Yaw,_camera.Roll),
                virtualDistance=_camera.Distance,virtualFov=_camera.Fov,orthographic=_camera.Orthographic,
                preview=_cameraDebugToggle.value,autoFov=_autoFov,mirror=_calibration.Mirror,
                physicalPosition=new Vector3(_calibration.SideOffsetCm,_calibration.HeightOffsetCm,_calibration.DistanceCm),
                physicalAngles=new Vector3(_calibration.Pitch,_calibration.Yaw,_calibration.Roll),
                manualHorizontalFov=_manualHfov,manualVerticalFov=_manualVfov,crop=_crop.Bounds,
                head=_headChannel.value,gaze=_gazeChannel.value,blink=_blinkChannel.value,hands=_handChannel.value,body=BodyMode!=BodyTrackingMode.Off,bodyMode=(int)BodyMode,bodyHeadNeck=_bodyHeadNeck.value,trackingTuning=_trackingTuning.Clone(),smile=_smileChannel.value,
                gazeGain=_calibration.GazeGain,gazeDeadZone=_calibration.GazeDeadZone,gazeInvertX=_calibration.InvertGazeX,gazeInvertY=_calibration.InvertGazeY,
                smileGain=_smileGain,smileShape=_smileShape,inputAdjustment=_inputAdjustment.Values,
                micGain=_micGainControl.value
            };
        }
        internal void RestoreSettings(StudioSettings settings)
        {
            settings.Sanitize();
            _collapsedSections.Clear();
            foreach(var key in settings.collapsedSections)_collapsedSections.Add(key);
            foreach(var pair in _sectionOpen)pair.Value(!_collapsedSections.Contains(pair.Key));
            _faceCorrespondence.Restore(settings.avatarFaceProfiles);
            _loadedAvatarPath=settings.avatarPath;_avatarHistory=AvatarHistory.Normalize(_loadedAvatarPath,settings.avatarHistory);RefreshAvatarHistory();
            _preferredDeviceId=settings.cameraId;
            _cameraResolution.index=System.Array.IndexOf(CameraWidths,settings.captureWidth);_cameraRate.index=System.Array.IndexOf(CameraRates,settings.captureFps);
            _sensingResolution.index=System.Array.IndexOf(SensingEdges,settings.sensingEdge);_sensingRateChoice.index=System.Array.IndexOf(SensingRates,settings.sensingFps);
            _sensingEdge=settings.sensingEdge;_sensingRate=settings.sensingFps;_bodyRate=settings.bodyFps;_bodyRateChoice.index=System.Array.IndexOf(SensingRates,_bodyRate);
            _outputResolution.index=System.Array.IndexOf(OutputWidths,settings.outputWidth);
            _outputRateChoice.index=System.Array.IndexOf(new[]{30,60,120},settings.renderFps);
            _camera.SetOutputResolution(OutputWidths[_outputResolution.index],OutputHeights[_outputResolution.index]);
            Application.targetFrameRate=settings.renderFps;
            _background=settings.background;_transparent.SetValueWithoutNotify(settings.transparent);_camera.SetBackground(settings.transparent,settings.background);
            _camera.FocusX=settings.virtualFocus.x;_camera.Height=settings.virtualFocus.y;_camera.FocusZ=settings.virtualFocus.z;
            _camera.Pitch=settings.virtualAngles.x;_camera.Yaw=settings.virtualAngles.y;_camera.Roll=settings.virtualAngles.z;
            _camera.Distance=settings.virtualDistance;_camera.Fov=settings.virtualFov;_camera.Orthographic=settings.orthographic;SyncCameraFields();
            _autoFov=settings.autoFov;_autoFovToggle.SetValueWithoutNotify(_autoFov);
            _manualHfov=settings.manualHorizontalFov;_manualVfov=settings.manualVerticalFov;_driverFovApplied=false;
            _calibration.SetPlacement(settings.physicalPosition.y,settings.physicalPosition.z,settings.physicalAngles.x,settings.physicalAngles.y,settings.physicalAngles.z,_manualHfov,_manualVfov,settings.mirror,settings.physicalPosition.x);
            _calibration.ResetNeutral();_calibrationState.text="未校正";_syncCalibrationFields?.Invoke();UpdateCameraIntrinsics();
            SetCrop(settings.crop);
            _headChannel.SetValueWithoutNotify(settings.head);_bodyHeadNeck.SetValueWithoutNotify(settings.bodyHeadNeck);_gazeChannel.SetValueWithoutNotify(settings.gaze);
            _blinkChannel.SetValueWithoutNotify(settings.blink);_handChannel.SetValueWithoutNotify(settings.hands);_bodyModeChoice.SetValueWithoutNotify(_bodyModeChoice.choices[SensingProvider.BodyAvailable(_models)?settings.bodyMode:0]);
            _smileShape=settings.smileShape;_smileChannel.SetValueWithoutNotify(settings.smile);_smileGain=settings.smileGain;_smileGainControl.SetValueWithoutNotify(settings.smileGain);
            _calibration.GazeGain=settings.gazeGain;_gazeGainControl.SetValueWithoutNotify(settings.gazeGain);
            _calibration.GazeDeadZone=settings.gazeDeadZone;_gazeDeadZoneControl.SetValueWithoutNotify(settings.gazeDeadZone);
            _calibration.InvertGazeX=settings.gazeInvertX;_gazeInvertX.SetValueWithoutNotify(settings.gazeInvertX);
            _calibration.InvertGazeY=settings.gazeInvertY;_gazeInvertY.SetValueWithoutNotify(settings.gazeInvertY);
            ApplyInputAdjustment(settings.inputAdjustment);
            _trackingTuning=settings.trackingTuning.Clone();
            _headResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.head*100));_gazeResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.gaze*100));
            _expressionResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.expression*100));_torsoResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.torso*100));
            _armResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.arms*100));_fingerResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.fingers*100));
            _legResponse.SetValueWithoutNotify(Mathf.RoundToInt(_trackingTuning.legs*100));
            _mic.Gain=settings.micGain;_micGainControl.SetValueWithoutNotify(settings.micGain);
            _cameraDebugToggle.SetValueWithoutNotify(settings.preview);
            SelectTab(settings.activeTab);SetInspectorWidth(settings.inspectorWidth);SetInspectorVisible(settings.inspectorVisible);SyncDiagnostics();_undo.Clear();_redo.Clear();_editStart=null;
        }
        void FlushSettings()
        {
            if(!_settingsEnabled||!_settingsReady||!_camera||_load==null)return;
            string json=StudioSettingsStore.Encode(SnapshotSettings());
            if(json==_lastSettingsJson)return;
            if(StudioSettingsStore.Save(_settingsPath,json))_lastSettingsJson=json;
            else {_nextSettingsSave=Time.realtimeSinceStartupAsDouble+10;SetStatus("設定保存失敗");}
        }
        bool OnWantsToQuit()
        {
            if(_quitReady)return true;
            // A window-close callback may run outside the normal player loop.
            // Only queue the request here; stop channels from Update.
            if(!_shutdownRequested){_shutdownRequested=true;Debug.Log("VURST_SHUTDOWN_REQUESTED");}
            return false;
        }
        void StopBody(){_bodyStartQueued=false;_bodySensing?.Stop();}
        void RefreshBodyMode()
        {
            if(BodyMode==BodyTrackingMode.Off||!(_trackingToggle?.value??false)){StopBody();return;}
            if(_bodySensing==null||_bodySensing.Active||!SensingProvider.BodyAvailable(_models))return;
            _bodyStartQueued=!_bodySensing.TryStart();_nextBodySubmit=0;_lastBodyResultIndex=0;
        }
        void StopCaptureChannels()
        {
            // Klak's blit may leave its private buffer bound. Detach it before
            // disabling the sender, which queues native close and buffer destruction.
            try{if(_sender&&_sender.enabled){RenderTexture.active=null;_sender.enabled=false;}}catch(System.Exception e){Debug.LogWarning("Spout stop: "+e.GetType().Name);}
            try{if(_mic)_mic.StopCapture();}catch(System.Exception e){Debug.LogWarning("Microphone stop: "+e.GetType().Name);}
            try{_sensing?.Stop();}catch(System.Exception e){Debug.LogWarning("Sensing stop: "+e.GetType().Name);}
            try{StopBody();}catch(System.Exception e){Debug.LogWarning("Body sensing stop: "+e.GetType().Name);}
            try{_capture?.Stop();}catch(System.Exception e){Debug.LogWarning("Camera stop: "+e.GetType().Name);}
            _cameraStartQueued=false;_captureToggle?.SetValueWithoutNotify(false);_trackingToggle?.SetValueWithoutNotify(false);
            _micToggle?.SetValueWithoutNotify(false);_spoutToggle?.SetValueWithoutNotify(false);
            if(_cameraDebugImage!=null)_cameraDebugImage.image=null;
            _crop.ClearCache();_inputAdjustment.Clear();SyncCaptureHeader();
        }
        void BeginShutdown()
        {
            _shutdownStarted=true;_shutdownFrame=Time.frameCount;_nextShutdownReport=0;
            Debug.Log($"VURST_SHUTDOWN_BEGIN camera={_capture?.Active??false} sensing={_sensing?.Active??false} mic={_mic&&_mic.Active} spout={_sender&&_sender.enabled}");
            FlushSettings();_settingsReady=false;
            bool hadSpout=_sender&&_sender.enabled;
            StopCaptureChannels();
            Debug.Log("VURST_SHUTDOWN_STOP_DISPATCHED");
            // Do not depend on WaitForEndOfFrame: minimized windows may stop presenting.
            // Queue a readback after native close and poll completion (never read pixels).
            // D3D11 lacks async-compute fence polling even if supportsGraphicsFence is true.
            _spoutFencePending=hadSpout&&SystemInfo.supportsAsyncGPUReadback&&_output&&_output.IsCreated();
            if(_spoutFencePending)
                _spoutFence=AsyncGPUReadback.Request(_output,0);
            _spoutDrainDone=!hadSpout;
            if(_camera)_camera.enabled=false;
            _physicalViewport?.SetActive(false);
            GetComponent<UIDocument>().rootVisualElement.SetEnabled(false);
            SetStatus("終了処理中");
        }
        void PollShutdown()
        {
            if(!_shutdownStarted){BeginShutdown();return;}
            if(!_spoutDrainDone&&Time.frameCount>=_shutdownFrame+2&&(!_spoutFencePending||_spoutFence.done))
            {
                if(_spoutFencePending&&_spoutFence.hasError)Debug.LogWarning("VURST shutdown GPU readback failed; close commands were issued.");
                _spoutDrainDone=true;
            }
            bool cameraPending=_capture!=null&&(_capture.Active||_capture.IsStopping);
            bool sensingPending=(_sensing!=null&&(_sensing.Active||_sensing.IsStopping))||(_bodySensing!=null&&(_bodySensing.Active||_bodySensing.IsStopping));
            bool micPending=_mic&&_mic.Active;
            bool spoutPending=!_spoutDrainDone||(_sender&&_sender.enabled);
            if(Time.frameCount>=_shutdownFrame+2&&!cameraPending&&!sensingPending&&!micPending&&!spoutPending)
            {
                if(_quitReady)return;
                _quitReady=true;Debug.Log("VURST_SHUTDOWN_COMPLETE");Application.Quit();return;
            }
            string pending=$"camera={cameraPending} sensing={sensingPending} mic={micPending} spout={spoutPending}";
            double now=Time.realtimeSinceStartupAsDouble;
            if(pending!=_lastShutdownPending||now>=_nextShutdownReport)
            {
                _lastShutdownPending=pending;_nextShutdownReport=now+5;
                Debug.Log("VURST_SHUTDOWN_PENDING "+pending);
            }
            SetStatus("停止待ち"+(cameraPending?" ・ カメラ":"")+(sensingPending?" ・ トラッキング":"")+(micPending?" ・ マイク":"")+(spoutPending?" ・ Spout":""));
        }
        void OnApplicationQuit(){FlushSettings();_settingsReady=false;StopCaptureChannels();}

        DropdownField Choice(VisualElement parent,string label,string[] values,int index)
        {
            var field=new DropdownField(label,new System.Collections.Generic.List<string>(values),index);
            parent.Add(field);return field;
        }
        Slider AddSlider(VisualElement parent,string name,float min,float max,float val,System.Action<float> set,string tip=null)
        {
            var s = new Slider(name,min,max) { value = val, showInputField = true };
            s.RegisterValueChangedCallback(e => set(e.newValue)); parent.Add(s);if(tip!=null)_contextTips.Attach(parent,s,tip);return s;
        }
        void AddColor(VisualElement parent,string text,Color c)
        {
            parent.Add(new Button(() => { _background = c; _transparent.value = false; _camera.SetBackground(false, c); }) { text=text });
        }
        internal void RefreshAvatarHistory()
        {
            if(_avatarHistoryList==null||_load==null)return;
            _avatarHistoryList.Clear();
            if(_avatarHistory.Length==0)
            {
                var add=IconButton("ic_system_import_01","VRMを追加",ChooseAvatar,"VRMを追加");
                add.name="vrm-empty-add";add.AddToClassList("vrm-file-picker");_avatarHistoryList.Add(add);
                _load.style.display=DisplayStyle.None;
                return;
            }
            _load.style.display=DisplayStyle.Flex;
            foreach(var path in _avatarHistory)
            {
                string chosen=path;bool selected=AvatarHistory.Same(chosen,_loadedAvatarPath);
                var row=new VisualElement();row.AddToClassList("vrm-history-row");
                var button=new Button(async ()=>{if(!AvatarHistory.Same(chosen,_loadedAvatarPath)||!_avatar.Avatar)await LoadAvatarAsync(chosen);})
                    {name="vrm-history-load",tooltip=chosen};
                button.AddToClassList("vrm-file-picker");button.EnableInClassList("selected",selected);
                var icon=Icon("ic_social_user_01");icon.AddToClassList("vrm-file-icon");button.Add(icon);
                var name=new Label(AvatarHistory.FileName(chosen)){name="vrm-file-name",pickingMode=PickingMode.Ignore};
                name.AddToClassList("vrm-file-name");button.Add(name);
                if(selected){var check=new Label("✓"){name="vrm-selected",pickingMode=PickingMode.Ignore};check.AddToClassList("vrm-active-check");button.Add(check);}
                row.Add(button);
                var remove=new Button(()=>RemoveAvatarHistory(chosen)){name="vrm-history-remove",text="×",tooltip="履歴から外す（ファイルは削除しない）"};
                remove.AddToClassList("vrm-history-remove");
                remove.style.visibility=selected?Visibility.Hidden:Visibility.Visible;
                remove.SetEnabled(!selected);row.Add(remove);_avatarHistoryList.Add(row);
            }
        }
        internal void RemoveAvatarHistory(string path)
        {
            if(_avatar.IsLoading||AvatarHistory.Same(path,_loadedAvatarPath))return;
            _avatarHistory=_avatarHistory.Where(x=>!AvatarHistory.Same(x,path)).ToArray();RefreshAvatarHistory();
        }
        async void ChooseAvatar()
        {
            if(_avatar.IsLoading)return;
            try{
                string chosen=VrmFilePicker.Pick(_loadedAvatarPath);
                if(!string.IsNullOrEmpty(chosen))await LoadAvatarAsync(chosen);
            }catch(System.Exception error){SetStatus("ファイル選択失敗");_status.tooltip=error.Message;}
        }
        internal async System.Threading.Tasks.Task<bool> LoadAvatarAsync(string chosen)
        {
            if(string.IsNullOrWhiteSpace(chosen)||_avatar.IsLoading||_shutdownRequested)return false;
            _load.SetEnabled(false);_avatarHistoryList.SetEnabled(false);SetStatus("読込中");
            try{
                bool same=AvatarHistory.Same(chosen,_loadedAvatarPath);
                await _avatar.LoadAsync(chosen);
                AvatarOrbitBounds(); // Cache the neutral model bounds before tracking can move it.
                if(!same)_smileShape="";
                var choices=new System.Collections.Generic.List<string>{"自動","なし"};choices.AddRange(_avatar.SmileShapeOptions);
                _smileShapeChoice.choices=choices;
                int shapeIndex=_smileShape==""?0:_smileShape=="__none"?1:choices.IndexOf(_smileShape);
                if(shapeIndex<0){shapeIndex=0;_smileShape="";}
                _smileShapeChoice.SetValueWithoutNotify(choices[shapeIndex]);
                _avatar.SetSmileShape(_smileShape);_smileBinding.text=_avatar.SmileBinding;
                _loadedAvatarPath=chosen;_avatarHistory=AvatarHistory.Normalize(chosen,_avatarHistory);_faceCorrespondence.Bind(_avatar,chosen);RefreshFaceCorrespondenceStatus();SetStatus("読込完了");
                return true;
            }catch(System.Exception error){
                SetStatus("VRM読込失敗");_status.tooltip=error.Message;return false;
            }finally{RefreshAvatarHistory();_avatarHistoryList.SetEnabled(true);_load.SetEnabled(true);}
        }
        void SetStatus(string value) { if (_status != null){_status.text=value;_status.tooltip=value;} }
        void SyncCameraControls()
        {
            bool canConfigure=!_capture.Active&&!_cameraStartQueued;
            _deviceChoice.SetEnabled(canConfigure);_cameraRefreshButton?.SetEnabled(canConfigure);
            _cameraResolution.SetEnabled(canConfigure);_cameraRate.SetEnabled(canConfigure);
            SyncCaptureHeader();
        }
        void ShowCameraStopping()
        {
            _captureToggle.SetEnabled(_devices!=null&&_devices.Count>0);
            _cameraStatus.text=_cameraStartQueued?"起動待ち":"停止中";
            SyncCaptureHeader();
        }
        void RequestCameraStart()
        {
            if(_capture.Active)return;
            if(_capture.IsStopping)
            {
                _cameraStartQueued=true;
                ShowCameraStopping();
                Debug.Log("VURST_CAMERA_RESTART_QUEUED");
                return;
            }
            _cameraStartQueued=false;
            try
            {
                if(_devices==null||_deviceChoice.index<0||_deviceChoice.index>=_devices.Count)
                {
                    _captureToggle.SetValueWithoutNotify(false);_cameraStatus.text="カメラを選択";return;
                }
                _preferredDeviceId=_devices[_deviceChoice.index].Id;
                _capture.Dispose();
                _capture=_cameraSessionFactory(CameraWidths[_cameraResolution.index],CameraHeights[_cameraResolution.index],CameraRates[_cameraRate.index]);
                _lastCaptured=-1;
                if(!_capture.TryStart(_preferredDeviceId))
                {
                    _captureToggle.SetValueWithoutNotify(false);_cameraStatus.text="起動失敗";
                    Debug.LogWarning("VURST_CAMERA_START_FAILED");
                }
                else
                {
                    _cameraStatus.text="取得待ち";_captureStarted=Time.realtimeSinceStartupAsDouble;
                    Debug.Log("VURST_CAMERA_START_ACCEPTED");
                }
            }
            catch(System.Exception e)
            {
                _capture.Stop();_captureToggle.SetValueWithoutNotify(false);_cameraStatus.text="起動失敗";_cameraStatus.tooltip=e.Message;
                Debug.LogWarning("VURST_CAMERA_START_ERROR "+e.GetType().Name);
            }
            finally{SyncCameraControls();}
        }
        internal void PollCameraRestart()
        {
            if(_cameraStartQueued&&!_capture.IsStopping)
            {
                if(_captureToggle.value)RequestCameraStart();
                else _cameraStartQueued=false;
            }
        }
        internal bool TestCameraHasFrame=>_capture?.LatestFrame!=null;
        internal bool TestCameraIsStopping=>_capture?.IsStopping??false;
        internal bool TestCameraNative=>_capture?.ProviderName=="Media Foundation";
        internal bool SelectHardwareTestCamera(string id)
        {
            if(_devices==null)return false;
            for(int i=0;i<_devices.Count;i++)if(_devices[i].Id==id){_deviceChoice.index=i;return true;}
            return false;
        }
        internal void InstallTestSensing(SensingSession session,System.Func<bool> available)
        {
            StopBody();_sensing?.Dispose();_sensing=session??new SensingSession(()=>SensingProvider.Create(_models,_sensingEdge));
            _sensingAvailable=available??(()=>SensingProvider.IsAvailable(_models));
            _trackingToggle.SetValueWithoutNotify(false);_sensingResolution.SetEnabled(true);_bodyModeChoice?.SetEnabled(SensingProvider.BodyAvailable(_models));SyncCaptureHeader();
        }
        internal void InstallTestCamera(CameraSession session,System.Func<int,int,int,CameraSession> factory)
        {
            _testCameraInstalled=true;
            _capture.Dispose();_capture=session;_cameraSessionFactory=factory;
            _cameraStartQueued=false;_captureToggle.SetValueWithoutNotify(false);
            RefreshCameras(true);SyncCameraControls();
        }
        void RefreshCameras()=>RefreshCameras(true);
        void RefreshCameras(bool force)
        {
            if(_capture==null||_capture.Active)return;
            _nextDeviceRefresh=Time.realtimeSinceStartupAsDouble+2;
            if(_capture.IsStopping){
                _nextDeviceRefresh=Time.realtimeSinceStartupAsDouble+.1;_refreshAfterStop=true;
                ShowCameraStopping();
                return;
            }
            try
            {
                string selected=_preferredDeviceId;
                if(string.IsNullOrEmpty(selected)&&_devices!=null&&_deviceChoice.index>=0&&_deviceChoice.index<_devices.Count)
                    selected=_devices[_deviceChoice.index].Id;
                var scanStart=FramePacingWindow.Stamp();
                var next=_capture.ListDevices();
                _pacing.Scan(FramePacingWindow.Elapsed(scanStart));
                if(!_testCameraInstalled){
                    _topology?.Seed(next);
                    _legacyDiscoveryNeeded=next.Count==0||next.Any(x=>x.Id.StartsWith("unity:",System.StringComparison.Ordinal));
                }
                _nextFallbackRefresh=Time.realtimeSinceStartupAsDouble+15;_refreshAfterStop=false;
                if(!force&&CameraDeviceSelection.SameList(_devices,next)){
                    _captureToggle.SetEnabled(next.Count>0);
                    if(_cameraStatus.text=="停止中")_cameraStatus.text=next.Count==0?"カメラなし":"OFF";
                    SyncCaptureHeader();
                    return;
                }
                _refreshingDevices=true;
                _devices=next;
                _deviceChoice.choices=next.Count==0
                    ? new System.Collections.Generic.List<string>{"カメラなし"}
                    : next.Select(x=>x.DisplayName).ToList();
                int index=CameraDeviceSelection.PreferredIndex(next,selected);
                _deviceChoice.index=index<0?0:index;
                _refreshingDevices=false;
                _captureToggle.SetEnabled(next.Count>0);
                _cameraStatus.text=next.Count==0?"カメラなし":"OFF";
                SyncCaptureHeader();
            }
            catch(System.Exception e){_refreshingDevices=false;_refreshAfterStop=false;_nextFallbackRefresh=Time.realtimeSinceStartupAsDouble+15;_cameraStatus.text="検出失敗";_cameraStatus.tooltip=e.Message;}
        }
        void PollCameraDiscovery(double now)
        {
            if(_capture==null||_capture.Active)return;
            if(_capture.IsStopping){if(now>=_nextDeviceRefresh)RefreshCameras(false);return;}
            if(_refreshAfterStop){
                _refreshAfterStop=false;
                if(_perfBaseline||_testCameraInstalled||_topology==null){RefreshCameras(false);return;}
                _captureToggle.SetEnabled(_devices!=null&&_devices.Count>0);
                _cameraStatus.text=_devices==null||_devices.Count==0?"カメラなし":"OFF";
                SyncCameraControls();
                // Poll the native topology now; an unchanged device list does not need a full rescan.
                _nextDeviceRefresh=now;
            }
            if(_perfBaseline||_testCameraInstalled||_topology==null){
                if(now>=_nextDeviceRefresh)RefreshCameras(false);
                return;
            }
            // Keep automatic hotplug detection, but do not synchronously enumerate unchanged
            // Windows devices every two seconds on the render thread.
            if(_topology.Poll()){RefreshCameras(false);return;}
            if(now>=_nextDeviceRefresh){_nextDeviceRefresh=now+2;_topology.Schedule();}
            // Unity-only virtual cameras need a main-thread fallback scan, restricted to
            // camera-related tabs and a slower interval. Manual refresh still works everywhere.
            if(_legacyDiscoveryNeeded&&(_activeTab==2||_activeTab==3)&&now>=_nextFallbackRefresh)RefreshCameras(false);
        }
        void OnApplicationFocus(bool focused)
        {
            if(!focused){_cancelVirtualNavigation?.Invoke();_physicalViewport?.CancelNavigation();}
        }
        void OnDisable()
        {
            _cancelVirtualNavigation?.Invoke();_physicalViewport?.CancelNavigation();
            Application.wantsToQuit-=OnWantsToQuit;
            _keyRoot?.UnregisterCallback<KeyDownEvent>(HandleEditorKeys,TrickleDown.TrickleDown);_keyRoot=null;
            FlushSettings();_settingsReady=false;StopCaptureChannels();
            if(_cameraDebugImage!=null)_cameraDebugImage.image=null;
            _cameraDebug?.Dispose();_cameraDebug=null;
            if(_comparisonImage!=null)_comparisonImage.image=null;
            _crop.ClearCache();_inputAdjustment.Clear();_physicalViewport?.Dispose();_physicalViewport=null;
            _appInfo?.Close();_appInfo=null;
            _contextTips?.Dispose();_contextTips=null;
            _sensing?.Dispose();
            _bodySensing?.Dispose();_bodySensing=null;
            _sensing=null;
            if(_trackingWasActive&&_avatar&&_mic){_avatar.ApplyFace(default,_mic.Active);_avatar.ApplyHands(null);_avatar.ApplyBody(null,_calibration,0,25,BodyTrackingMode.Off);}
            _trackingWasActive=false;
            _capture?.Dispose();
            _capture = null;
        }
        void LateUpdate(){
            if(!_shutdownRequested&&_activeTab==3){
                var start=FramePacingWindow.Stamp();_physicalViewport?.Tick();RefreshAvatarFacePoints();_pacing.Calibration(FramePacingWindow.Elapsed(start));
            }
        }
        void Update()
        {
            if(_shutdownRequested){_cancelVirtualNavigation?.Invoke();_physicalViewport?.CancelNavigation();PollShutdown();return;}
            double now=Time.realtimeSinceStartupAsDouble;
            _pacing.Tick(Time.unscaledDeltaTime,now,Application.targetFrameRate);
            if(_settingsEnabled&&_settingsReady&&now>=_nextSettingsSave){
                _nextSettingsSave=now+.5;var start=FramePacingWindow.Stamp();FlushSettings();_pacing.Settings(FramePacingWindow.Elapsed(start));
            }
            _renderFrames++;
            if(_capture!=null)
            {
                PollCameraRestart();
                PollCameraDiscovery(now);
            }
            if(_activeTab==3&&_comparisonStatus!=null)
            {
                _comparisonStatus.text=_avatar&&_avatar.Avatar?"配置・FOVを反映":"VRM未読込";
                if(_capture==null||!_capture.Active)_cameraDebugStatus.text="カメラ OFF";
                else if(_capture.LatestFrame==null)_cameraDebugStatus.text="入力待ち";
            }
            if(_capture!=null&&_capture.Active)
            {
                try
                {
                    long prev=_capture.LatestFrame?.Sequence??-1;
                    var tick=FramePacingWindow.Stamp();
                    _capture.Tick();
                    var frame=_capture.LatestFrame;
                    if(frame!=null&&frame.Sequence!=prev)
                    {
                        _capturedFrames++;_captureCost+=FramePacingWindow.Elapsed(tick);_lastCaptured=frame.Sequence;
                        RefreshCameraPreview();
                        _pacing.Capture(FramePacingWindow.Elapsed(tick));
                    }
                    if(frame!=null)
                    {
                        double age=now-frame.TimestampSeconds;
                        if(age>1){_cameraStatus.text=$"入力停止 · {age:F1}s";ClearTrackingPreview();_cameraDebugImage.image=null;_cameraDebug.Clear();}
                        else if(now-_metricStart>=.5)
                        {
                            _cameraStatus.text=$"{frame.Width} × {frame.Height}";
                        }
                        if((_activeTab==3||_cameraDebugToggle.value)&&_shownTrackingSample==null&&!_showingFaceInput&&now-_metricStart>=.5)
                            _cameraDebugStatus.text=age>1?"入力停止":$"{frame.Width} × {frame.Height} · {frame.RotationDegrees}°";
                    }
                    else if(now-_captureStarted>2){_cameraStatus.text="入力待ち";_cameraStatus.tooltip=_capture.ProviderStatus;}
                }
                catch(System.Exception e){_captureToggle.value=false;_cameraStatus.text="取得失敗";_cameraStatus.tooltip=e.Message;}
            }
            if(_capture!=null&&_captureToggle.value&&!_capture.Active&&!_cameraStartQueued){string reason=_capture.ProviderStatus;_captureToggle.value=false;_cameraStatus.text="起動失敗";_cameraStatus.tooltip=reason;}
            bool faceActive=_sensing?.Active??false;
            bool trackingActive=faceActive||(_bodySensing?.Active??false);
            if(_sensing!=null&&_trackingToggle.value)
            {
                if(!trackingActive)
                {
                    StopBody();_trackingStatus.text=_sensing.Status;_trackingToggle.SetValueWithoutNotify(false);_sensingResolution.SetEnabled(true);_bodyModeChoice?.SetEnabled(SensingProvider.BodyAvailable(_models));SyncCaptureHeader();
                }
                else
                {
                    if(_bodyStartQueued&&!_bodySensing.IsStopping)RefreshBodyMode();
                    bool faceDue=faceActive&&now>=_nextSensingSubmit;
                    bool bodyDue=(_bodySensing?.Active??false)&&now>=_nextBodySubmit;
                    if(faceDue||bodyDue){
                        var submit=FramePacingWindow.Stamp();
                        var input=ProcessInput(_capture.LatestFrame);
                        if(faceDue){_nextSensingSubmit=now+1.0/_sensingRate;_sensing.Submit(input);}
                        if(bodyDue){_nextBodySubmit=now+1.0/_bodyRate;_bodySensing.Submit(input);}
                        _pacing.Tracking(FramePacingWindow.Elapsed(submit));
                    }
                }
            }
            var sample=_sensing?.Latest;
            if(trackingActive||_trackingWasActive)
            {
                var poseStart=FramePacingWindow.Stamp();
                sample=faceActive?SensingSample.Fresh(sample,now,_cropChangedAt):null;
                var bodySample=trackingActive?SensingSample.Fresh(_bodySensing?.Latest,now,_cropChangedAt):null;
                var target=_faceCorrespondence.Apply(FacePose.From(sample,_calibration),sample);
                target=target.WithChannels(_headChannel.value,_gazeChannel.value,_blinkChannel.value,_smileChannel.value,_smileGain);
                if(sample?.Frame.HasFace==true)target=target.StabilizeOrientation(_smoothedFace,TrackingTuning.Stability(_trackingTuning.head),TrackingTuning.Stability(_trackingTuning.gaze),_headChannel.value,_gazeChannel.value);
                float dt=sample==null?0:Time.unscaledDeltaTime;
                _smoothedFace=FacePose.Blend(_smoothedFace,target,
                    TrackingTuning.Blend(_trackingTuning.head,dt),TrackingTuning.Blend(_trackingTuning.gaze,dt),TrackingTuning.Blend(_trackingTuning.expression,dt));
                _avatar.ApplyBody(bodySample,_calibration,Time.unscaledDeltaTime,25,trackingActive&&(_bodySensing?.Active??false)?BodyMode:BodyTrackingMode.Off,_bodyHeadNeck.value,.7f,_trackingTuning);
                _avatar.ApplyFace(_smoothedFace,_mic.Active,trackingActive&&(_bodySensing?.Active??false)&&BodyMode!=BodyTrackingMode.Off&&sample?.Frame.HasFace==true&&_headChannel.value,TrackingTuning.Response(_trackingTuning.head));
                _avatar.ApplyHands(_handChannel.value?sample:null,Time.unscaledDeltaTime,TrackingTuning.Response(_trackingTuning.fingers),TrackingTuning.Stability(_trackingTuning.fingers));
                _pacing.Tracking(FramePacingWindow.Elapsed(poseStart));
            }
            // Poll inference completion independently of capture cadence, so the overlay and
            // the applied avatar pose always share the current result rather than a newer image.
            if(WantsTrackingPreview&&trackingActive&&_capture?.LatestFrame!=null&&now-_capture.LatestFrame.TimestampSeconds<=1)
            {
                var freshBody=SensingSample.Fresh(_bodySensing?.Latest,now,_cropChangedAt);
                // Inspect either exact source. Never overlay the other worker on a different frame.
                var preview=_trackingPreviewChannel?.index==1?freshBody:sample;
                if(!TryShowTrackingPreview(preview,_smoothedFace,now)&&_shownTrackingSample==null)RefreshCameraPreview();
            }
            else if(_shownTrackingSample!=null){ClearTrackingPreview();RefreshCameraPreview(true);}
            if(WantsFaceCorrespondence){
                if(!ShowFaceInput(FreshFaceSample()))RefreshCameraPreview();
            }
            _trackingWasActive=trackingActive;
            double interval=now-_metricStart;
            if(interval>=.5)
            {
                var latest=_sensing?.Latest;
                long index=latest?.ResultIndex??0;
                long count=System.Math.Max(0,index-_lastResultIndex);
                var latestBody=_bodySensing?.Latest;
                long bodyIndex=latestBody?.ResultIndex??0,bodyCount=System.Math.Max(0,bodyIndex-_lastBodyResultIndex);
                double captureMs=_capturedFrames>0?_captureCost/_capturedFrames:0;
                string detail=latest==null?"":$" · {latest.InferenceMilliseconds:F1}ms";
                string pacing=_pacing.P95>0?$" · p95 {_pacing.P95:F1}ms":"";
                _performance.text=$"描画 {_renderFrames/interval:F0} FPS{pacing}\n取得 {_capturedFrames/interval:F0} FPS · {captureMs:F1}ms\n顔・手 {count/interval:F0} FPS"+detail+(BodyMode==BodyTrackingMode.Off?"":$"\nボディ {bodyCount/interval:F0} FPS"+(latestBody==null?"":$" ・ {latestBody.InferenceMilliseconds:F1}ms"));
                _renderMetric.text=$"{_renderFrames/interval:F0} FPS";
                SyncCaptureHeader();
                _deviceControls?.Refresh(_capture);
                _cameraProvider.text=_capture.Active?_capture.ProviderName??"":"";
                _cameraProvider.style.display=string.IsNullOrEmpty(_cameraProvider.text)?DisplayStyle.None:DisplayStyle.Flex;
                UpdateCameraIntrinsics();

                if(trackingActive)_trackingStatus.text=_sensing.Status+(BodyMode!=BodyTrackingMode.Off?" / Body: "+_bodySensing.Status:"");
                _metricStart=now;_renderFrames=0;_capturedFrames=0;_captureCost=0;_lastResultIndex=index;_lastBodyResultIndex=bodyIndex;
            }
            if (_mic.Active || (_micWasActive&&!trackingActive)) _avatar.SetMouth(_mic.Weight);
            _micWasActive = _mic.Active;
            if (_meter != null) _meter.text = $"口 {Mathf.RoundToInt(_mic.Weight * 100)}%";
        }
    }
}
