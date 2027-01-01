using Klak.Spout;
using System.Linq;
using Vurst.PluginSdk;
using UnityEngine;
using UnityEngine.UIElements;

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
        Label _status, _meter;
        TextField _path;
        Toggle _transparent;
        Color _background = new Color(.12f, .15f, .18f);
        Button _load;
        bool _micWasActive;
        CameraSession _capture;
        System.Collections.Generic.IReadOnlyList<CameraDevice> _devices;
        DropdownField _deviceChoice;
        Toggle _captureToggle;
        Label _cameraStatus, _cameraDebugStatus;
        Toggle _cameraDebugToggle;
        VisualElement _cameraDebugPanel;
        Image _cameraDebugImage;
        CameraDebugPreview _cameraDebug;
        double _captureStarted,_nextDeviceRefresh;
        double _nextSensingSubmit,_metricStart;
        int _renderFrames,_capturedFrames;
        long _lastCaptured=-1,_lastResultIndex;
        double _captureCost;
        int _sensingEdge=640,_sensingRate=30;
        FacePose _smoothedFace;
        Label _performance;
        DropdownField _cameraResolution,_cameraRate,_sensingResolution,_outputResolution;
        static readonly int[] CameraWidths={320,640,1280,1920};
        static readonly int[] CameraHeights={240,480,720,1080};
        static readonly int[] CameraRates={15,30,60};
        static readonly int[] SensingEdges={320,480,640,1280,0};
        static readonly int[] SensingRates={10,15,30,60};
        static readonly int[] OutputWidths={960,1280,1920,2560};
        static readonly int[] OutputHeights={540,720,1080,1440};
        SensingSession _sensing;
        Toggle _trackingToggle;
        Label _trackingStatus;
        bool _trackingWasActive;
        string _models;
        public CameraFrame LatestCameraFrame => _capture?.LatestFrame;
        VisualElement LeftLabel(string title) => new Label(title) { name = "section" };

        void OnEnable()
        {
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=60;
            _metricStart=Time.realtimeSinceStartupAsDouble;
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            if (_style) root.styleSheets.Add(_style);
            root.AddToClassList("studio");
            var header = new VisualElement(); header.AddToClassList("header");
            header.Add(new Label("VURST") { name = "brand" });
            header.Add(new Label("Avatar Studio / Foundation"));
            root.Add(header);
            var body = new VisualElement(); body.AddToClassList("body"); root.Add(body);
            var side = new ScrollView(); side.AddToClassList("sidebar"); body.Add(side);
            side.Add(LeftLabel("Avatar"));
            _path = new TextField("VRM file");
            side.Add(_path);
            side.Add(new Button(() => {
                try
                {
                    var selected=VrmFilePicker.Pick();
                    if(!string.IsNullOrEmpty(selected))_path.value=selected;
                }
                catch(System.Exception error){SetStatus("File dialog failed: "+error.Message+"; paste the VRM path directly.");}
            }) { text = "Browse…" });
            _load = new Button(Load) { text = "Load avatar" }; side.Add(_load);
            side.Add(LeftLabel("Output"));
            _outputResolution=Choice(side,"Resolution",new[]{"960 x 540","1280 x 720","1920 x 1080","2560 x 1440"},2);
            _outputResolution.RegisterValueChangedCallback(_=>{
                if(!_sender.enabled)_camera.SetOutputResolution(OutputWidths[_outputResolution.index],OutputHeights[_outputResolution.index]);
            });
            var outputRate=Choice(side,"Render FPS",new[]{"30","60","120"},1);
            outputRate.RegisterValueChangedCallback(_=>Application.targetFrameRate=new[]{30,60,120}[outputRate.index]);
            side.Add(LeftLabel("Camera"));
            AddSlider(side, "Yaw", -180, 180, 180, v => _camera.Yaw = v);
            AddSlider(side, "Pitch", -45, 45, 0, v => _camera.Pitch = v);
            AddSlider(side, "Distance", .6f, 6, 3.35f, v => _camera.Distance = v);
            AddSlider(side, "Height", .2f, 2.2f, .92f, v => _camera.Height = v);
            side.Add(LeftLabel("Background"));
            _transparent = new Toggle("Transparent") { value = true }; side.Add(_transparent);
            _transparent.RegisterValueChangedCallback(evt => _camera.SetBackground(evt.newValue, _background));
            var colors = new VisualElement(); colors.AddToClassList("row"); side.Add(colors);
            AddColor(colors, "Slate", new Color(.12f, .15f, .18f));
            AddColor(colors, "Green", new Color(0, .7f, 0));
            AddColor(colors, "White", Color.white);
            side.Add(LeftLabel("Tracking"));

            _capture = new CameraSession();
            _cameraResolution=Choice(side,"Input size",new[]{"320 x 240","640 x 480","1280 x 720","1920 x 1080"},1);
            _cameraRate=Choice(side,"Input FPS",new[]{"15","30","60"},1);
            _deviceChoice = new DropdownField("Webcam", new System.Collections.Generic.List<string>{"Detecting cameras..."}, 0);
            side.Add(_deviceChoice);
            var refresh = new Button(RefreshCameras) { text = "Refresh cameras" }; side.Add(refresh);
            _captureToggle = new Toggle("Enable local webcam input") { name = "camera-input-toggle" }; side.Add(_captureToggle);
            _cameraStatus = new Label("Camera off") { name = "camera-input-status" }; side.Add(_cameraStatus);
            _captureToggle.RegisterValueChangedCallback(evt => {
                if (!evt.newValue) { _capture.Stop(); _cameraStatus.text = "Camera off"; _trackingToggle.value = false; _cameraDebugToggle.value=false; RefreshCameras(); }
                else
                {
                    try
                    {
                        if(_devices!=null&&_deviceChoice.index>=0&&_deviceChoice.index<_devices.Count)
                        {
                            _capture.Dispose();
                            _capture=new CameraSession(CameraWidths[_cameraResolution.index],CameraHeights[_cameraResolution.index],CameraRates[_cameraRate.index]);
                            _lastCaptured=-1;
                        }
                        if (_devices == null || _deviceChoice.index < 0 || _deviceChoice.index >= _devices.Count ||
                            !_capture.TryStart(_devices[_deviceChoice.index].Id))
                        { _captureToggle.SetValueWithoutNotify(false); _cameraStatus.text = "Select an available camera."; }
                        else { _cameraStatus.text = "Waiting for local frames…"; _captureStarted=Time.realtimeSinceStartupAsDouble; }
                    }
                    catch (System.Exception e) { _capture.Stop(); _captureToggle.SetValueWithoutNotify(false); _cameraStatus.text = "Camera start failed: " + e.Message; }
                }
                _deviceChoice.SetEnabled(!_capture.Active); refresh.SetEnabled(!_capture.Active);
                _cameraResolution.SetEnabled(!_capture.Active);_cameraRate.SetEnabled(!_capture.Active);
            });
            _cameraDebug=new CameraDebugPreview();
            _cameraDebugToggle=new Toggle("Show input preview (local only)") { name="camera-debug-toggle" };
            side.Add(_cameraDebugToggle);
            _models=System.IO.Path.Combine(Application.streamingAssetsPath,"Models");
            _sensingResolution=Choice(side,"Tracking size",new[]{"320 max","480 max","640 max","1280 max","Native"},2);
            var sensingRate=Choice(side,"Tracking FPS",new[]{"10","15","30","60"},2);
            sensingRate.RegisterValueChangedCallback(_=>{_sensingRate=SensingRates[sensingRate.index];_nextSensingSubmit=0;});
            _sensing=new SensingSession(()=>SensingProvider.Create(_models,_sensingEdge));
            _trackingToggle=new Toggle("Enable face / hand tracking") { name="tracking-toggle" }; side.Add(_trackingToggle);
            _trackingStatus=new Label(SensingProvider.IsAvailable(_models)?"Tracking off":"Optional Sensing package / models not installed") { name="tracking-status" };side.Add(_trackingStatus);
            _trackingToggle.RegisterValueChangedCallback(evt=>{
                if(!evt.newValue){_sensing.Stop();_trackingStatus.text="Tracking off";_sensingResolution.SetEnabled(true);return;}
                _sensingEdge=SensingEdges[_sensingResolution.index];
                if(!_capture.Active||!SensingProvider.IsAvailable(_models)||!_sensing.TryStart()){
                    _trackingToggle.SetValueWithoutNotify(false);
                    _trackingStatus.text=!SensingProvider.IsAvailable(_models)?"Install optional Sensing package and models first.":!_capture.Active?"Enable webcam input first.":"Tracking is still stopping.";
                    return;
                }
                _nextSensingSubmit=0;_lastResultIndex=0;_sensingResolution.SetEnabled(false);
                _trackingStatus.text=_sensing.Status;
            });
            _performance=new Label("Render / capture / inference FPS");_performance.style.whiteSpace=WhiteSpace.Normal;side.Add(_performance);
            var mic = new Toggle("Microphone lip sync"); side.Add(mic);
            mic.RegisterValueChangedCallback(evt => {
                if (!evt.newValue) _mic.StopCapture();
                else if (!_mic.StartCapture()) { mic.SetValueWithoutNotify(false); SetStatus("No microphone available."); }
            });
            AddSlider(side, "Lip gain", 1, 40, 12, v => _mic.Gain = v);
            _meter = new Label("Mouth 0%"); side.Add(_meter);
            side.Add(LeftLabel("OBS / Spout"));
            var output = new Toggle("Enable Spout output"); side.Add(output);
            output.RegisterValueChangedCallback(evt => {
                if (evt.newValue && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D12)
                {
                    output.SetValueWithoutNotify(false); SetStatus("Spout requires Direct3D on Windows."); return;
                }
                _sender.enabled = evt.newValue;
                _outputResolution.SetEnabled(!evt.newValue);
                SetStatus(evt.newValue ? "Spout sender enabled: VURST (receiver not verified)" : "Spout disabled.");
            });
            var preview = new VisualElement(); preview.AddToClassList("preview"); body.Add(preview);
            var image = new Image { image = _output, scaleMode = ScaleMode.ScaleToFit }; image.AddToClassList("frame"); preview.Add(image);
            _cameraDebugPanel=new VisualElement();_cameraDebugPanel.AddToClassList("camera-debug-panel");
            _cameraDebugPanel.style.display=DisplayStyle.None;
            _cameraDebugPanel.Add(new Label("Camera input / local diagnostic only"));
            _cameraDebugImage=new Image{scaleMode=ScaleMode.ScaleToFit};_cameraDebugImage.AddToClassList("camera-debug-image");
            _cameraDebugPanel.Add(_cameraDebugImage);
            _cameraDebugStatus=new Label("Waiting for camera input");_cameraDebugPanel.Add(_cameraDebugStatus);
            preview.Add(_cameraDebugPanel);
            _cameraDebugToggle.RegisterValueChangedCallback(evt=>{
                _cameraDebugPanel.style.display=evt.newValue?DisplayStyle.Flex:DisplayStyle.None;
                if(!evt.newValue){_cameraDebugImage.image=null;_cameraDebug.Clear();}
            });
            _status = new Label("Choose a local VRM file. Webcam, tracking, microphone and Spout are off.") { name = "status" };
            root.Add(_status);
            RefreshCameras();
        }
        DropdownField Choice(VisualElement parent,string label,string[] values,int index)
        {
            var field=new DropdownField(label,new System.Collections.Generic.List<string>(values),index);
            parent.Add(field);return field;
        }
        void AddSlider(VisualElement parent,string name,float min,float max,float val,System.Action<float> set)
        {
            var s = new Slider(name,min,max) { value = val, showInputField = true };
            s.RegisterValueChangedCallback(e => set(e.newValue)); parent.Add(s);
        }
        void AddColor(VisualElement parent,string text,Color c)
        {
            parent.Add(new Button(() => { _background = c; _transparent.value = false; _camera.SetBackground(false, c); }) { text=text });
        }
        async void Load()
        {
            _load.SetEnabled(false); SetStatus("Loading avatar…");
            try { await _avatar.LoadAsync(_path.value); SetStatus("VRM loaded."); }
            catch (System.Exception e) { SetStatus("Load failed: " + e.Message); }
            finally { _load.SetEnabled(true); }
        }
        void SetStatus(string value) { if (_status != null) _status.text = value; }
        void RefreshCameras()=>RefreshCameras(true);
        void RefreshCameras(bool force)
        {
            if(_capture==null||_capture.Active)return;
            _nextDeviceRefresh=Time.realtimeSinceStartupAsDouble+2;
            try
            {
                string selected=null;
                if(_devices!=null&&_deviceChoice.index>=0&&_deviceChoice.index<_devices.Count)
                    selected=_devices[_deviceChoice.index].Id;
                var next=_capture.ListDevices();
                if(!force&&CameraDeviceSelection.SameList(_devices,next))return;
                _devices=next;
                _deviceChoice.choices=next.Count==0
                    ? new System.Collections.Generic.List<string>{"No camera available"}
                    : next.Select(x=>x.DisplayName).ToList();
                int index=CameraDeviceSelection.PreferredIndex(next,selected);
                _deviceChoice.index=index<0?0:index;
                _captureToggle.SetEnabled(next.Count>0);
                _cameraStatus.text=next.Count==0?"No camera available.":"Choose a camera and explicitly enable input.";
            }
            catch(System.Exception e){_cameraStatus.text="Camera enumeration failed: "+e.Message;}
        }
        void OnDisable()
        {
            if(_cameraDebugImage!=null)_cameraDebugImage.image=null;
            _cameraDebug?.Dispose();_cameraDebug=null;
            _sensing?.Dispose();
            _sensing=null;
            if(_trackingWasActive&&_avatar&&_mic){_avatar.ApplyFace(default,_mic.Active);_avatar.ApplyHands(null);}
            _trackingWasActive=false;
            _capture?.Dispose();
            _capture = null;
        }
        void Update()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            _renderFrames++;
            if(_capture!=null&&!_capture.Active&&now>=_nextDeviceRefresh)RefreshCameras(false);
            if(_capture!=null&&_capture.Active)
            {
                try
                {
                    long prev=_capture.LatestFrame?.Sequence??-1;
                    var tick=System.Diagnostics.Stopwatch.StartNew();
                    _capture.Tick();
                    var frame=_capture.LatestFrame;
                    if(frame!=null&&frame.Sequence!=prev)
                    {
                        _capturedFrames++;_captureCost+=tick.Elapsed.TotalMilliseconds;_lastCaptured=frame.Sequence;
                        if(_cameraDebugToggle.value)
                        {
                            _cameraDebug.UpdateFrame(frame);_cameraDebugImage.image=_cameraDebug.Texture;
                        }
                    }
                    if(frame!=null)
                    {
                        double age=now-frame.TimestampSeconds;
                        if(age>1){_cameraStatus.text=$"No fresh frame ({age:F1}s). Check device.";_cameraDebugImage.image=null;_cameraDebug.Clear();}
                        else if(now-_metricStart>=.5)
                        {
                            _cameraStatus.text=$"Local {frame.Width} x {frame.Height} / frame {frame.Sequence}";
                        }
                        if(_cameraDebugToggle.value&&now-_metricStart>=.5)
                            _cameraDebugStatus.text=age>1?"No fresh frame.":$"{frame.Width} x {frame.Height} / rotation {frame.RotationDegrees} / flipped {frame.VerticallyMirrored} / #{frame.Sequence}";
                    }
                    else if(now-_captureStarted>2)_cameraStatus.text="No frames yet. Check device and other camera apps.";
                }
                catch(System.Exception e){_captureToggle.value=false;_cameraStatus.text="Camera frame failed: "+e.Message;}
            }
            bool trackingActive=_sensing!=null&&_sensing.Active;
            if(_sensing!=null&&_trackingToggle.value)
            {
                if(!trackingActive)
                {
                    _trackingStatus.text=_sensing.Status;_trackingToggle.SetValueWithoutNotify(false);_sensingResolution.SetEnabled(true);
                }
                else if(now>=_nextSensingSubmit)
                {
                    _nextSensingSubmit=now+1.0/_sensingRate;
                    _sensing.Submit(_capture.LatestFrame);
                }
            }
            var sample=_sensing?.Latest;
            if(trackingActive||_trackingWasActive)
            {
                if(!trackingActive||sample==null||now-sample.Frame.TimestampSeconds>.75)sample=null;
                var target=FacePose.From(sample);
                float t=sample==null?1:1-Mathf.Exp(-25*Time.unscaledDeltaTime);
                _smoothedFace=new FacePose(Mathf.Lerp(_smoothedFace.Jaw,target.Jaw,t),
                    Mathf.Lerp(_smoothedFace.BlinkLeft,target.BlinkLeft,t),Mathf.Lerp(_smoothedFace.BlinkRight,target.BlinkRight,t),
                    Mathf.Lerp(_smoothedFace.Roll,target.Roll,t));
                _avatar.ApplyFace(_smoothedFace,_mic.Active);
                _avatar.ApplyHands(sample,Time.unscaledDeltaTime);
            }
            _trackingWasActive=trackingActive;
            double interval=now-_metricStart;
            if(interval>=.5)
            {
                var latest=_sensing?.Latest;
                long index=latest?.ResultIndex??0;
                long count=System.Math.Max(0,index-_lastResultIndex);
                double captureMs=_capturedFrames>0?_captureCost/_capturedFrames:0;
                string detail=latest==null?"":$" | {latest.InferenceMilliseconds:F1}ms inference / {System.Math.Max(0,(now-latest.Frame.TimestampSeconds)*1000):F0}ms age";
                _performance.text=$"Render {_renderFrames/interval:F0} | Capture {_capturedFrames/interval:F0} | Tracking {count/interval:F0} FPS\nCapture {captureMs:F1}ms"+detail;
                if(trackingActive)_trackingStatus.text=_sensing.Status;
                _metricStart=now;_renderFrames=0;_capturedFrames=0;_captureCost=0;_lastResultIndex=index;
            }
            if (_mic.Active || (_micWasActive&&!trackingActive)) _avatar.SetMouth(_mic.Weight);
            _micWasActive = _mic.Active;
            if (_meter != null) _meter.text = $"Mouth {Mathf.RoundToInt(_mic.Weight * 100)}%";
        }
    }
}
