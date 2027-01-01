using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Local diagnostic geometry over the letterboxed inference image, never the output camera.</summary>
    internal sealed class TrackingPreviewOverlay : VisualElement
    {
        SensingFrame _frame;
        Texture _image;
        internal SensingFrame Frame=>_frame;
        internal static readonly Color FaceColor=new Color(.25f,1f,.8f,1f);
        internal static readonly Color LeftColor=new Color(.38f,.76f,1f,1f);
        internal static readonly Color RightColor=new Color(1f,.72f,.24f,1f);
        static readonly int[] BodyEdges={11,12,11,13,13,15,12,14,14,16,11,23,12,24,23,24,23,25,25,27,24,26,26,28,27,29,29,31,28,30,30,32};
        static readonly Color BodyColor=new Color(.8f,.55f,1,1);
        static readonly int[] HandEdges={0,1,1,2,2,3,3,4,0,5,5,6,6,7,7,8,5,9,9,10,10,11,11,12,9,13,13,14,14,15,15,16,13,17,0,17,17,18,18,19,19,20};
        public TrackingPreviewOverlay()
        {
            name="tracking-preview-overlay";pickingMode=PickingMode.Ignore;
            AddToClassList("camera-crop-overlay");style.display=DisplayStyle.None;
            generateVisualContent+=Draw;
            RegisterCallback<GeometryChangedEvent>(_=>MarkDirtyRepaint());
        }
        internal void SetFrame(SensingFrame frame,Texture image)
        {
            if(ReferenceEquals(frame,_frame)&&ReferenceEquals(image,_image))return;
            _frame=frame;_image=image;
            style.display=frame!=null&&image?DisplayStyle.Flex:DisplayStyle.None;
            MarkDirtyRepaint();
        }
        internal static Rect FitImage(Vector2 size,int width,int height)
        {
            if(size.x<1||size.y<1||width<1||height<1)return default;
            float k=Mathf.Min(size.x/width,size.y/height);
            var dim=new Vector2(width*k,height*k);
            return new Rect((size-dim)*.5f,dim);
        }
        internal static bool TryProject(Rect rect,SensingPoint point,out Vector2 position)
        {
            position=default;
            if(rect.width<1||rect.height<1||point.X<0||point.X>1||point.Y<0||point.Y>1)return false;
            position=new Vector2(rect.x+point.X*rect.width,rect.y+point.Y*rect.height);
            return true;
        }
        internal Rect ImageRect=>_image?FitImage(contentRect.size,_image.width,_image.height):default;
        static Color HandColor(HandSide side)=>side==HandSide.Left?LeftColor:side==HandSide.Right?RightColor:Color.white;
        void Draw(MeshGenerationContext ctx)
        {
            if(_frame==null||!_image)return;
            var rect=ImageRect;if(rect.width<1||rect.height<1)return;
            var painter=ctx.painter2D;
            foreach(var hand in _frame.Hands)
            {
                painter.strokeColor=HandColor(hand.Side);painter.lineWidth=1.6f;painter.BeginPath();
                for(int i=0;i<HandEdges.Length;i+=2)
                    if(TryProject(rect,hand.Landmarks[HandEdges[i]],out var a)&&TryProject(rect,hand.Landmarks[HandEdges[i+1]],out var b))
                    {painter.MoveTo(a);painter.LineTo(b);}
                painter.Stroke();
            }
            var bodyPoints=new List<SensingPoint>(33);
            if(_frame.Body!=null){
                var points=_frame.Body.ImageLandmarks;
                painter.strokeColor=BodyColor;painter.lineWidth=1.5f;painter.BeginPath();
                for(int i=0;i<BodyEdges.Length;i+=2){
                    var a=points[BodyEdges[i]];var b=points[BodyEdges[i+1]];
                    if(BodyRig.Visible(a)&&BodyRig.Visible(b)&&TryProject(rect,a.Point,out var x)&&TryProject(rect,b.Point,out var y))
                    {painter.MoveTo(x);painter.LineTo(y);}
                }
                painter.Stroke();
                // Derived neck base (shoulder midpoint) and head centre (ear midpoint) are independent of face mesh landmarks.
                var ls=points[(int)BodyLandmark.LeftShoulder];var rs=points[(int)BodyLandmark.RightShoulder];
                var le=points[(int)BodyLandmark.LeftEar];var re=points[(int)BodyLandmark.RightEar];var nose=points[(int)BodyLandmark.Nose];
                SensingPoint Mid(SensingPoint a,SensingPoint b)=>new SensingPoint((a.X+b.X)*.5f,(a.Y+b.Y)*.5f,(a.Z+b.Z)*.5f);
                if(BodyRig.Visible(ls)&&BodyRig.Visible(rs)&&BodyRig.Visible(le)&&BodyRig.Visible(re)){
                    var neck=Mid(ls.Point,rs.Point);var head=Mid(le.Point,re.Point);
                    bodyPoints.Add(neck);bodyPoints.Add(head);
                    if(TryProject(rect,neck,out var neckPixel)&&TryProject(rect,head,out var headPixel)){
                        painter.BeginPath();painter.MoveTo(neckPixel);painter.LineTo(headPixel);
                        if(BodyRig.Visible(nose)&&TryProject(rect,nose.Point,out var nosePixel))painter.LineTo(nosePixel);
                        painter.Stroke();
                    }
                }
                foreach(var point in points)if(BodyRig.Visible(point))bodyPoints.Add(point.Point);
            }
            // A single small mesh for all point markers avoids one painter path per landmark.
            int count=0;
            void Count(IReadOnlyList<SensingPoint> points){foreach(var point in points)if(TryProject(rect,point,out _))count++;}
            Count(bodyPoints);Count(_frame.FaceLandmarks);foreach(var hand in _frame.Hands)Count(hand.Landmarks);
            if(count==0||count>16000)return;
            var mesh=ctx.Allocate(count*4,count*6);ushort vertex=0;
            void Points(IReadOnlyList<SensingPoint> points,Color32 color,float radius)
            {
                foreach(var point in points)
                {
                    if(!TryProject(rect,point,out var p))continue;
                    float x0=Mathf.Max(rect.xMin,p.x-radius),x1=Mathf.Min(rect.xMax,p.x+radius);
                    float y0=Mathf.Max(rect.yMin,p.y-radius),y1=Mathf.Min(rect.yMax,p.y+radius);
                    void V(float x,float y)=>mesh.SetNextVertex(new Vertex{position=new Vector3(x,y,Vertex.nearZ),tint=color,uv=Vector2.zero});
                    V(x0,y0);V(x1,y0);V(x1,y1);V(x0,y1);
                    mesh.SetNextIndex(vertex);mesh.SetNextIndex((ushort)(vertex+1));mesh.SetNextIndex((ushort)(vertex+2));
                    mesh.SetNextIndex(vertex);mesh.SetNextIndex((ushort)(vertex+2));mesh.SetNextIndex((ushort)(vertex+3));
                    vertex+=4;
                }
            }
            Points(bodyPoints,BodyColor,2f);Points(_frame.FaceLandmarks,FaceColor,.85f);
            foreach(var hand in _frame.Hands)Points(hand.Landmarks,HandColor(hand.Side),2f);
        }
    }
}
