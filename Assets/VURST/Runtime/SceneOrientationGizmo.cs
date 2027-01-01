using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    // Local Scene-view direction widget. Depth-sorted axis cones and a view cube share
    // the same hit geometry; projection is also a distinct, labelled command.
    internal sealed class SceneOrientationGizmo : VisualElement
    {
        static readonly Vector3[] Directions={Vector3.right,Vector3.up,Vector3.forward,Vector3.left,Vector3.down,Vector3.back};
        static readonly Color[] Colors={new(.91f,.36f,.34f),new(.37f,.80f,.48f),new(.40f,.65f,.98f)};
        readonly Func<Quaternion> _rotation;
        readonly Action<Vector2> _snap;
        readonly Action _toggleProjection;
        readonly Func<bool> _orthographic;
        readonly Button _projection;
        readonly Label[] _labels=new Label[6];
        int _hover=-1;
        bool _cubeHover;
        Vector2 Center=>new(contentRect.width*.5f,42);
        Vector3 LocalAxis(int i)=>Quaternion.Inverse(_rotation())*Directions[i];
        internal Vector2 Endpoint(int i)
        {
            Vector2 Raw(int index){
                var a=LocalAxis(index);var planar=new Vector2(a.x,-a.y);
                if(planar.magnitude<.26f)return new Vector2(index<3?1:-1,1).normalized*18;
                return planar*29;
            }
            var pos=Raw(i);
            // At diagonal views two world axes may project onto the same spot.
            // Split their tips tangentially so both directions remain selectable.
            for(int j=0;j<Directions.Length;j++){
                if(i==j)continue;
                var other=Raw(j);
                if(Vector2.Distance(Raw(i),other)>=13||Vector2.Dot(pos,other)<=0)continue;
                var mid=(Raw(i)+other).normalized;
                var tangent=new Vector2(-mid.y,mid.x);
                float sign=Vector2.Dot(Raw(i)-other,tangent);
                if(Mathf.Abs(sign)<.01f)sign=i<j?-1:1;
                pos+=tangent*Mathf.Sign(sign)*7.5f;
            }
            return Center+new Vector2(Mathf.Clamp(pos.x,-29,29),Mathf.Clamp(pos.y,-29,29));
        }
        internal static Vector2 AxisAngles(int i)=>i switch
        {
            0=>new Vector2(0,-90),1=>new Vector2(90,0),2=>new Vector2(0,180),
            3=>new Vector2(0,90),4=>new Vector2(-90,0),_=>Vector2.zero
        };
        internal void SelectAxis(int i)=>_snap(AxisAngles(i));
        internal void ToggleProjection()=>_toggleProjection();
        internal SceneOrientationGizmo(Func<Quaternion> rotation,Action<Vector2> snap,Func<bool> orthographic,Action toggleProjection)
        {
            _rotation=rotation;_snap=snap;_orthographic=orthographic;_toggleProjection=toggleProjection;
            name="scene-orientation-gizmo";AddToClassList("orientation-gizmo");
            tooltip="X / Y / Z: view direction; cube: perspective / orthographic";
            _projection=new Button(ToggleProjection){name="scene-projection-toggle",tooltip="Perspective / Orthographic"};
            _projection.AddToClassList("gizmo-projection");Add(_projection);
            for(int i=0;i<6;i++){
                var label=new Label((i>=3?"-":"")+new[]{"X","Y","Z"}[i%3]){pickingMode=PickingMode.Ignore};
                label.style.position=Position.Absolute;label.style.width=20;label.style.height=14;
                label.style.fontSize=10;label.style.unityFontStyleAndWeight=FontStyle.Bold;
                label.style.unityTextAlign=TextAnchor.MiddleCenter;
                _labels[i]=label;Add(label);
            }
            RegisterCallback<GeometryChangedEvent>(_=>Refresh());
            generateVisualContent+=Draw;
            RegisterCallback<PointerMoveEvent>(e=>{
                var point=(Vector2)e.localPosition;
                var axis=HitAxis(point);bool cube=axis<0&&Vector2.Distance(point,Center)<10;
                if(axis!=_hover||cube!=_cubeHover){_hover=axis;_cubeHover=cube;MarkDirtyRepaint();}
            });
            RegisterCallback<PointerLeaveEvent>(_=>{_hover=-1;_cubeHover=false;MarkDirtyRepaint();});
            RegisterCallback<PointerDownEvent>(e=>{
                if(e.button!=0||e.target!=this)return;
                var point=(Vector2)e.localPosition;
                var axis=HitAxis(point);
                if(axis>=0)SelectAxis(axis);
                else if(Vector2.Distance(point,Center)<11)ToggleProjection();
                e.StopPropagation();
            });
            Refresh();
        }
        Vector2 LabelPosition(int i)
        {
            var end=Endpoint(i);var delta=end-Center;
            return end+delta.normalized*8;
        }
        internal int HitAxis(Vector2 point)
        {
            int best=-1;float distance=9;
            for(int i=0;i<Directions.Length;i++){
                float d=Vector2.Distance(point,Endpoint(i));
                if(d<distance){distance=d;best=i;}
            }
            if(best>=0)return best;
            for(int i=0;i<Directions.Length;i++){
                float d=Vector2.Distance(point,LabelPosition(i));
                if(d<distance){distance=d;best=i;}
            }
            return best;
        }
        Color AxisColor(int i)=>i<3?Colors[i]:Color.Lerp(Colors[i%3],new Color(.62f,.66f,.72f),.56f);
        internal void Refresh(){
            _projection.text=_orthographic()?"Orthographic":"Perspective";
            for(int i=0;i<6;i++){
                var pos=LabelPosition(i);
                _labels[i].style.left=pos.x-10;_labels[i].style.top=pos.y-7;
                _labels[i].style.color=AxisColor(i);
            }
            MarkDirtyRepaint();
        }
        void Draw(MeshGenerationContext ctx)
        {
            var pen=ctx.painter2D;
            void Polygon(Color color,params Vector2[] points){
                pen.fillColor=color;pen.BeginPath();pen.MoveTo(points[0]);
                for(int i=1;i<points.Length;i++)pen.LineTo(points[i]);pen.ClosePath();pen.Fill();
            }
            void Cone(int i){
                var tip=Endpoint(i);var dir=(tip-Center).normalized;var side=new Vector2(-dir.y,dir.x);
                var color=AxisColor(i);if(_hover==i)color=Color.Lerp(color,Color.white,.45f);
                pen.strokeColor=color;pen.lineWidth=_hover==i?2.5f:1.6f;
                pen.BeginPath();pen.MoveTo(Center+dir*7);pen.LineTo(tip-dir*6);pen.Stroke();
                var bottom=tip-dir*8;
                Polygon(color,tip,bottom+side*4.4f,bottom-side*4.4f);
                if(_hover==i)Polygon(new Color(1,1,1,.24f),tip+dir*2,bottom+side*5.5f,bottom-side*5.5f);
            }
            // Back axes, cube, then front axes: their overlap communicates depth.
            for(int i=0;i<6;i++)if(LocalAxis(i).z>=0)Cone(i);
            var inv=Quaternion.Inverse(_rotation());
            Vector2 Project(Vector3 p){var v=inv*p;return Center+new Vector2(v.x,-v.y)*6;}
            for(int i=0;i<6;i++){
                var n=Directions[i];if((inv*n).z>=0)continue;
                var a=Directions[(i%3+1)%3];var b=Directions[(i%3+2)%3];
                var shade=_cubeHover ? .87f : .60f+(i%3)*.08f;
                Polygon(new Color(shade,shade+.02f,shade+.05f),Project(n-a-b),Project(n+a-b),Project(n+a+b),Project(n-a+b));
            }
            for(int i=0;i<6;i++)if(LocalAxis(i).z<0)Cone(i);
        }
    }
}
