using System;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>
    /// Camera-input crop in normalized upright image coordinates (origin at the top left).
    /// Crops the existing pixels; never scales, invents or exposes pixels outside the original frame.
    /// The crop is remapped to provider coordinates and copied in contiguous raw rows, so the
    /// original orientation and mirroring metadata remain valid for both sensing and preview.
    /// This session-local cache is owned by the caller's capture thread.
    /// </summary>
    public sealed class CameraInputCrop
    {
        const float MinExtent = .01f;
        static readonly Rect FullFrame = new Rect(0, 0, 1, 1);
        CameraFrame _source, _snapshot;
        byte[] _working;
        public Rect Bounds { get; private set; } = FullFrame;
        public bool IsFullFrame => Bounds == FullFrame;

        public void SetBounds(Rect bounds)
        {
            if (!Finite(bounds.x) || !Finite(bounds.y) || !Finite(bounds.width) || !Finite(bounds.height))
                throw new ArgumentException("Crop bounds must be finite.", nameof(bounds));

            // Keep controls within the image, including an editable positive minimum extent.
            float x = Mathf.Clamp(bounds.x, 0, 1 - MinExtent);
            float y = Mathf.Clamp(bounds.y, 0, 1 - MinExtent);
            var next = new Rect(x, y,
                Mathf.Clamp(bounds.width, MinExtent, 1 - x),
                Mathf.Clamp(bounds.height, MinExtent, 1 - y));
            if (next == Bounds) return;
            Bounds = next;
            ClearCache();
        }

        public void Reset() => SetBounds(FullFrame);
        /// <summary>Release the cached frame references and staging bytes when capture is stopped.</summary>
        public void ClearCache() { _source = null; _snapshot = null; _working = null; }

        /// <summary>Returns a new immutable snapshot only if crop settings change or a new captured frame arrives.</summary>
        public CameraFrame Apply(CameraFrame frame)
        {
            if (frame == null) { ClearCache(); return null; }
            if (ReferenceEquals(frame, _source)) return _snapshot;

            var result = IsFullFrame ? frame : Crop(frame);
            _source = frame;
            _snapshot = result;
            return result;
        }

        CameraFrame Crop(CameraFrame input)
        {
            int rawWidth = input.Width, rawHeight = input.Height;
            bool swap = input.RotationDegrees == 90 || input.RotationDegrees == 270;
            int uprightWidth = swap ? rawHeight : rawWidth, uprightHeight = swap ? rawWidth : rawHeight;

            // Inclusive coverage at the crop edges, rounded only once in upright coordinates.
            int left = Mathf.Clamp(Mathf.FloorToInt(Bounds.xMin * uprightWidth), 0, uprightWidth - 1);
            int top = Mathf.Clamp(Mathf.FloorToInt(Bounds.yMin * uprightHeight), 0, uprightHeight - 1);
            int right = Mathf.Clamp(Mathf.CeilToInt(Bounds.xMax * uprightWidth), left + 1, uprightWidth);
            int bottom = Mathf.Clamp(Mathf.CeilToInt(Bounds.yMax * uprightHeight), top + 1, uprightHeight);
            if (left == 0 && top == 0 && right == uprightWidth && bottom == uprightHeight) return input;

            // The inverse of the MediaPipe adapter's upright mapping. Right-angle rotations and
            // vertical mirroring preserve rectangles, so opposite-corner extrema are sufficient.
            RawPoint(input, left, top, out int ax, out int ay);
            RawPoint(input, right - 1, bottom - 1, out int bx, out int by);
            int rawLeft = Math.Min(ax, bx), rawTop = Math.Min(ay, by);
            int width = Math.Abs(ax - bx) + 1, height = Math.Abs(ay - by) + 1;
            int stride = checked(width * 4), length = checked(stride * height);
            if (_working == null || _working.Length != length) _working = new byte[length];

            ReadOnlySpan<byte> rgba = input.Rgba;
            for (int row = 0; row < height; row++)
                rgba.Slice(((rawTop + row) * rawWidth + rawLeft) * 4, stride)
                    .CopyTo(_working.AsSpan(row * stride, stride));

            // CameraFrame copies this buffer into its immutable snapshot; immediately reusable.
            return new CameraFrame(width, height, input.RotationDegrees, input.VerticallyMirrored,
                input.Sequence, input.TimestampSeconds, _working);
        }

        static void RawPoint(CameraFrame frame, int x, int y, out int sx, out int sy)
        {
            int w = frame.Width, h = frame.Height;
            sx = x; sy = y;
            switch (frame.RotationDegrees)
            {
                case 90: sx = y; sy = h - 1 - x; break;
                case 180: sx = w - 1 - x; sy = h - 1 - y; break;
                case 270: sx = w - 1 - y; sy = x; break;
            }
            sy = frame.VerticallyMirrored ? sy : h - 1 - sy;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
