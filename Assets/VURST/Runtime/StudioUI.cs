using Klak.Spout;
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
            side.Add(new Label("Face / Hands: adapter pending"));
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
            _status = new Label("Choose a local VRM file. Face/hand tracking is not connected. Microphone and Spout are off.") { name = "status" };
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
        void Update()
        {
            if (_mic.Active || _micWasActive) _avatar.SetMouth(_mic.Weight);
            _micWasActive = _mic.Active;
            if (_meter != null) _meter.text = $"Mouth {Mathf.RoundToInt(_mic.Weight * 100)}%";
        }
    }
}
