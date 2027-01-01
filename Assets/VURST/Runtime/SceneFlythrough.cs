using UnityEngine;
using UnityEngine.InputSystem;

namespace Vurst
{
    /// <summary>Shared Scene view navigation math. Flythrough never changes capture state.</summary>
    internal sealed class SceneFlythrough
    {
        float _speed=1.5f;
        public bool Active {get;private set;}
        public static bool RightHeld=>Mouse.current?.rightButton.isPressed??false;
        public void Start()=>Active=true;
        public void Stop()=>Active=false;
        public void AdjustSpeed(float scroll)=>_speed=Mathf.Clamp(_speed*Mathf.Exp(-scroll*.12f),.05f,40f);
        internal static Vector3 Movement(Quaternion rotation,Vector3 direction,float speed,float dt,bool fast)
            =>rotation*Vector3.ClampMagnitude(direction,1)*speed*Mathf.Clamp(dt,0,.1f)*(fast?3f:1f);
        public Vector3 Tick(Quaternion rotation,float dt)
        {
            var k=Keyboard.current;
            if(!Active||k==null)return Vector3.zero;
            float Axis(Key positive,Key negative)=>(k[positive].isPressed?1:0)-(k[negative].isPressed?1:0);
            var direction=new Vector3(Axis(Key.D,Key.A),Axis(Key.E,Key.Q),Axis(Key.W,Key.S));
            return Movement(rotation,direction,_speed,dt,k.leftShiftKey.isPressed||k.rightShiftKey.isPressed);
        }
        internal static void Look(ref float yaw,ref float pitch,Vector2 delta)
        {
            yaw=Mathf.Repeat(yaw+delta.x*.22f+180,360)-180;
            pitch=Mathf.Clamp(pitch+delta.y*.22f,-89,89);
        }
        internal static float FrameDistance(float radius,float verticalFov,float aspect)
        {
            var half=verticalFov*.5f*Mathf.Deg2Rad;
            var limiting=Mathf.Min(half,Mathf.Atan(Mathf.Tan(half)*Mathf.Max(.1f,aspect)));
            return Mathf.Max(.45f,radius/Mathf.Max(.01f,Mathf.Sin(limiting))*1.1f);
        }
    }
}
