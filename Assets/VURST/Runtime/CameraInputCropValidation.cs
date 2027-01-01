using System;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Hardware-free checks; entry point for the Windows player smoke run.</summary>
    public static class CameraInputCropValidation
    {
        public static bool ValidateSynthetic()
        {
            var crop = new CameraInputCrop();
            var marker = new byte[8 * 4 * 4];
            for (int i = 0; i < marker.Length / 4; i++)
            {
                marker[i * 4] = (byte)(i + 1);
                marker[i * 4 + 1] = (byte)(255 - i);
                marker[i * 4 + 2] = (byte)(2 * i);
                marker[i * 4 + 3] = 255;
            }

            // An asymmetric rectangle in both landscape and portrait exposes all orientation errors.
            foreach (int rotation in new[] { 0, 90, 180, 270 })
            foreach (bool mirrored in new[] { false, true })
            {
                var input = new CameraFrame(8, 4, rotation, mirrored, 5, 2.75, marker);
                crop.Reset();
                if (!ReferenceEquals(input, crop.Apply(input))) return false;
                crop.SetBounds(new Rect(.25f, .25f, .5f, .75f));
                var result = crop.Apply(input);
                if (!ReferenceEquals(result, crop.Apply(input)) || result == input ||
                    result.Sequence != input.Sequence || result.TimestampSeconds != input.TimestampSeconds ||
                    result.RotationDegrees != input.RotationDegrees ||
                    result.VerticallyMirrored != input.VerticallyMirrored) return false;

                CameraDebugPreview.Dimensions(input, out int w, out int h);
                CameraDebugPreview.Dimensions(result, out int cw, out int ch);
                if (cw != w / 2 || ch != h * 3 / 4) return false;
                var full = new byte[w * h * 4];
                var cut = new byte[cw * ch * 4];
                CameraDebugPreview.CopyUpright(input, full);
                CameraDebugPreview.CopyUpright(result, cut);
                // Textures' upright byte rows are bottom-up; map the same top-left crop here.
                int left = w / 4;
                for (int row = 0; row < ch; row++)
                    if (!full.AsSpan((row * w + left) * 4, cw * 4)
                        .SequenceEqual(cut.AsSpan(row * cw * 4, cw * 4))) return false;

                // The staging buffer is reused, but the previous snapshot must stay immutable.
                var before = result.Rgba.ToArray();
                var different = new CameraFrame(8, 4, rotation, mirrored, 5, 3, new byte[marker.Length]);
                crop.Apply(different);
                if (!result.Rgba.SequenceEqual(before)) return false;

                // A crop change must invalidate the cached result even for the same source.
                crop.SetBounds(new Rect(-.2f, 2, 9, -.5f));
                var edge = crop.Apply(input);
                CameraDebugPreview.Dimensions(edge, out int ew, out int eh);
                if (ew != w || eh != 1) return false;
                crop.Reset();
                if (!ReferenceEquals(input, crop.Apply(input))) return false;
                if (crop.Apply(null) != null) return false;
            }

            try { crop.SetBounds(new Rect(float.NaN, 0, .5f, 1)); }
            catch (ArgumentException) { return true; }
            return false;
        }
    }
}
