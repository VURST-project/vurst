using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    // A local Scene-view direction widget: six world directions plus projection switch.
    internal sealed class SceneOrientationGizmo : VisualElement
    {
        static readonly Vector3[] Directions={Vector3.right,Vector3.up,Vector3.forward,Vector3.left,Vector3.down,Vector3.back};
        static readonly Color[] Colors={new(.94f,.34f,.32f),new(.35f,.81f,.42f),new(.38f,.63f,1)};
        readonly Func<Quaternion> _rotation;
        readonly Action<Vector2> _snap;
        readonly Action _toggleProjection;
        readonly Func<bool> _orthographic;
        readonly Label _projection;
        readonly Label[] _labels=new Label[3];
        Vector2 Center=>new(contentRect.width*.5f,contentRect.height*.5f-6);
        Vector3 LocalAxis(int i)=>Quaternion.Inverse(_rotation())*Directions[i];
        Vector2 Endpoint(int i){var a=LocalAxis(i);return Center+new Vector2(a.x,-a.y)*21;}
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
            style.height=76;style.width=68;
            tooltip="X / Y / Z: view direction; center: perspective / orthographic";
            _projection=new Label{pickingMode=PickingMode.Ignore};
            _projection.style.position=Position.Absolute;_projection.style.bottom=0;_projection.style.left=0;_projection.style.right=0;
            _projection.style.unityTextAlign=TextAnchor.MiddleCenter;_projection.style.fontSize=10;
            Add(_projection);
            for(int i=0;i<3;i++){
                var label=new Label(new[]{"X","Y","Z"}[i]){pickingMode=PickingMode.Ignore};
                label.style.position=Position.Absolute;label.style.width=16;label.style.height=15;
                label.style.fontSize=10;label.style.color=Colors[i];label.style.unityTextAlign=TextAnchor.MiddleCenter;
                _labels[i]=label;Add(label);
            }
            RegisterCallback<GeometryChangedEvent>(_=>Refresh());
            generateVisualContent+=Draw;
            RegisterCallback<PointerDownEvent>(e=>{
                if(e.button!=0)return;
                var point=(Vector2)e.localPosition;
                int best=-1;float distance=9;
                for(int i=0;i<Directions.Length;i++){
                    var end=Endpoint(i);
                    if(Vector2.Distance(end,Center)<9)continue;
                    float d=Vector2.Distance(point,end);
                    if(d<distance){distance=d;best=i;}
                }
                if(best>=0)SelectAxis(best);
                else if(Vector2.Distance(point,Center)<11||point.y>contentRect.height-15)ToggleProjection();
                e.StopPropagation();
            });
            Refresh();
        }
        internal void Refresh(){
            _projection.text=_orthographic()?"Ortho":"Persp";
            for(int i=0;i<3;i++){
                var end=Endpoint(i);var delta=end-Center;bool visible=delta.magnitude>=9;
                _labels[i].style.display=visible?DisplayStyle.Flex:DisplayStyle.None;
                var pos=end+delta.normalized*6;
                _labels[i].style.left=pos.x-8;_labels[i].style.top=pos.y-7;
            }
            MarkDirtyRepaint();
        }
        void Draw(MeshGenerationContext ctx)
        {
            var pen=ctx.painter2D;
            void Square(Vector2 point,float size,Color color){
                pen.fillColor=color;pen.BeginPath();pen.MoveTo(point+new Vector2(-size,-size));
                pen.LineTo(point+new Vector2(size,-size));pen.LineTo(point+new Vector2(size,size));
                pen.LineTo(point+new Vector2(-size,size));pen.ClosePath();pen.Fill();
            }
            for(int i=0;i<Directions.Length;i++){
                var end=Endpoint(i);if(Vector2.Distance(end,Center)<9)continue;
                Color color=Colors[i%3];if(i>=3)color=Color.Lerp(color,new Color(.23f,.25f,.3f),.55f);
                pen.strokeColor=color;pen.lineWidth=2;pen.BeginPath();pen.MoveTo(Center);pen.LineTo(end);pen.Stroke();
                Square(end,i<3?4.5f:3.5f,color);
            }
            Square(Center,4.5f,new Color(.82f,.85f,.89f));
        }
    }
}
