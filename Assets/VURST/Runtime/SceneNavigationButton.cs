using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    // Explicit, compact Scene-view commands with distinct hand and framing silhouettes.
    internal static class SceneNavigationButton
    {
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
        internal static void Style(Button button,string label=null)
        {
            button.AddToClassList("scene-nav-command");
            if(!string.IsNullOrEmpty(label))button.Add(new Label(label){pickingMode=PickingMode.Ignore});
        }
        internal static Button Create(bool frame,string label,Action action)
        {
            var b=new Button(action){tooltip=label};
            b.AddToClassList("scene-nav-command");
            b.style.flexDirection=FlexDirection.Row;b.style.alignItems=Align.Center;
            var icon=new VisualElement{pickingMode=PickingMode.Ignore};
            icon.style.width=16;icon.style.height=16;icon.style.flexShrink=0;icon.style.marginRight=3;
            icon.generateVisualContent+=ctx=>{
                var p=ctx.painter2D; p.strokeColor=new Color(.94f,.95f,.96f);p.lineWidth=1.5f;
                void Line(params Vector2[] points){p.BeginPath();p.MoveTo(points[0]);for(int i=1;i<points.Length;i++)p.LineTo(points[i]);p.Stroke();}
                if(frame){
                    Line(new(1,5),new(1,1),new(5,1));Line(new(11,1),new(15,1),new(15,5));
                    Line(new(15,11),new(15,15),new(11,15));Line(new(5,15),new(1,15),new(1,11));
                    Line(new(6,8),new(10,8));Line(new(8,6),new(8,10));
                }else{
                    Line(new(5,14),new(2,9),new(2,7),new(4,7),new(6,10),new(6,2),new(8,2),new(8,7),
                        new(8,1),new(10,1),new(10,7),new(10,3),new(12,3),new(12,8),new(12,5),new(14,5),new(14,11),
                        new(12,15),new(6,15),new(5,14));
                }
            };
            b.Add(icon);b.Add(new Label(label){pickingMode=PickingMode.Ignore});
            return b;
        }
    }
}
