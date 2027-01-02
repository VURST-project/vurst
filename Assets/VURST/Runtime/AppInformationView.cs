using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>Viewport-preserving settings drawer; notices are read from the distributed local files.</summary>
    internal sealed class AppInformationView
    {
        readonly VisualElement _overlay,_body,_noticeList;
        readonly Button _open,_close;
        readonly Button[] _tabs=new Button[3];
        readonly VisualElement[] _pages=new VisualElement[3];
        readonly Label _mit,_notices;
        readonly ScrollView _noticeScroll;
        readonly SliderInt _inspectorWidth;
        readonly Func<float> _getWidth;
        string _noticeSource="";
        bool _visible;
        int _activePage=1;

        public bool Visible=>_visible;
        public AppInformationView(VisualElement root,VisualElement header,VisualElement body,Func<float> getWidth,Action<float> setWidth)
        {
            _body=body;_getWidth=getWidth;
            _open=new Button(()=>{if(Visible)Close();else Open();}){name="app-info-button",tooltip="設定"};
            _open.AddToClassList("icon-button");_open.AddToClassList("settings-toggle");
            var icon=new Image{image=Resources.Load<Texture2D>("VurstUI/ic_system_settings-slider"),scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};
            icon.AddToClassList("ui-icon");_open.Add(icon);header.Add(_open);

            _overlay=new VisualElement{name="app-info-dialog"};_overlay.AddToClassList("app-info-overlay");
            _overlay.style.display=DisplayStyle.None;
            var box=new VisualElement{name="settings-drawer"};box.AddToClassList("app-info-box");
            var titleRow=new VisualElement();titleRow.AddToClassList("app-info-title-row");
            var title=new Label("設定"){name="app-info-title"};title.AddToClassList("app-info-title");titleRow.Add(title);
            _close=new Button(Close){name="app-info-close",text="×",tooltip="閉じる"};_close.AddToClassList("settings-close");titleRow.Add(_close);box.Add(titleRow);

            var tabBar=new VisualElement();tabBar.AddToClassList("settings-tabs");box.Add(tabBar);
            string[] titles={"一般","About","Third-party NOTICE"};
            string[] names={"settings-general-tab","settings-about-tab","settings-notice-tab"};
            for(int i=0;i<titles.Length;i++){
                int index=i;
                var button=new Button(()=>SelectPage(index)){name=names[i],text=titles[i]};button.AddToClassList("settings-tab");
                _tabs[i]=button;tabBar.Add(button);
                var page=new VisualElement{name="settings-page-"+i};page.AddToClassList("settings-page");_pages[i]=page;box.Add(page);
            }

            var general=_pages[0];
            var generalTitle=new Label("ワークスペース");generalTitle.AddToClassList("settings-section");general.Add(generalTitle);
            _inspectorWidth=new SliderInt("Inspector 幅",300,540){name="settings-inspector-width",showInputField=true};
            _inspectorWidth.RegisterValueChangedCallback(evt=>setWidth(evt.newValue));general.Add(_inspectorWidth);
            var reset=new Button(()=>{setWidth(345);_inspectorWidth.SetValueWithoutNotify(345);}){text="幅をリセット"};
            general.Add(reset);

            var about=_pages[1];
            var identity=new VisualElement();identity.AddToClassList("about-identity");
            identity.Add(new VurstBrandMark());
            var nameVersion=new VisualElement();nameVersion.AddToClassList("about-name-version");
            nameVersion.Add(new Label(Application.productName){name="app-info-product"});
            nameVersion.Add(new Label("v"+Application.version){name="app-info-version"});identity.Add(nameVersion);about.Add(identity);
            about.Add(new Label("プロジェクトライセンス: MIT"){name="app-info-license"});
            var licenseScroll=Scroll("app-info-mit-scroll");_mit=Text("app-info-mit");licenseScroll.Add(_mit);about.Add(licenseScroll);

            var notice=_pages[2];
            var noticeTitle=new Label("Third-party NOTICE");noticeTitle.AddToClassList("settings-section");notice.Add(noticeTitle);
            var noticeListScroll=Scroll("settings-notice-list-scroll");noticeListScroll.AddToClassList("notice-list-scroll");
            _noticeList=new VisualElement();noticeListScroll.Add(_noticeList);notice.Add(noticeListScroll);
            _noticeScroll=Scroll("app-info-scroll");
            _notices=Text("app-info-notices");_noticeScroll.Add(_notices);notice.Add(_noticeScroll);

            _overlay.Add(box);root.Add(_overlay);
            _overlay.RegisterCallback<PointerDownEvent>(evt=>{if(evt.target==_overlay)Close();});
            SelectPage(_activePage);
        }

        static ScrollView Scroll(string name){
            var scroll=new ScrollView(ScrollViewMode.Vertical){name=name};
            scroll.horizontalScrollerVisibility=ScrollerVisibility.Hidden;scroll.verticalScrollerVisibility=ScrollerVisibility.Hidden;scroll.AddToClassList("app-info-scroll");return scroll;
        }
        static Label Text(string name){
            var label=new Label(){name=name};label.AddToClassList("app-info-notices");return label;
        }
        static string ReadNotice(string file)
        {
            try {
                var path=Path.Combine(Path.GetDirectoryName(Application.dataPath),file);
                return File.Exists(path)?File.ReadAllText(path):$"{file} が見つかりません。";
            }catch(IOException){return $"{file} を読み込めません。";}
            catch(UnauthorizedAccessException){return $"{file} を読み込めません。";}
        }
        void AddNoticeRow(string title,string content,string name)
        {
            var button=new Button(){name=name,text=title,tooltip=title};button.AddToClassList("notice-row");
            button.clicked+=()=>{
                foreach(var child in _noticeList.Children())child.RemoveFromClassList("selected");
                button.AddToClassList("selected");_notices.text=content;_noticeScroll.scrollOffset=Vector2.zero;
            };
            _noticeList.Add(button);
        }
        void RefreshNotices()
        {
            _mit.text=ReadNotice("LICENSE.md");
            _noticeSource=ReadNotice("THIRD_PARTY_NOTICES.md");_noticeList.Clear();
            AddNoticeRow("全文",_noticeSource,"settings-notice-full");
            int index=0;
            using(var reader=new StringReader(_noticeSource))
            {
                for(string line=reader.ReadLine();line!=null;line=reader.ReadLine()){
                    if(!line.StartsWith("- ",StringComparison.Ordinal))continue;
                    var entry=line.Substring(2).Trim();
                    int colon=entry.IndexOf(':');
                    var name=colon>0?entry.Substring(0,colon).Trim():entry;
                    if(name.Length>96)name=name.Substring(0,96)+"…";
                    AddNoticeRow(name,entry,"settings-notice-entry-"+index++);
                }
            }
            _notices.text=_noticeSource;_noticeList.ElementAt(0).AddToClassList("selected");
            _noticeScroll.scrollOffset=Vector2.zero;
        }
        void SelectPage(int index)
        {
            _activePage=index;
            for(int i=0;i<_pages.Length;i++){
                _pages[i].style.display=i==index?DisplayStyle.Flex:DisplayStyle.None;
                _tabs[i].EnableInClassList("selected",i==index);
            }
            if(index==0)_inspectorWidth.SetValueWithoutNotify(Mathf.RoundToInt(_getWidth()));
        }
        void Open()
        {
            RefreshNotices();
            _visible=true;_overlay.style.display=DisplayStyle.Flex;_overlay.BringToFront();
            _body.SetEnabled(false);_open.AddToClassList("selected");
            SelectPage(_activePage);_close.Focus();
        }
        public void Close()
        {
            if(!Visible)return;
            _visible=false;_overlay.style.display=DisplayStyle.None;_body.SetEnabled(true);
            _open.RemoveFromClassList("selected");_open.Focus();
        }
    }
}
