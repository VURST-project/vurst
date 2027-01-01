using UnityEngine;
using UnityEngine.InputSystem;

namespace Vurst
{
    /// <summary>Shared Scene view navigation math. Flythrough never changes capture state.</summary>
    internal sealed class SceneFlythrough
    {
        float _speed=1.5f;
        readonly System.Collections.Generic.HashSet<KeyCode> _held=new();
        public bool Active {get;private set;}
        public static bool RightHeld=>Mouse.current?.rightButton.isPressed??false;
        public void Start(){_held.Clear();Active=true;}
        public void Stop(){Active=false;_held.Clear();}
        public void HandleKey(KeyCode key,bool down)
        {
            if(!Active)return;
            if(key!=KeyCode.W&&key!=KeyCode.A&&key!=KeyCode.S&&key!=KeyCode.D&&
                key!=KeyCode.Q&&key!=KeyCode.E&&key!=KeyCode.LeftShift&&key!=KeyCode.RightShift)return;
            if(down)_held.Add(key);else _held.Remove(key);
        }
        public void AdjustSpeed(float scroll)=>_speed=Mathf.Clamp(_speed*Mathf.Exp(-scroll*.12f),.05f,40f);
        internal static Vector3 Movement(Quaternion rotation,Vector3 direction,float speed,float dt,bool fast)
            {
            var world=rotation*new Vector3(direction.x,0,direction.z)+Vector3.up*direction.y;
            return Vector3.ClampMagnitude(world,1)*speed*Mathf.Clamp(dt,0,.1f)*(fast?3f:1f);
        }
        public Vector3 Tick(Quaternion rotation,float dt)
        {
            var k=Keyboard.current;
            if(!Active)return Vector3.zero;
            bool Held(Key key,KeyCode code)=>(k!=null&&k[key].isPressed)||_held.Contains(code);
            float Axis(Key positive,KeyCode p,Key negative,KeyCode n)=>(Held(positive,p)?1:0)-(Held(negative,n)?1:0);
            var direction=new Vector3(Axis(Key.D,KeyCode.D,Key.A,KeyCode.A),
                Axis(Key.E,KeyCode.E,Key.Q,KeyCode.Q),Axis(Key.W,KeyCode.W,Key.S,KeyCode.S));
            return Movement(rotation,direction,_speed,dt,Held(Key.LeftShift,KeyCode.LeftShift)||Held(Key.RightShift,KeyCode.RightShift));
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
