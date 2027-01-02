using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>Compact version and license disclosure; all notices are local files.</summary>
    internal sealed class AppInformationView
    {
        readonly VisualElement _root,_overlay,_footer;
        readonly Button _open,_close;
        readonly Label _notices;
        public bool Visible=>_overlay.style.display.value==DisplayStyle.Flex;
        public AppInformationView(VisualElement root,VisualElement footer)
        {
            _root=root;_footer=footer;
            _open=new Button(Open){name="app-info-button",text=$"v{Application.version} · MIT",tooltip="バージョン・ライセンス"};
            _open.AddToClassList("app-info-button");footer.Add(_open);
            _overlay=new VisualElement{name="app-info-dialog"};_overlay.AddToClassList("app-info-overlay");
            _overlay.style.display=DisplayStyle.None;
            var box=new VisualElement();box.AddToClassList("app-info-box");
            var titleRow=new VisualElement();titleRow.AddToClassList("app-info-title-row");
            var title=new Label($"{Application.productName}  v{Application.version}"){name="app-info-title"};
            title.AddToClassList("app-info-title");titleRow.Add(title);
            _close=new Button(Close){name="app-info-close",text="閉じる"};titleRow.Add(_close);box.Add(titleRow);
            box.Add(new Label("MIT License / Third-party notices"){name="app-info-license"});
            var scroll=new ScrollView(ScrollViewMode.Vertical){name="app-info-scroll"};
            scroll.horizontalScrollerVisibility=ScrollerVisibility.Hidden;scroll.AddToClassList("app-info-scroll");
            _notices=new Label(){name="app-info-notices",pickingMode=PickingMode.Ignore};_notices.AddToClassList("app-info-notices");
            scroll.Add(_notices);box.Add(scroll);_overlay.Add(box);root.Add(_overlay);
            _overlay.RegisterCallback<PointerDownEvent>(evt=>{if(evt.target==_overlay)Close();});
        }
        static string ReadNotice(string file)
        {
            try {
                var path=Path.Combine(Path.GetDirectoryName(Application.dataPath),file);
                return File.Exists(path)?File.ReadAllText(path):$"{file} が見つかりません。";
            }catch(IOException){return $"{file} を読み込めません。";}
            catch(UnauthorizedAccessException){return $"{file} を読み込めません。";}
        }
        void Open()
        {
            _notices.text=ReadNotice("LICENSE.md")+"\n\n"+ReadNotice("THIRD_PARTY_NOTICES.md");
            _overlay.style.display=DisplayStyle.Flex;_overlay.BringToFront();
            foreach(var child in _root.Children())if(child!=_overlay)child.SetEnabled(false);
            _close.Focus();
        }
        public void Close()
        {
            if(!Visible)return;
            _overlay.style.display=DisplayStyle.None;
            foreach(var child in _root.Children())if(child!=_overlay)child.SetEnabled(true);
            if(_footer.panel!=null)_open.Focus();
        }
    }
}
