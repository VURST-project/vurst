using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    // The tool strip shows icons; full action names remain in each hover tooltip.
    internal static class SceneNavigationButton
    {
        internal enum Tool { Hand, Move, Orbit, Rotate, Zoom, Frame, Reset }
        internal static VisualElement Toolbar(VisualElement viewport)
        {
            var bar=new VisualElement{name="scene-tool-bar"};bar.AddToClassList("gizmo-tools");
            void Fit(){float width=viewport.contentRect.width;if(float.IsFinite(width)&&width>0)bar.style.maxWidth=Mathf.Max(80,width-116);}
            viewport.RegisterCallback<GeometryChangedEvent>(_=>Fit());
            Fit();return bar;
        }
        internal static void Separator(VisualElement bar)
        {
            var divider=new VisualElement{pickingMode=PickingMode.Ignore};
            divider.AddToClassList("gizmo-divider");bar.Add(divider);
        }
        internal static Button Create(Tool tool,string tooltip,string key,Action action)
        {
            var b=new Button(action){tooltip=string.IsNullOrEmpty(key)?tooltip:$"{tooltip} ({key})"};
            b.AddToClassList("scene-nav-command");
            var icon=new VisualElement{name="scene-tool-icon",pickingMode=PickingMode.Ignore};
            icon.AddToClassList("scene-tool-icon");
            // Use the established FreeGameUI assets where their silhouettes match the action.
            string asset=tool==Tool.Move?"ic_system_move_01":tool==Tool.Reset?"ic_system_rotate-counterclockwise_01":null;
            var texture=asset==null?null:Resources.Load<Texture2D>("VurstUI/"+asset);
            if(texture)icon.Add(new Image{image=texture,scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore,
                style={width=18,height=18}});
            else icon.generateVisualContent+=ctx=>Draw(ctx,tool);
            b.Add(icon);
            if(!string.IsNullOrEmpty(key)){
                var badge=new Label(key){name="scene-tool-key",pickingMode=PickingMode.Ignore};
                badge.AddToClassList("scene-tool-key");b.Add(badge);
            }
            return b;
        }
        static void Draw(MeshGenerationContext ctx,Tool tool)
        {
            var p=ctx.painter2D;p.strokeColor=new Color(.94f,.95f,.96f);p.lineWidth=1.45f;
            void Line(params Vector2[] points){p.BeginPath();p.MoveTo(points[0]);for(int i=1;i<points.Length;i++)p.LineTo(points[i]);p.Stroke();}
            void Ellipse(Vector2 center,float rx,float ry,float tilt=0,float start=0,float end=360){
                p.BeginPath();
                for(int i=0;i<=24;i++){
                    float a=Mathf.Lerp(start,end,i/24f)*Mathf.Deg2Rad,c=Mathf.Cos(tilt),s=Mathf.Sin(tilt);
                    var v=new Vector2(rx*Mathf.Cos(a),ry*Mathf.Sin(a));var point=center+new Vector2(v.x*c-v.y*s,v.x*s+v.y*c);
                    if(i==0)p.MoveTo(point);else p.LineTo(point);
                }
                p.Stroke();
            }
            switch(tool){
                case Tool.Frame:
                    Line(new(1,6),new(1,1),new(6,1));Line(new(12,1),new(17,1),new(17,6));
                    Line(new(17,12),new(17,17),new(12,17));Line(new(6,17),new(1,17),new(1,12));
                    Line(new(6,9),new(12,9));Line(new(9,6),new(9,12));break;
                case Tool.Hand:
                    Line(new(6,16),new(2,10),new(2,8),new(4,8),new(7,11),new(7,3),new(9,3),new(9,8),
                        new(9,1),new(11,1),new(11,8),new(11,3),new(13,3),new(13,9),new(13,5),new(15,5),new(15,12),
                        new(13,17),new(7,17),new(6,16));break;
                case Tool.Orbit:
                    Ellipse(new(9,9),7,4,-.5f);Ellipse(new(9,9),4,7,-.5f);
                    Ellipse(new(9,9),1,1);break;
                case Tool.Rotate:
                    Ellipse(new(9,9),6.8f,6.8f,0,35,315);Line(new(11,2),new(14,4),new(15,0));
                    Ellipse(new(9,9),1.1f,1.1f);break;
                case Tool.Zoom:
                    Ellipse(new(7.5f,7.5f),5.5f,5.5f);Line(new(12,12),new(17,17));
                    Line(new(5,7.5f),new(10,7.5f));Line(new(7.5f,5),new(7.5f,10));break;
                case Tool.Move:
                    Line(new(1,9),new(17,9));Line(new(9,1),new(9,17));
                    Line(new(4,6),new(1,9),new(4,12));Line(new(14,6),new(17,9),new(14,12));
                    Line(new(6,4),new(9,1),new(12,4));Line(new(6,14),new(9,17),new(12,14));break;
                case Tool.Reset:
                    Ellipse(new(9,9),6.7f,6.7f,0,225,545);Line(new(1,3),new(4,6),new(7,3));break;
            }
        }
    }
}
