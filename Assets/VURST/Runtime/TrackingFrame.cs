using UnityEngine;

namespace Vurst
{
    // Provider-neutral, in-memory data only. The MediaPipe adapter owns timestamp and coordinate conversion.
    public readonly struct TrackingFrame
    {
        public readonly double TimestampSeconds;
        public readonly bool HasFace;
        public readonly Quaternion HeadRotation;
        public readonly float MouthOpen;
        public readonly Vector3[] LeftHand;
        public readonly Vector3[] RightHand;

        public TrackingFrame(double timestampSeconds, bool hasFace, Quaternion headRotation,
            float mouthOpen, Vector3[] leftHand, Vector3[] rightHand)
        {
            TimestampSeconds = timestampSeconds;
            HasFace = hasFace;
            HeadRotation = headRotation;
            MouthOpen = Mathf.Clamp01(mouthOpen);
            LeftHand = CopyHand(leftHand);
            RightHand = CopyHand(rightHand);
        }
        static Vector3[] CopyHand(Vector3[] landmarks)
        {
            if (landmarks == null) return null;
            if (landmarks.Length != 21) throw new System.ArgumentException("A hand must contain 21 landmarks.");
            return (Vector3[])landmarks.Clone();
        }
    }
    public interface ITrackingProvider
    {
        bool IsRunning { get; }
        bool TryGetLatestFrame(out TrackingFrame frame);
        void Stop();
    }
}
