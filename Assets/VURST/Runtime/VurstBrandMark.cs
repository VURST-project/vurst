using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>Small vector rendering of the approved monochrome V/U mark in brand/icon.png.</summary>
    internal sealed class VurstBrandMark : VisualElement
    {
        internal VurstBrandMark()
        {
            name="brand-icon";pickingMode=PickingMode.Ignore;AddToClassList("brand-icon");
            generateVisualContent+=Draw;
        }
        void Draw(MeshGenerationContext ctx)
        {
            // Coordinates follow the four planar faces of the repository's brand mark.
            float size=Mathf.Min(contentRect.width,contentRect.height)-4;
            if(size<=0)return;
            var center=contentRect.center;float scale=size/712f;
            Vector2 P(Vector2 p)=>center+(p-new Vector2(512,518))*scale;
            var pen=ctx.painter2D;pen.fillColor=new Color(.98f,.98f,.98f);
            void Face(params Vector2[] points){
                pen.BeginPath();pen.MoveTo(P(points[0]));
                for(int i=1;i<points.Length;i++)pen.LineTo(P(points[i]));
                pen.ClosePath();pen.Fill();
            }
            Face(new(184,263),new(361,162),new(454,215),new(277,319));
            Face(new(570,215),new(662,162),new(840,263),new(747,319));
            Face(new(170,280),new(271,341),new(271,587),new(512,741),new(753,587),new(753,341),
                new(853,280),new(853,655),new(512,874),new(170,655));
            Face(new(362,293),new(462,236),new(462,478),new(512,511),new(562,478),new(562,236),
                new(662,293),new(662,535),new(512,630),new(362,535));
        }
    }
}
