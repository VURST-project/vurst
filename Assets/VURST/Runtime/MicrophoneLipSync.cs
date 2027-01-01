using UnityEngine;

namespace Vurst
{
    public sealed class MicrophoneLipSync : MonoBehaviour
    {
        public float Weight { get; private set; }
        public bool Active => _clip != null;
        public float Gain { get; set; } = 12f;
        AudioClip _clip;
        string _device;
        readonly float[] _samples = new float[256];
        public bool StartCapture()
        {
            if (Active) return true;
            if (Microphone.devices.Length == 0) return false;
            _device = Microphone.devices[0];
            _clip = Microphone.Start(_device, true, 1, 44100);
            return _clip != null;
        }
        public void StopCapture()
        {
            if (_clip) { Microphone.End(_device); Destroy(_clip); }
            _clip = null;
            Weight = 0;
        }
        void Update()
        {
            if (!_clip) return;
            int position = Microphone.GetPosition(_device);
            if (position < _samples.Length) return;
            if (!_clip.GetData(_samples, position - _samples.Length)) return;
            float sum = 0;
            foreach (var sample in _samples) sum += sample * sample;
            var target = Mathf.Clamp01(Mathf.Sqrt(sum / _samples.Length) * Gain);
            Weight = Mathf.MoveTowards(Weight, target, Time.unscaledDeltaTime * 8f);
        }
        void OnDisable() => StopCapture();
    }
}
