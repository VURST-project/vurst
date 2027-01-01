using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    internal sealed class FaceCorrespondenceOverlay:VisualElement
    {
        internal static readonly Color[] MarkerColors={new Color(.27f,.78f,1),new Color(1,.74f,.25f),new Color(.26f,.98f,.65f),new Color(1,.48f,.73f)};
        readonly Label[] _labels=new Label[FaceCorrespondence.Count];
        Vector2[] _points;
        Texture _texture;
        int _drag=-1,_pointer=-1;
        internal System.Action<int,Vector2> Correct;
        internal FaceCorrespondenceOverlay(string name,bool editable)
        {
            this.name=name;
            AddToClassList("camera-crop-overlay");
            pickingMode=editable?PickingMode.Position:PickingMode.Ignore;
            style.display=DisplayStyle.None;
            for(int i=0;i<_labels.Length;i++){
                var label=new Label((i+1).ToString()){pickingMode=PickingMode.Ignore};
                label.style.position=Position.Absolute;label.style.color=MarkerColors[i];label.style.fontSize=11;
                label.style.backgroundColor=new Color(0,0,0,.8f);label.style.paddingLeft=2;label.style.paddingRight=2;
                _labels[i]=label;Add(label);
            }
            generateVisualContent+=Draw;
            RegisterCallback<GeometryChangedEvent>(_=>RefreshMarkers());
            if(!editable)return;
            RegisterCallback<PointerDownEvent>(e=>{
                if(e.button!=0||_points==null||_texture==null)return;
                var rect=ImageRect;float best=14;
                for(int i=0;i<_points.Length;i++){
                    if(!OnImage(_points[i]))continue;
                    float d=Vector2.Distance(e.localPosition,PositionAt(rect,_points[i]));
                    if(d<best){best=d;_drag=i;}
                }
                if(_drag<0)return;
                _pointer=e.pointerId;this.CapturePointer(_pointer);e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e=>{
                if(_drag<0||e.pointerId!=_pointer||!this.HasPointerCapture(_pointer))return;
                var rect=ImageRect;if(rect.width<1||rect.height<1)return;
                var normalized=new Vector2(Mathf.Clamp01((e.localPosition.x-rect.x)/rect.width),Mathf.Clamp01((e.localPosition.y-rect.y)/rect.height));
                Correct?.Invoke(_drag,normalized);e.StopPropagation();
            });
            RegisterCallback<PointerUpEvent>(e=>{if(_drag>=0&&e.pointerId==_pointer){EndDrag();e.StopPropagation();}});
            RegisterCallback<PointerCaptureOutEvent>(_=>{_drag=-1;_pointer=-1;});
            RegisterCallback<PointerCancelEvent>(_=>EndDrag());
        }
        void EndDrag(){int id=_pointer;_drag=_pointer=-1;if(id>=0&&this.HasPointerCapture(id))this.ReleasePointer(id);}
        internal bool HasPoints=>_points!=null;
        Rect ImageRect=>_texture?TrackingPreviewOverlay.FitImage(contentRect.size,_texture.width,_texture.height):default;
        static bool OnImage(Vector2 p)=>p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1;
        static Vector2 PositionAt(Rect r,Vector2 p)=>r.position+Vector2.Scale(p,r.size);
        internal void SetPoints(Texture texture,Vector2[] points)
        {
            if(points==null&&_points==null&&_texture==null)return;
            _texture=texture;_points=points;
            style.display=texture&&points!=null?DisplayStyle.Flex:DisplayStyle.None;
            if(points==null)EndDrag();
            RefreshMarkers();
        }
        void RefreshMarkers()
        {
            Rect rect=ImageRect;
            for(int i=0;i<_labels.Length;i++){
                bool show=_points!=null&&OnImage(_points[i])&&rect.width>1&&rect.height>1;
                _labels[i].style.display=show?DisplayStyle.Flex:DisplayStyle.None;
                if(show){var p=PositionAt(rect,_points[i]);_labels[i].style.left=p.x+6;_labels[i].style.top=p.y-9;}
            }
            MarkDirtyRepaint();
        }
        void Draw(MeshGenerationContext ctx)
        {
            if(_points==null)return;var rect=ImageRect;if(rect.width<1||rect.height<1)return;
            var pen=ctx.painter2D;pen.lineWidth=2;
            for(int i=0;i<_points.Length;i++){
                if(!OnImage(_points[i]))continue;
                var p=PositionAt(rect,_points[i]);pen.strokeColor=MarkerColors[i];
                pen.BeginPath();pen.MoveTo(p+Vector2.left*5);pen.LineTo(p+Vector2.right*5);
                pen.MoveTo(p+Vector2.up*5);pen.LineTo(p+Vector2.down*5);pen.Stroke();
            }
        }
    }
}
