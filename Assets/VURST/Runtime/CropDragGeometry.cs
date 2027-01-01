using System;
using UnityEngine;

namespace Vurst
{
    [Flags]
    internal enum CropDragMode { None=0, Left=1, Right=2, Top=4, Bottom=8, Move=16, New=32 }

    /// <summary>Display-space hit testing and normalized upright crop transformations. No image processing during drag.</summary>
    internal static class CropDragGeometry
    {
        public const float HandleSize=8, HitRadius=11, MinExtent=.02f;
        public static Rect ToDisplay(Rect frame,Rect normalized)=>new Rect(
            frame.x+normalized.x*frame.width,frame.y+normalized.y*frame.height,normalized.width*frame.width,normalized.height*frame.height);
        public static Vector2 ToNormalized(Rect frame,Vector2 p)=>new Vector2(
            Mathf.Clamp01((p.x-frame.x)/frame.width),Mathf.Clamp01((p.y-frame.y)/frame.height));

        public static CropDragMode Hit(Rect frame,Rect normalized,Vector2 p,float radius=HitRadius)
        {
            if(frame.width<=0||frame.height<=0)return CropDragMode.None;
            var box=ToDisplay(frame,normalized);
            if(p.x>=box.xMin-radius&&p.x<=box.xMax+radius&&p.y>=box.yMin-radius&&p.y<=box.yMax+radius)
            {
                float l=Mathf.Abs(p.x-box.xMin),r=Mathf.Abs(p.x-box.xMax),t=Mathf.Abs(p.y-box.yMin),b=Mathf.Abs(p.y-box.yMax);
                CropDragMode result=CropDragMode.None;
                if(Mathf.Min(l,r)<=radius)result|=l<=r?CropDragMode.Left:CropDragMode.Right;
                if(Mathf.Min(t,b)<=radius)result|=t<=b?CropDragMode.Top:CropDragMode.Bottom;
                if(result!=CropDragMode.None)return result;
                if(box.Contains(p))return CropDragMode.Move;
            }
            return frame.Contains(p)?CropDragMode.New:CropDragMode.None;
        }

        public static Rect Apply(Rect original,CropDragMode mode,Vector2 start,Vector2 now)
        {
            Vector2 d=now-start;
            if(mode==CropDragMode.New)
                return Rect.MinMaxRect(Mathf.Clamp01(Mathf.Min(start.x,now.x)),Mathf.Clamp01(Mathf.Min(start.y,now.y)),
                    Mathf.Clamp01(Mathf.Max(start.x,now.x)),Mathf.Clamp01(Mathf.Max(start.y,now.y)));
            if(mode==CropDragMode.Move)
                return new Rect(Mathf.Clamp(original.x+d.x,0,Mathf.Max(0,1-original.width)),
                    Mathf.Clamp(original.y+d.y,0,Mathf.Max(0,1-original.height)),original.width,original.height);
            float l=original.xMin,r=original.xMax,t=original.yMin,b=original.yMax;
            float minW=Mathf.Min(MinExtent,original.width),minH=Mathf.Min(MinExtent,original.height);
            if((mode&CropDragMode.Left)!=0)l=Mathf.Clamp(l+d.x,0,r-minW);
            if((mode&CropDragMode.Right)!=0)r=Mathf.Clamp(r+d.x,l+minW,1);
            if((mode&CropDragMode.Top)!=0)t=Mathf.Clamp(t+d.y,0,b-minH);
            if((mode&CropDragMode.Bottom)!=0)b=Mathf.Clamp(b+d.y,t+minH,1);
            return Rect.MinMaxRect(l,t,r,b);
        }

        public static bool CanCommit(Rect rect,CropDragMode mode)=>mode!=CropDragMode.None&&
            (mode!=CropDragMode.New||rect.width>=MinExtent&&rect.height>=MinExtent);

        internal static bool ValidateSynthetic()
        {
            bool Eq(float a,float b)=>Mathf.Abs(a-b)<.0001f;
            bool R(Rect a,Rect b)=>Eq(a.x,b.x)&&Eq(a.y,b.y)&&Eq(a.width,b.width)&&Eq(a.height,b.height);
            var frame=new Rect(100,60,400,200);
            var selection=new Rect(.2f,.25f,.5f,.5f);
            var box=ToDisplay(frame,selection);
            if(Hit(frame,selection,box.min)!=(CropDragMode.Left|CropDragMode.Top)||
                Hit(frame,selection,box.max)!=(CropDragMode.Right|CropDragMode.Bottom)||
                Hit(frame,selection,new Vector2(box.xMax,box.yMin))!=(CropDragMode.Right|CropDragMode.Top)||
                Hit(frame,selection,new Vector2(box.xMin,box.yMax))!=(CropDragMode.Left|CropDragMode.Bottom)||
                Hit(frame,selection,new Vector2(box.xMin,box.center.y))!=CropDragMode.Left||
                Hit(frame,selection,new Vector2(box.xMax,box.center.y))!=CropDragMode.Right||
                Hit(frame,selection,new Vector2(box.center.x,box.yMin))!=CropDragMode.Top||
                Hit(frame,selection,new Vector2(box.center.x,box.yMax))!=CropDragMode.Bottom||
                Hit(frame,selection,box.center)!=CropDragMode.Move||Hit(frame,selection,new Vector2(110,70))!=CropDragMode.New||
                Hit(frame,selection,new Vector2(40,20))!=CropDragMode.None)return false;
            var start=new Vector2(.45f,.5f);
            if(!R(Apply(selection,CropDragMode.Move,start,new Vector2(1,0)),new Rect(.5f,0,.5f,.5f)))return false;
            if(!R(Apply(selection,CropDragMode.Left|CropDragMode.Top,new Vector2(.2f,.25f),new Vector2(.1f,.1f)),new Rect(.1f,.1f,.6f,.65f)))return false;
            if(!R(Apply(selection,CropDragMode.Right|CropDragMode.Bottom,new Vector2(.7f,.75f),new Vector2(1,1)),new Rect(.2f,.25f,.8f,.75f)))return false;
            var min=Apply(selection,CropDragMode.Left|CropDragMode.Top,new Vector2(.2f,.25f),new Vector2(1,1));
            if(!Eq(min.width,MinExtent)||!Eq(min.height,MinExtent))return false;
            var newly=Apply(selection,CropDragMode.New,new Vector2(.8f,.7f),new Vector2(.3f,.2f));
            if(!R(newly,new Rect(.3f,.2f,.5f,.5f))||!CanCommit(newly,CropDragMode.New)||
                CanCommit(new Rect(.1f,.1f,.001f,.5f),CropDragMode.New))return false;
            if(Hit(frame,new Rect(0,0,1,1),new Vector2(frame.xMax,frame.yMax))!=(CropDragMode.Right|CropDragMode.Bottom))return false;
            return true;
        }
    }
}
