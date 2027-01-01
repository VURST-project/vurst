using System;
using System.IO;
using System.Threading.Tasks;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Vurst
{
    public sealed class AvatarSession : MonoBehaviour
    {
        public Vrm10Instance Avatar { get; private set; }
        public bool IsLoading { get; private set; }
        bool _disposed;

        public async Task LoadAsync(string path)
        {
            if (IsLoading) throw new InvalidOperationException("Loading already in progress.");
            if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".vrm", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an existing .vrm file.");
            IsLoading = true;
            Vrm10Instance candidate = null;
            try
            {
                candidate = await Vrm10.LoadPathAsync(path, canLoadVrm0X: true, showMeshes: false,
                    materialGenerator: new UrpVrm10MaterialDescriptorGenerator());
                if (!candidate) throw new InvalidDataException("VRM import returned no avatar.");
                if (_disposed) return;
                candidate.transform.SetParent(transform, false);
                var gltf = candidate.GetComponent<RuntimeGltfInstance>();
                gltf.ShowMeshes();
                gltf.EnableUpdateWhenOffscreen();
                var old = Avatar;
                Avatar = candidate;
                candidate = null;
                if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            }
            finally
            {
                if (candidate) Destroy(candidate.gameObject);
                IsLoading = false;
            }
        }

        public void SetMouth(float value)
        {
            if (Avatar) Avatar.Runtime.Expression.SetWeight(ExpressionKey.Aa, Mathf.Clamp01(value));
        }

        void OnDestroy() { _disposed = true; }
    }
}
