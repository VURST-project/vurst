using System;
using UnityEngine;

namespace Vurst
{
    /// <summary>One normalized response preference per region: 0 stable, 1 responsive.</summary>
    [Serializable]
    public sealed class TrackingTuning
    {
        public const float Default=.37f;
        public float head=Default,gaze=Default,expression=Default,torso=Default,arms=Default,fingers=Default,legs=Default;
        public TrackingTuning Clone()=>(TrackingTuning)MemberwiseClone();
        internal static float Clamp(float value)=>float.IsFinite(value)?Mathf.Clamp01(value):Default;
        public void Sanitize()
        {
            float Round(float v)=>Mathf.Round(Clamp(v)*100)/100;
            head=Round(head);gaze=Round(gaze);expression=Round(expression);torso=Round(torso);
            arms=Round(arms);fingers=Round(fingers);legs=Round(legs);
        }
        // Old independent controls may disagree, so migrate to their nearest combined preference.
        internal static TrackingTuning FromLegacy(float response,float stability)
        {
            float v=Mathf.Round(100*Mathf.Clamp01((Mathf.InverseLerp(5,50,response)+1-stability)*.5f))/100;
            return new TrackingTuning{head=v,gaze=v,expression=v,torso=v,arms=v,fingers=v,legs=v};
        }
        internal static float Response(float value)=>Mathf.Lerp(5,50,Clamp(value));
        internal static float Stability(float value)=>1-Clamp(value);
        internal static float Blend(float value,float dt)=>dt<=0?1:1-Mathf.Exp(-Response(value)*dt);
    }
}
