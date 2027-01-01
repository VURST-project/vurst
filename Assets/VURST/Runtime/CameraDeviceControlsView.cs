using System.Collections.Generic;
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
            internal DropdownField Mode;
            internal Button Apply;
            internal bool Dirty;
        }
        readonly VisualElement _container;
        readonly Label _status;
        readonly Dictionary<CameraControlKind,Row> _rows=new();
        CameraSession _session;
        public CameraDeviceControlsView(VisualElement container)
        {
            _container=container;_status=new Label{name="device-controls-status"};container.Add(_status);
            container.style.display=DisplayStyle.None;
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
            while(_container.childCount>2)_container.RemoveAt(_container.childCount-1);
            _rows.Clear();
        }
        public void Refresh(CameraSession session)
        {
            if(!ReferenceEquals(session,_session)){ClearRows();_session=session;}
            bool active=session?.Active??false;
            _container.style.display=active?DisplayStyle.Flex:DisplayStyle.None;
            if(!active){ClearRows();return;}
            var controls=session.Controls;
            bool same=controls.Count==_rows.Count;
            foreach(var info in controls)if(!_rows.TryGetValue(info.Kind,out var row)||row.Info.Minimum!=info.Minimum||
                row.Info.Maximum!=info.Maximum||row.Info.Step!=info.Step||row.Info.SupportsAuto!=info.SupportsAuto||row.Info.SupportsManual!=info.SupportsManual)same=false;
            if(!same){
                ClearRows();
                foreach(var info in controls)Add(info);
            }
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
                if(!row.Dirty){
                    row.Value.SetValueWithoutNotify(info.Value);
                    row.Mode.SetValueWithoutNotify(info.Mode==CameraControlMode.Auto?"自動":"手動");
                    row.Value.SetEnabled(info.Mode==CameraControlMode.Manual&&info.SupportsManual);
                }
            }
        }
        void Add(CameraControlInfo info)
        {
            var container=new VisualElement();
            var heading=new Label(Label(info.Kind));container.Add(heading);
            var options=new List<string>();if(info.SupportsAuto)options.Add("自動");if(info.SupportsManual)options.Add("手動");
            var mode=new DropdownField(options,options.IndexOf(info.Mode==CameraControlMode.Auto?"自動":"手動"));
            mode.name="device-mode-"+info.Kind;container.Add(mode);
            var line=new VisualElement();line.AddToClassList("row");
            var value=new IntegerField{value=info.Value,isDelayed=true,name="device-value-"+info.Kind,
                tooltip=$"範囲 {info.Minimum}〜{info.Maximum} / 刻み {info.Step} / 既定値 {info.DefaultValue}"};
            value.style.flexGrow=1;line.Add(value);
            var apply=new Button(){text="適用",name="device-apply-"+info.Kind};line.Add(apply);
            container.Add(line);_container.Add(container);
            var row=new Row{Info=info,Value=value,Mode=mode,Apply=apply};
            _rows.Add(info.Kind,row);
            value.SetEnabled(info.Mode==CameraControlMode.Manual&&info.SupportsManual);
            mode.RegisterValueChangedCallback(e=>{row.Dirty=true;value.SetEnabled(e.newValue=="手動");});
            value.RegisterValueChangedCallback(_=>row.Dirty=true);
            apply.clicked+=()=>{
                var i=row.Info;var m=mode.value=="自動"?CameraControlMode.Auto:CameraControlMode.Manual;
                int request=System.Math.Clamp(value.value,i.Minimum,i.Maximum);
                if(_session?.TrySetControl(i.Kind,request,m)==true){row.Dirty=false;_status.text="反映待ち";}
                else _status.text="反映できませんでした";
            };
        }
    }
}
