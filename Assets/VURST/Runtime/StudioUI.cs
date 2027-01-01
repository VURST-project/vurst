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
        Label _cameraStatus;
        double _nextCaptureRead, _nextSensingSubmit;
        SensingSession _sensing;
        Toggle _trackingToggle;
        Label _trackingStatus;
        bool _trackingWasActive;
        string _models;
        public CameraFrame LatestCameraFrame => _capture?.LatestFrame;
        VisualElement LeftLabel(string title) => new Label(title) { name = "section" };

        void OnEnable()
        {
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
                var selected = VrmFilePicker.Pick();
                if (!string.IsNullOrEmpty(selected)) _path.value = selected;
            }) { text = "Browse…" });
            _load = new Button(Load) { text = "Load avatar" }; side.Add(_load);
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
            _deviceChoice = new DropdownField("Webcam", new System.Collections.Generic.List<string>{"Refresh to list"}, 0);
            side.Add(_deviceChoice);
            var refresh = new Button(RefreshCameras) { text = "Refresh cameras" }; side.Add(refresh);
            _captureToggle = new Toggle("Enable local webcam input") { name = "camera-input-toggle" }; side.Add(_captureToggle);
            _cameraStatus = new Label("Camera off") { name = "camera-input-status" }; side.Add(_cameraStatus);
            _captureToggle.RegisterValueChangedCallback(evt => {
                if (!evt.newValue) { _capture.Stop(); _cameraStatus.text = "Camera off"; _trackingToggle.value = false; }
                else
                {
                    try
                    {
                        if (_devices == null || _deviceChoice.index < 0 || _deviceChoice.index >= _devices.Count ||
                            !_capture.TryStart(_devices[_deviceChoice.index].Id))
                        { _captureToggle.SetValueWithoutNotify(false); _cameraStatus.text = "Select an available camera."; }
                        else { _cameraStatus.text = "Waiting for local frames…"; _nextCaptureRead = 0; }
                    }
                    catch (System.Exception e) { _capture.Stop(); _captureToggle.SetValueWithoutNotify(false); _cameraStatus.text = "Camera start failed: " + e.Message; }
                }
                _deviceChoice.SetEnabled(!_capture.Active); refresh.SetEnabled(!_capture.Active);
            });
            _models=System.IO.Path.Combine(Application.streamingAssetsPath,"Models");
            _sensing=new SensingSession(()=>SensingProvider.Create(_models));
            _trackingToggle=new Toggle("Enable face / hand tracking") { name="tracking-toggle" }; side.Add(_trackingToggle);
            _trackingStatus=new Label(SensingProvider.IsAvailable(_models)?"Tracking off":"Optional Sensing package / models not installed") { name="tracking-status" };side.Add(_trackingStatus);
            _trackingToggle.RegisterValueChangedCallback(evt=>{
                if(!evt.newValue){_sensing.Stop();_trackingStatus.text="Tracking off";return;}
                if(!_capture.Active||!SensingProvider.IsAvailable(_models)||!_sensing.TryStart()){
                    _trackingToggle.SetValueWithoutNotify(false);
                    _trackingStatus.text=!SensingProvider.IsAvailable(_models)?"Install optional Sensing package and models first.":!_capture.Active?"Enable webcam input first.":"Tracking is still stopping.";
                    return;
                }
                _nextSensingSubmit=0;
                _trackingStatus.text=_sensing.Status;
            });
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
                SetStatus(evt.newValue ? "Spout sender enabled: VURST (receiver not verified)" : "Spout disabled.");
            });
            var preview = new VisualElement(); preview.AddToClassList("preview"); body.Add(preview);
            var image = new Image { image = _output, scaleMode = ScaleMode.ScaleToFit }; image.AddToClassList("frame"); preview.Add(image);
            _status = new Label("Choose a local VRM file. Webcam, tracking, microphone and Spout are off.") { name = "status" };
            root.Add(_status);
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
        void RefreshCameras()
        {
            if (_capture.Active) return;
            try
            {
                _devices = _capture.ListDevices();
                _deviceChoice.choices = _devices.Count == 0
                    ? new System.Collections.Generic.List<string>{"No camera available"} : _devices.Select(x => x.DisplayName).ToList();
                _deviceChoice.index = 0;
                _cameraStatus.text = _devices.Count == 0 ? "No camera available." : "Choose a camera and enable input.";
            }
            catch (System.Exception e) { _cameraStatus.text = "Camera enumeration failed: " + e.Message; }
        }
        void OnDisable()
        {
            _sensing?.Dispose();
            _sensing=null;
            if(_trackingWasActive&&_avatar&&_mic){_avatar.ApplyFace(default,_mic.Active);_avatar.ApplyHands(null);}
            _trackingWasActive=false;
            _capture?.Dispose();
            _capture = null;
        }
        void Update()
        {
            if (_capture != null && _capture.Active && Time.realtimeSinceStartupAsDouble >= _nextCaptureRead)
            {
                _nextCaptureRead = Time.realtimeSinceStartupAsDouble + 1.0 / 15;
                try
                {
                    _capture.Tick();
                    var frame = _capture.LatestFrame;
                    if (frame != null) _cameraStatus.text = $"Local {frame.Width} × {frame.Height} / frame {frame.Sequence}";
                }
                catch (System.Exception e)
                {
                    _captureToggle.value = false; _cameraStatus.text = "Camera frame failed: " + e.Message;
                }
            }
            bool trackingActive=_sensing!=null&&_sensing.Active;
            if(_sensing!=null&&_trackingToggle.value)
            {
                _trackingStatus.text=_sensing.Status;
                if(!trackingActive)_trackingToggle.SetValueWithoutNotify(false);
                else if(Time.realtimeSinceStartupAsDouble>=_nextSensingSubmit)
                {
                    _nextSensingSubmit=Time.realtimeSinceStartupAsDouble+.1;
                    _sensing.Submit(_capture.LatestFrame);
                }
            }
            if(trackingActive||_trackingWasActive)
            {
                var sample=_sensing.Latest;
                if(!trackingActive||sample==null||Time.realtimeSinceStartupAsDouble-sample.Frame.TimestampSeconds>.75)sample=null;
                _avatar.ApplyFace(FacePose.From(sample),_mic.Active);
                _avatar.ApplyHands(sample);
            }
            _trackingWasActive=trackingActive;
            if (_mic.Active || (_micWasActive&&!trackingActive)) _avatar.SetMouth(_mic.Weight);
            _micWasActive = _mic.Active;
            if (_meter != null) _meter.text = $"Mouth {Mathf.RoundToInt(_mic.Weight * 100)}%";
        }
    }
}
