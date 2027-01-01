using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Vurst.Camera;

namespace Vurst
{
    /// <summary>Displays confirmed native device values; edits never write until Apply.</summary>
    internal sealed class CameraDeviceControlsView
    {
        sealed class Row
        {
            internal CameraControlInfo Info;
            internal IntegerField Value;
            internal Button Auto,Manual,Apply,Header;
            internal VisualElement Body;
            internal Label Readback,Arrow;
            internal CameraControlMode Mode;
            internal bool Dirty,Open;
        }
        readonly VisualElement _container;
        readonly Label _status;
        readonly Dictionary<CameraControlKind,Row> _rows=new();
        readonly HashSet<CameraControlKind> _expanded=new();
        CameraSession _session;
        public CameraDeviceControlsView(VisualElement container)
        {
            _container=container;_status=new Label{name="device-controls-status"};_status.AddToClassList("device-control-status");container.Add(_status);
        }
        static string Label(CameraControlKind kind)=>kind switch
        {
            CameraControlKind.Exposure=>"露出",CameraControlKind.Focus=>"フォーカス",CameraControlKind.Zoom=>"ズーム",
            CameraControlKind.WhiteBalance=>"ホワイトバランス",CameraControlKind.Brightness=>"輝度",CameraControlKind.Contrast=>"コントラスト",
            CameraControlKind.Hue=>"色相",CameraControlKind.Saturation=>"彩度",CameraControlKind.Sharpness=>"鮮鋭度",
            CameraControlKind.Gamma=>"ガンマ",CameraControlKind.Gain=>"ゲイン",CameraControlKind.BacklightCompensation=>"逆光補正",
            CameraControlKind.Pan=>"パン",CameraControlKind.Tilt=>"チルト",CameraControlKind.Roll=>"ロール",CameraControlKind.Iris=>"絞り",_=>kind.ToString()
        };
        void ClearRows()
        {
            while(_container.childCount>1)_container.RemoveAt(_container.childCount-1);
            _rows.Clear();
        }
        public void Refresh(CameraSession session)
        {
            if(!ReferenceEquals(session,_session)){ClearRows();_session=session;}
            bool active=session?.Active??false;
            if(!active){ClearRows();_status.text="カメラ OFF";return;}
            var controls=session.Controls;
            bool same=controls.Count==_rows.Count;
            foreach(var info in controls)if(!_rows.TryGetValue(info.Kind,out var row)||row.Info.Minimum!=info.Minimum||
                row.Info.Maximum!=info.Maximum||row.Info.Step!=info.Step||row.Info.SupportsAuto!=info.SupportsAuto||row.Info.SupportsManual!=info.SupportsManual)same=false;
            if(!same){ClearRows();foreach(var info in controls)Add(info);}
            string state=session.ControlStatus;
            _status.text=controls.Count==0?"取得待ち / 非対応":state switch {
                "Camera control pending"=>"反映待ち",
                "Camera control applied"=>"反映済み",
                "Camera control readback differs"=>"読戻し値が異なります",
                "Camera control rejected or readback unavailable"=>"反映できませんでした",
                _=>"機器値"
            };
            foreach(var info in controls)
            {
                var row=_rows[info.Kind];row.Info=info;
                row.Readback.text=$"{(info.Mode==CameraControlMode.Auto?"自動":"手動")}  {info.Value}";
                if(!row.Dirty){
                    row.Value.SetValueWithoutNotify(info.Value);row.Mode=info.Mode;Sync(row);
                }
            }
        }
        static void Sync(Row row)
        {
            row.Auto.EnableInClassList("selected",row.Mode==CameraControlMode.Auto);
            row.Manual.EnableInClassList("selected",row.Mode==CameraControlMode.Manual);
            row.Auto.SetEnabled(row.Info.SupportsAuto);row.Manual.SetEnabled(row.Info.SupportsManual);
            row.Value.SetEnabled(row.Mode==CameraControlMode.Manual&&row.Info.SupportsManual);
        }
        void Add(CameraControlInfo info)
        {
            var container=new VisualElement();container.AddToClassList("device-control-item");
            var row=new Row{Info=info,Mode=info.Mode,Open=_expanded.Contains(info.Kind)};
            row.Header=new Button{name="device-expand-"+info.Kind};row.Header.AddToClassList("device-control-heading");
            row.Arrow=new Label(row.Open?"−":"+");row.Arrow.AddToClassList("section-arrow");row.Header.Add(row.Arrow);
            var title=new Label(Label(info.Kind));title.AddToClassList("device-control-title");row.Header.Add(title);
            row.Readback=new Label($"{(info.Mode==CameraControlMode.Auto?"自動":"手動")}  {info.Value}");row.Readback.AddToClassList("device-control-readback");row.Header.Add(row.Readback);
            row.Header.clicked+=()=>{
                row.Open=!row.Open;
                if(row.Open)_expanded.Add(info.Kind);else _expanded.Remove(info.Kind);
                row.Arrow.text=row.Open?"−":"+";row.Body.style.display=row.Open?DisplayStyle.Flex:DisplayStyle.None;
            };
            container.Add(row.Header);
            row.Body=new VisualElement();row.Body.AddToClassList("device-control-body");row.Body.style.display=row.Open?DisplayStyle.Flex:DisplayStyle.None;
            var modes=new VisualElement();modes.AddToClassList("device-control-modes");
            row.Auto=new Button(()=>{row.Mode=CameraControlMode.Auto;row.Dirty=true;Sync(row);}){text="自動",name="device-auto-"+info.Kind,
                tooltip=info.SupportsAuto?"カメラ側で自動制御":"この機器では自動制御に非対応"};
            row.Manual=new Button(()=>{row.Mode=CameraControlMode.Manual;row.Dirty=true;Sync(row);}){text="手動",name="device-manual-"+info.Kind,
                tooltip=info.SupportsManual?"手動で値を指定":"この機器では手動制御に非対応"};
            modes.Add(row.Auto);modes.Add(row.Manual);row.Body.Add(modes);
            var line=new VisualElement();line.AddToClassList("device-control-value-row");
            row.Value=new IntegerField{value=info.Value,isDelayed=true,name="device-value-"+info.Kind,
                tooltip=$"範囲 {info.Minimum}〜{info.Maximum} / 刻み {info.Step} / 既定値 {info.DefaultValue}"};
            row.Value.AddToClassList("device-control-value");line.Add(row.Value);
            row.Apply=new Button(){text="適用",name="device-apply-"+info.Kind};row.Apply.AddToClassList("device-control-apply");line.Add(row.Apply);
            row.Body.Add(line);container.Add(row.Body);_container.Add(container);_rows.Add(info.Kind,row);
            row.Value.RegisterValueChangedCallback(_=>row.Dirty=true);
            row.Apply.clicked+=()=>{
                var i=row.Info;int request=System.Math.Clamp(row.Value.value,i.Minimum,i.Maximum);
                if(_session?.TrySetControl(i.Kind,request,row.Mode)==true){row.Dirty=false;_status.text="反映待ち";}
                else _status.text="反映できませんでした";
            };
            Sync(row);
        }
    }
}
