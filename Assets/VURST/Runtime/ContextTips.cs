using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>Local, nonmodal help anchored to the control that owns it.</summary>
    internal sealed class ContextTips : System.IDisposable
    {
        readonly VisualElement _root, _bubble;
        readonly Label _text;
        Button _anchor;
        IVisualElementScheduledItem _pending;
        bool _pinned;
        public bool Visible => _bubble.style.display.value == DisplayStyle.Flex;

        public ContextTips(VisualElement root)
        {
            _root = root;
            _bubble = new VisualElement { name = "context-help-popup", pickingMode = PickingMode.Ignore };
            _bubble.AddToClassList("context-help-popup");
            _text = new Label { pickingMode = PickingMode.Ignore };
            _text.AddToClassList("context-help-text");
            _bubble.Add(_text);
            _bubble.style.display = DisplayStyle.None;
            root.Add(_bubble);
            _bubble.RegisterCallback<GeometryChangedEvent>(_ => Reposition());
            root.RegisterCallback<PointerDownEvent>(OnPointerDown,TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(OnKeyDown);
        }
        void OnPointerDown(PointerDownEvent e)
        {
            if (_anchor != null && e.target is VisualElement target && target != _anchor && !_anchor.Contains(target))
                Hide();
        }
        void OnKeyDown(KeyDownEvent e){if(e.keyCode==KeyCode.Escape)Hide();}
        public void Dispose()
        {
            Hide();
            _root.UnregisterCallback<PointerDownEvent>(OnPointerDown,TrickleDown.TrickleDown);
            _root.UnregisterCallback<KeyDownEvent>(OnKeyDown);
            _bubble.RemoveFromHierarchy();
        }

        public Button Attach(VisualElement parent, VisualElement control, string tip)
        {
            int index = parent.IndexOf(control);
            var row = new VisualElement();
            row.AddToClassList("context-help-row");
            control.RemoveFromHierarchy();
            control.style.flexGrow = 1;
            control.style.minWidth = 0;
            row.Add(control);
            var button = new Button { text = "?", name = "context-help" };
            button.AddToClassList("context-help-icon");
            row.Add(button);
            if (index >= 0) parent.Insert(index,row); else parent.Add(row);
            button.clicked += () => {
                if (_pinned && _anchor == button){Hide();return;}
                Show(button,tip,true);
            };
            button.RegisterCallback<PointerEnterEvent>(_ => {
                if (_pinned && _anchor != button) Hide();
                _pending?.Pause();
                _pending = button.schedule.Execute(() => Show(button,tip,false)).StartingIn(250);
            });
            button.RegisterCallback<PointerLeaveEvent>(_ => {
                _pending?.Pause();_pending = null;
                if (_anchor == button && !_pinned) Hide();
            });
            button.RegisterCallback<FocusInEvent>(_ => Show(button,tip,false));
            button.RegisterCallback<FocusOutEvent>(_ => { if (_anchor == button && !_pinned) Hide(); });
            return button;
        }

        internal void Show(Button button,string tip,bool pinned)
        {
            _pending?.Pause();_pending=null;
            if (_anchor == button && _pinned && !pinned) return;
            _anchor = button;_pinned = pinned;
            _text.text = tip;
            _bubble.style.display = DisplayStyle.Flex;
            _bubble.BringToFront();
            Reposition();
        }

        void Reposition()
        {
            if (_anchor == null || !Visible) return;
            var bounds = _anchor.worldBound;
            var left = _root.WorldToLocal(new Vector2(bounds.xMin,bounds.yMin));
            var right = _root.WorldToLocal(new Vector2(bounds.xMax,bounds.yMax));
            float width = Mathf.Min(260,Mathf.Max(120,_root.contentRect.width-16));
            _bubble.style.width=width;
            float height=_bubble.resolvedStyle.height;
            if (float.IsNaN(height)||height<1) height=76;
            float x=Mathf.Clamp(right.x-width,8,Mathf.Max(8,_root.contentRect.width-width-8));
            float y=right.y+6;
            if(y+height>_root.contentRect.height-8)y=left.y-height-6;
            _bubble.style.left=x;
            _bubble.style.top=Mathf.Clamp(y,8,Mathf.Max(8,_root.contentRect.height-height-8));
        }

        public void Hide()
        {
            _pending?.Pause();_pending=null;
            _pinned=false;_anchor=null;
            _bubble.style.display=DisplayStyle.None;
        }
    }
}
