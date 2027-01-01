using UnityEngine;
using Vurst.Audio;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Host-side avatar expression mapping; physical audio input is a provider.</summary>
    public sealed class MicrophoneLipSync : MonoBehaviour
    {
        public float Weight { get; private set; }
        public bool Active => _service?.IsRunning ?? false;
        public float Gain { get; set; } = 12f;
        IAudioLevelService _service;
        public bool StartCapture()
        {
            _service ??= new MicrophoneLevelService();
            return _service.TryStart();
        }
        public void StopCapture()
        {
            _service?.Stop();
            Weight = 0;
        }
        void Update()
        {
            if (_service != null && _service.TryReadLevel(out float level))
                Weight = Mathf.MoveTowards(Weight, Mathf.Clamp01(level * Gain), Time.unscaledDeltaTime * 8f);
        }
        void OnDisable() => StopCapture();
        void OnDestroy() { _service?.Dispose(); _service = null; }
    }
}
