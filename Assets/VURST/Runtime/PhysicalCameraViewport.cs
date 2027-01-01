using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Vurst
{
    /// <summary>
    /// Local authoring view for the physical webcam placement. The viewer camera and render target
    /// are independent of the virtual scene camera and Spout. The webcam proxy, frustum and gizmo
    /// are drawn by UI Toolkit, never inserted into the streamed scene.
    /// </summary>
    public sealed class PhysicalCameraViewport : IDisposable
    {
        readonly AvatarSession _avatar;
        readonly CameraCalibration _calibration;
        readonly Func<float> _sideOffsetCm;
        readonly Action<Vector3,Vector3> _applyPlacement;
        readonly Action _beginEdit,_endEdit;
        Vector3 _viewPan;
        readonly UnityEngine.Camera _viewCamera;
        readonly RenderTexture _viewTexture;
        readonly UnityEngine.Camera _comparisonCamera;
        readonly RenderTexture _comparisonTexture;
        readonly UniversalRenderPipeline.SingleCameraRequest _comparisonRequest;
        float _inputAspect;
        readonly UniversalRenderPipeline.SingleCameraRequest _request;
        readonly VisualElement _overlay;
        readonly SceneOrientationGizmo _orientation;
        bool _viewOrthographic;
        readonly Button[] _modeButtons=new Button[3];
        int _mode, _pointer=-1, _dragMode, _axis=-1;
        readonly SceneFlythrough _flight=new();
        internal bool Flying=>_flight.Active;
        internal void HandleFlightKey(KeyCode key,bool down)=>_flight.HandleKey(key,down);
        internal Vector3 ViewPosition=>_viewCamera.transform.position;
        internal Quaternion ViewRotation=>_viewCamera.transform.rotation;
        Vector2 _lastPointer, _rotationTangent;
        float _rotationDegreesPerPixel;
        bool _active, _disposed;
        float _viewYaw=135, _viewPitch=19, _viewDistance=2.55f;
        double _nextRender;
        UnityEngine.Object _eyeAvatar;
        Vector3 _eyeLocal=new Vector3(0,1.53f,0);
        static readonly Vector3[] Axes={Vector3.right,Vector3.up,Vector3.forward};
        static readonly Color[] AxisColors={new Color(.95f,.36f,.31f),new Color(.32f,.85f,.49f),new Color(.35f,.65f,1f)};
        static readonly Color CameraColor=new Color(.96f,.76f,.32f);
        static readonly Color FrustumColor=new Color(.45f,.69f,1f,.73f);
        const float AxisLength=.24f;
        public VisualElement Element { get; }
        public RenderTexture LocalTexture => _viewTexture;
        public RenderTexture ComparisonTexture => _comparisonTexture;
        internal UnityEngine.Camera ComparisonCamera => _comparisonCamera;

        public PhysicalCameraViewport(StudioCamera studio, AvatarSession avatar, CameraCalibration calibration,
            Func<float> sideOffsetCm, Action<Vector3,Vector3> applyPlacement,Action beginEdit,Action endEdit)
        {
            if(!studio||!studio.Camera)throw new ArgumentException("Studio camera required.",nameof(studio));
            _avatar=avatar;
            _calibration=calibration??throw new ArgumentNullException(nameof(calibration));
            _sideOffsetCm=sideOffsetCm??throw new ArgumentNullException(nameof(sideOffsetCm));
            _applyPlacement=applyPlacement??throw new ArgumentNullException(nameof(applyPlacement));
            _beginEdit=beginEdit;_endEdit=endEdit;

            // No proxy GameObjects, no layer modifications, no display/stream target changes.
            _viewTexture=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32) {
                name="VURST local calibration", filterMode=FilterMode.Bilinear, useMipMap=false
            };
            var cameraObject=new GameObject("VURST local physical camera authoring view");
            _viewCamera=cameraObject.AddComponent<UnityEngine.Camera>();
            _viewCamera.enabled=false;
            _viewCamera.CopyFrom(studio.Camera);
            _viewCamera.enabled=false;
            _viewCamera.targetTexture=_viewTexture;
            _viewCamera.rect=new Rect(0,0,1,1);
            _viewCamera.aspect=960f/540f;
            _viewCamera.orthographic=false;
            _viewCamera.fieldOfView=42;
            _viewCamera.nearClipPlane=.03f;
            _viewCamera.farClipPlane=80;
            _viewCamera.clearFlags=CameraClearFlags.SolidColor;
            _viewCamera.backgroundColor=new Color(.07f,.085f,.105f,1);
            _request=new UniversalRenderPipeline.SingleCameraRequest {destination=_viewTexture};

            // This second local view looks through the configured physical camera, not the orbit viewer.
            _comparisonTexture=new RenderTexture(640,360,24,RenderTextureFormat.ARGB32) {
                name="VURST local physical camera comparison",filterMode=FilterMode.Bilinear,useMipMap=false
            };
            _comparisonCamera=new GameObject("VURST physical camera comparison").AddComponent<UnityEngine.Camera>();
            _comparisonCamera.CopyFrom(_viewCamera);
            _comparisonCamera.enabled=false;
            _comparisonCamera.targetTexture=_comparisonTexture;
            _comparisonRequest=new UniversalRenderPipeline.SingleCameraRequest {destination=_comparisonTexture};

            Element=new VisualElement { name="physical-camera-viewport" };
            Element.focusable=true;
            Element.style.flexGrow=1;Element.style.flexBasis=0;Element.style.flexShrink=1;
            Element.style.minHeight=0;
            Element.style.minWidth=0;
            Element.style.position=Position.Relative;
            Element.style.backgroundColor=new Color(.07f,.085f,.105f,1);
            Element.style.overflow=Overflow.Hidden;
            Element.style.display=DisplayStyle.None;
            var image=new Image { image=_viewTexture, scaleMode=ScaleMode.ScaleToFit, pickingMode=PickingMode.Ignore };
            image.style.flexGrow=1;image.style.flexBasis=0;
            image.style.minHeight=0;image.style.minWidth=0;
            Element.Add(image);
            _overlay=new VisualElement { pickingMode=PickingMode.Ignore };
            _overlay.style.position=Position.Absolute;
            _overlay.style.left=0;_overlay.style.right=0;_overlay.style.top=0;_overlay.style.bottom=0;
            _overlay.generateVisualContent+=DrawOverlay;
            Element.Add(_overlay);

            var tools=SceneNavigationButton.Toolbar(Element);
            // Keep the physical-camera transform tools distinct from navigation commands.
            for(int i=0;i<3;i++)
            {
                int index=i;
                var button=i==2?SceneNavigationButton.Create(SceneNavigationButton.Tool.Hand,"手のひら：視点の平行移動","Q",()=>SetMode(index)):
                    i==0?SceneNavigationButton.Create(SceneNavigationButton.Tool.Move,"物理カメラの配置移動","W",()=>SetMode(index)):
                    SceneNavigationButton.Create(SceneNavigationButton.Tool.Rotate,"物理カメラの配置回転","E",()=>SetMode(index));
                button.name=i==2?"calibration-hand":i==0?"calibration-move":"calibration-rotate";
                button.AddToClassList("physical-gizmo-mode");_modeButtons[i]=button;
            }
            tools.Add(_modeButtons[2]);tools.Add(_modeButtons[0]);tools.Add(_modeButtons[1]);
            SceneNavigationButton.Separator(tools);
            var frame=SceneNavigationButton.Create(SceneNavigationButton.Tool.Frame,"物理カメラの配置にフォーカス","F",FramePlacement);frame.name="calibration-frame";tools.Add(frame);
            var reset=SceneNavigationButton.Create(SceneNavigationButton.Tool.Reset,"校正ビューの視点をリセット",null,ResetView);reset.name="calibration-reset";tools.Add(reset);
            Element.Add(tools);
            var hint=new Label("物理カメラ   /   ローカル");
            hint.pickingMode=PickingMode.Ignore;
            hint.AddToClassList("local-tag");
            Element.Add(hint);
            _orientation=new SceneOrientationGizmo(()=>_viewCamera.transform.rotation,
                angles=>{_viewPitch=angles.x;_viewYaw=angles.y;Refresh();},
                ()=>_viewOrthographic,()=>{_viewOrthographic=!_viewOrthographic;Refresh();});
            Element.Add(_orientation);
            SetMode(0);
            BindPointerEvents();
            Element.RegisterCallback<GeometryChangedEvent>(_=>Refresh());
        }

        void SetMode(int mode)
        {
            _mode=mode;
            for(int i=0;i<_modeButtons.Length;i++)
            {
                _modeButtons[i].EnableInClassList("selected",i==mode);

            }
        }

        /// <summary>Enabling this viewer never enables the physical webcam.</summary>
        public void SetActive(bool active)
        {
            if(_disposed)return;
            _active=active;
            Element.style.display=active?DisplayStyle.Flex:DisplayStyle.None;
            if(active)
            {
                if(!_viewTexture.IsCreated())_viewTexture.Create();
                Refresh();
            }
            else CancelNavigation();
        }

        public void ResetView()
        {
            _viewYaw=135;_viewPitch=19;_viewDistance=2.55f;_viewPan=Vector3.zero;_viewOrthographic=false;
            Refresh();
        }

        Vector3 EyeAnchor()
        {
            // Cache the eye anchor for the loaded avatar. It represents the seated person's
            // neutral eye location, not a point that rotates with the tracked head.
            var model=_avatar?_avatar.Avatar:null;
            if(_eyeAvatar!=(UnityEngine.Object)model)
            {
                _eyeAvatar=model;
                _eyeLocal=new Vector3(0,1.53f,0);
                if(model)
                {
                    bool hasLeft=model.TryGetBoneTransform(HumanBodyBones.LeftEye,out var left);
                    bool hasRight=model.TryGetBoneTransform(HumanBodyBones.RightEye,out var right);
                    if(hasLeft&&left&&hasRight&&right)
                        _eyeLocal=_avatar.transform.InverseTransformPoint((left.position+right.position)*.5f);
                    else if(model.TryGetBoneTransform(HumanBodyBones.Head,out var head)&&head)
                        _eyeLocal=_avatar.transform.InverseTransformPoint(head.position+Vector3.up*.08f);
                }
            }
            return _avatar?_avatar.transform.TransformPoint(_eyeLocal):_eyeLocal;
        }

        Vector3 PlacementCm()=>new Vector3(_sideOffsetCm(),_calibration.HeightOffsetCm,_calibration.DistanceCm);
        Vector3 Angles()=>new Vector3(_calibration.Pitch,_calibration.Yaw,_calibration.Roll);
        static Vector3 WorldPosition(Vector3 eye,Vector3 placementCm)=>eye+placementCm*.01f;
        // Camera neutral points toward the avatar (-Z); mounting correction matches CameraCalibration.
        Quaternion CameraRotation()=>Quaternion.Euler(Angles())*Quaternion.Euler(0,180,0);

        void UpdateView()
        {
            var eye=EyeAnchor();
            var pivot=eye+new Vector3(0,-.14f,.3f)+_viewPan;
            var rotation=Quaternion.Euler(_viewPitch,_viewYaw,0);
            _viewCamera.transform.SetPositionAndRotation(pivot+rotation*Vector3.back*_viewDistance,rotation);
            _viewCamera.orthographic=_viewOrthographic;
            _viewCamera.orthographicSize=_viewDistance*Mathf.Tan(_viewCamera.fieldOfView*.5f*Mathf.Deg2Rad);
        }

        public void SetInputAspect(float aspect)
        {
            _inputAspect=float.IsFinite(aspect)&&aspect>0?Mathf.Clamp(aspect,.1f,10f):0;
        }

        internal bool HandleShortcut(KeyCode key)
        {
            if(key==KeyCode.W)SetMode(0);
            else if(key==KeyCode.E)SetMode(1);
            else if(key==KeyCode.Q)SetMode(2);
            else if(key==KeyCode.F)FramePlacement();
            else return false;
            return true;
        }

        void FramePlacement()
        {
            var eye=EyeAnchor();
            var bounds=new Bounds(eye,Vector3.one*.3f);
            bounds.Encapsulate(WorldPosition(eye,PlacementCm()));
            _viewPan=bounds.center-(eye+new Vector3(0,-.14f,.3f));
            _viewDistance=Mathf.Clamp(SceneFlythrough.FrameDistance(bounds.extents.magnitude,42,960f/540f),.45f,10f);
            Refresh();
        }
        internal void CancelNavigation()
        {
            int id=_pointer;bool editing=id>=0&&_dragMode<2;
            _pointer=-1;_axis=-1;_flight.Stop();
            if(id>=0&&Element.HasPointerCapture(id))Element.ReleasePointer(id);
            if(editing)_endEdit?.Invoke();
            if(id>=0)Refresh();
        }
        internal void TickNavigation(float dt)
        {
            if(!_active||_disposed)return;
            if(_flight.Active&&!SceneFlythrough.RightHeld)CancelNavigation();
            var movement=_flight.Tick(_viewCamera.transform.rotation,dt);
            if(movement.sqrMagnitude>0){_viewPan+=movement;Refresh();}
        }
        void Look(Vector2 delta)
        {
            var old=Quaternion.Euler(_viewPitch,_viewYaw,0);
            SceneFlythrough.Look(ref _viewYaw,ref _viewPitch,delta);
            var next=Quaternion.Euler(_viewPitch,_viewYaw,0);
            // Keep the authoring camera in place while changing its forward direction.
            _viewPan+=(next*Vector3.forward-old*Vector3.forward)*_viewDistance;
        }
        // Fit translation to two eye rays while keeping chosen rotation and FOV.
        // This estimates framing at avatar scale, not physical camera distance.
        internal static bool TryFitEyeRays(Vector3 eyeA,Vector3 eyeB,Vector2 imageA,Vector2 imageB,Quaternion rotation,
            float hfov,float vfov,out Vector3 camera)
        {
            camera=default;
            if(!float.IsFinite(hfov)||!float.IsFinite(vfov)||hfov<1||hfov>179||vfov<1||vfov>179||
                !float.IsFinite(imageA.x)||!float.IsFinite(imageA.y)||!float.IsFinite(imageB.x)||!float.IsFinite(imageB.y)||
                imageA.x<0||imageA.x>1||imageA.y<0||imageA.y>1||imageB.x<0||imageB.x>1||imageB.y<0||imageB.y>1||
                Vector2.Distance(imageA,imageB)<.015f)return false;
            var inv=Quaternion.Inverse(rotation);
            if((inv*(eyeB-eyeA)).x<0){var v=eyeA;eyeA=eyeB;eyeB=v;}
            if(imageA.x>imageB.x){var v=imageA;imageA=imageB;imageB=v;}
            float hx=Mathf.Tan(hfov*.5f*Mathf.Deg2Rad),hy=Mathf.Tan(vfov*.5f*Mathf.Deg2Rad);
            Vector3 Ray(Vector2 point)=>new Vector3((2*point.x-1)*hx,(1-2*point.y)*hy,1);
            Vector3 a=Ray(imageA),b=Ray(imageB),d=inv*(eyeB-eyeA);
            float aa=Vector3.Dot(a,a),bb=Vector3.Dot(b,b),ab=Vector3.Dot(a,b),
                ad=Vector3.Dot(a,d),bd=Vector3.Dot(b,d),det=aa*bb-ab*ab;
            if(det<1e-6f||d.magnitude<.01f)return false;
            float za=(-ad*bb+ab*bd)/det,zb=(aa*bd-ab*ad)/det;
            if(!float.IsFinite(za)||!float.IsFinite(zb)||za<.05f||zb<.05f||
                (b*zb-a*za-d).magnitude>d.magnitude*.6f)return false;
            camera=(eyeA-rotation*(a*za)+eyeB-rotation*(b*zb))*.5f;
            return float.IsFinite(camera.x)&&float.IsFinite(camera.y)&&float.IsFinite(camera.z);
        }

        internal bool TryEstimatePlacement(SensingSample sample,Rect crop,out Vector3 placement)
        {
            placement=default;
            var model=_avatar?_avatar.Avatar:null;
            if(!model||sample==null||!sample.Frame.HasFace||sample.Frame.FaceLandmarks.Count<=362||
                !model.TryGetBoneTransform(HumanBodyBones.LeftEye,out var left)||!left||
                !model.TryGetBoneTransform(HumanBodyBones.RightEye,out var right)||!right)return false;
            var points=sample.Frame.FaceLandmarks;
            Vector2 Eye(int a,int b)=>new Vector2(crop.x+crop.width*(points[a].X+points[b].X)*.5f,
                crop.y+crop.height*(points[a].Y+points[b].Y)*.5f);
            if(!TryFitEyeRays(left.position,right.position,Eye(33,133),Eye(362,263),CameraRotation(),
                _calibration.HorizontalFov,_calibration.VerticalFov,out var world))return false;
            placement=(world-EyeAnchor())*100f;
            return placement.x>=-150&&placement.x<=150&&placement.y>=-100&&placement.y<=100&&placement.z>=10&&placement.z<=300;
        }

        void UpdateComparison()
        {
            var eye=EyeAnchor();
            _comparisonCamera.transform.SetPositionAndRotation(WorldPosition(eye,PlacementCm()),CameraRotation());
            float horizontal=Mathf.Tan(_calibration.HorizontalFov*.5f*Mathf.Deg2Rad);
            float vertical=Mathf.Tan(_calibration.VerticalFov*.5f*Mathf.Deg2Rad);
            float aspect=_inputAspect>0?_inputAspect:Mathf.Clamp(horizontal/vertical,.1f,10f);
            int width=aspect>=1?640:Mathf.Max(1,Mathf.RoundToInt(640*aspect));
            int height=aspect>=1?Mathf.Max(1,Mathf.RoundToInt(640/aspect)):640;
            if(_comparisonTexture.width!=width||_comparisonTexture.height!=height)
            {
                if(RenderTexture.active==_comparisonTexture)RenderTexture.active=null;
                _comparisonTexture.Release();_comparisonTexture.width=width;_comparisonTexture.height=height;
            }
            if(!_comparisonTexture.IsCreated())_comparisonTexture.Create();
            _comparisonCamera.aspect=(float)width/height;
            _comparisonCamera.fieldOfView=_calibration.VerticalFov;
            // Both calibrated angular extents must be respected, even for non-square pixels
            // or manually entered FOVs that do not match the capture aspect exactly.
            float n=_comparisonCamera.nearClipPlane;
            _comparisonCamera.projectionMatrix=Matrix4x4.Frustum(-horizontal*n,horizontal*n,-vertical*n,vertical*n,n,_comparisonCamera.farClipPlane);
        }

        public void Refresh()
        {
            if(!_active||_disposed)return;
            UpdateView();
            _overlay.MarkDirtyRepaint();_orientation?.Refresh();
        }

        /// <summary>Call while the studio updates; renders only the active authoring view at up to 20 FPS.</summary>
        public void Tick()
        {
            if(_disposed||!_active||Time.realtimeSinceStartupAsDouble<_nextRender)return;
            _nextRender=Time.realtimeSinceStartupAsDouble+.05;
            UpdateView();
            if(RenderPipeline.SupportsRenderRequest(_viewCamera,_request))
                RenderPipeline.SubmitRenderRequest(_viewCamera,_request);
            UpdateComparison();
            if(RenderPipeline.SupportsRenderRequest(_comparisonCamera,_comparisonRequest))
                RenderPipeline.SubmitRenderRequest(_comparisonCamera,_comparisonRequest);
            _overlay.MarkDirtyRepaint();
        }

        Rect RenderedRect()
        {
            var r=_overlay.contentRect;
            float width=Mathf.Min(r.width,r.height*(960f/540f));
            float height=width*540f/960f;
            return new Rect((r.width-width)*.5f,(r.height-height)*.5f,width,height);
        }

        bool Project(Vector3 point,Rect rect,out Vector2 p)
        {
            var viewport=_viewCamera.WorldToViewportPoint(point);
            p=new Vector2(rect.x+viewport.x*rect.width,rect.y+(1-viewport.y)*rect.height);
            return viewport.z>_viewCamera.nearClipPlane&&float.IsFinite(p.x)&&float.IsFinite(p.y);
        }

        void DrawOverlay(MeshGenerationContext ctx)
        {
            if(!_active||_disposed)return;
            Rect rect=RenderedRect();
            if(rect.width<1||rect.height<1)return;
            var painter=ctx.painter2D;
            void Line(Vector3 a,Vector3 b,Color color,float width)
            {
                if(!Project(a,rect,out var pa)||!Project(b,rect,out var pb))return;
                // Clamp extreme projection coordinates to finite practical limits before Painter2D.
                if(Mathf.Abs(pa.x)>100000||Mathf.Abs(pa.y)>100000||Mathf.Abs(pb.x)>100000||Mathf.Abs(pb.y)>100000)return;
                painter.strokeColor=color;painter.lineWidth=width;
                painter.BeginPath();painter.MoveTo(pa);painter.LineTo(pb);painter.Stroke();
            }

            Vector3 eye=EyeAnchor(),camera=WorldPosition(eye,PlacementCm());
            Quaternion rotation=CameraRotation();
            Vector3 forward=rotation*Vector3.forward,right=rotation*Vector3.right,up=rotation*Vector3.up;
            // Eye cross and reference floor (not capture content).
            var reference=new Color(.62f,.69f,.78f,.6f);
            Line(eye-Vector3.right*.07f,eye+Vector3.right*.07f,reference,1.5f);
            Line(eye-Vector3.up*.07f,eye+Vector3.up*.07f,reference,1.5f);
            Line(eye-Vector3.forward*.07f,eye+Vector3.forward*.07f,reference,1.5f);
            if(!_avatar||!_avatar.Avatar)
            {
                // Simple neutral head / shoulder reference when no model is loaded.
                for(int i=0;i<24;i++)
                {
                    float a=i*2*Mathf.PI/24,b=(i+1)*2*Mathf.PI/24;
                    Line(eye+new Vector3(Mathf.Cos(a)*.085f,Mathf.Sin(a)*.12f-.025f,0),
                        eye+new Vector3(Mathf.Cos(b)*.085f,Mathf.Sin(b)*.12f-.025f,0),reference,1.5f);
                }
                Line(eye+new Vector3(0,-.145f,0),eye+new Vector3(0,-.42f,0),reference,1.5f);
                Line(eye+new Vector3(-.22f,-.28f,0),eye+new Vector3(.22f,-.28f,0),reference,1.5f);
            }
            Line(camera,eye,new Color(.72f,.77f,.83f,.45f),1);

            // Physical camera body is drawn in its own local basis.
            var body=new Vector3[8];
            for(int i=0;i<8;i++)
            {
                body[i]=camera+right*((i&1)==0?-.075f:.075f)+up*((i&2)==0?-.045f:.045f)+forward*((i&4)==0?-.045f:.01f);
                for(int bit=1;bit<=4;bit*=2)
                    if((i&bit)!=0)Line(body[i],body[i^bit],CameraColor,2);
            }

            float depth=Mathf.Clamp(Vector3.Distance(camera,eye),.15f,3.2f);
            float hw=Mathf.Tan(.5f*_calibration.HorizontalFov*Mathf.Deg2Rad)*depth;
            float hh=Mathf.Tan(.5f*_calibration.VerticalFov*Mathf.Deg2Rad)*depth;
            Vector3 center=camera+forward*depth;
            var corners=new[]{center-right*hw-up*hh,center+right*hw-up*hh,center+right*hw+up*hh,center-right*hw+up*hh};
            for(int i=0;i<4;i++)
            {
                Line(camera,corners[i],FrustumColor,1.4f);
                Line(corners[i],corners[(i+1)%4],FrustumColor,1.5f);
            }
            Line(camera,center,new Color(.95f,.76f,.32f,.85f),1.5f);

            if(_mode==0)
            {
                for(int i=0;i<3;i++)Line(camera,camera+Axes[i]*AxisLength,AxisColors[i],_axis==i?4:2.6f);
            }
            else if(_mode==1)
            {
                // Three rings describe the physical camera's world-space rotation axes.
                for(int axis=0;axis<3;axis++)
                    for(int i=0;i<32;i++)
                    {
                        float a=i*2*Mathf.PI/32,b=(i+1)*2*Mathf.PI/32;
                        var aa=Axes[(axis+1)%3];var bb=Axes[(axis+2)%3];
                        Line(camera+(aa*Mathf.Cos(a)+bb*Mathf.Sin(a))*.12f,
                            camera+(aa*Mathf.Cos(b)+bb*Mathf.Sin(b))*.12f,AxisColors[axis],_axis==axis?2.6f:1.25f);
                    }
            }
        }

        static float DistanceToSegment(Vector2 pos,Vector2 a,Vector2 b)
        {
            Vector2 ab=b-a;
            float d=ab.sqrMagnitude;
            if(d<1)return Vector2.Distance(pos,a);
            return Vector2.Distance(pos,a+ab*Mathf.Clamp01(Vector2.Dot(pos-a,ab)/d));
        }

        int HitAxis(Vector2 pixel)
        {
            var camera=WorldPosition(EyeAnchor(),PlacementCm());
            var rect=RenderedRect();
            if(!Project(camera,rect,out var center)||Vector2.Distance(center,pixel)<12)return -1;
            int closest=-1;float distance=14;
            for(int i=0;i<3;i++)
            {
                if(!Project(camera+Axes[i]*AxisLength,rect,out var end)||Vector2.Distance(center,end)<10)continue;
                float d=DistanceToSegment(pixel,center,end);
                if(d<distance){distance=d;closest=i;}
            }
            return closest;
        }

        int HitRotationRing(Vector2 pixel)
        {
            var camera=WorldPosition(EyeAnchor(),PlacementCm());
            var rect=RenderedRect();
            int closest=-1;float distance=12;
            for(int axis=0;axis<3;axis++)
                for(int i=0;i<32;i++)
                {
                    float a=i*2*Mathf.PI/32,b=(i+1)*2*Mathf.PI/32;
                    var aa=Axes[(axis+1)%3];var bb=Axes[(axis+2)%3];
                    if(!Project(camera+(aa*Mathf.Cos(a)+bb*Mathf.Sin(a))*.12f,rect,out var start)||
                        !Project(camera+(aa*Mathf.Cos(b)+bb*Mathf.Sin(b))*.12f,rect,out var end))continue;
                    var tangent=end-start;
                    if(tangent.sqrMagnitude<4)continue;
                    float d=DistanceToSegment(pixel,start,end);
                    if(d<distance)
                    {
                        distance=d;closest=axis;_rotationTangent=tangent.normalized;
                        _rotationDegreesPerPixel=11.25f/tangent.magnitude;
                    }
                }
            return closest;
        }

        Vector2 PointerLocal(Vector3 panelPosition)=>_overlay.WorldToLocal(new Vector2(panelPosition.x,panelPosition.y));

        Vector3 MoveDelta(Vector2 pixels)
        {
            var point=WorldPosition(EyeAnchor(),PlacementCm());
            var rect=RenderedRect();
            if(_axis>=0&&Project(point,rect,out var a)&&Project(point+Axes[_axis]*AxisLength,rect,out var b))
            {
                var line=b-a;
                if(line.sqrMagnitude>100)
                    return Axes[_axis]*Vector2.Dot(pixels,line)/line.sqrMagnitude*(AxisLength*100f);
            }
            float depth=Mathf.Max(.15f,_viewCamera.WorldToViewportPoint(point).z);
            float mPerPixel=2*(_viewOrthographic?_viewCamera.orthographicSize:Mathf.Tan(_viewCamera.fieldOfView*.5f*Mathf.Deg2Rad)*depth)/Mathf.Max(1,rect.height);
            var basis=_viewCamera.transform.rotation;
            return basis*new Vector3(pixels.x,-pixels.y,0)*mPerPixel*100f;
        }

        void BindPointerEvents()
        {
            Element.RegisterCallback<PointerDownEvent>(e=>{
                if(e.target!=Element||_pointer>=0||(e.button!=0&&e.button!=1&&e.button!=2))return;
                _dragMode=e.button==2?3:e.altKey&&e.button==1?4:e.altKey?2:e.button==1?(_viewOrthographic?2:5):_mode==2?3:_mode;
                _lastPointer=PointerLocal(e.position);
                _axis=_dragMode==0?HitAxis(_lastPointer):_dragMode==1?HitRotationRing(_lastPointer):-1;
                if(_dragMode<2&&_axis<0)
                {
                    // A blank click must not move/rotate the calibrated camera.
                    if(_dragMode!=0||!Project(WorldPosition(EyeAnchor(),PlacementCm()),RenderedRect(),out var center)||
                        Vector2.Distance(center,_lastPointer)>12)return;
                }
                Element.Focus();
                _pointer=e.pointerId;
                if(_dragMode<2)_beginEdit?.Invoke();
                if(e.button==1&&!e.altKey)_flight.Start();
                Element.CapturePointer(_pointer);
                e.StopPropagation();Refresh();
            });
            Element.RegisterCallback<PointerMoveEvent>(e=>{
                if(e.pointerId!=_pointer||!Element.HasPointerCapture(_pointer))return;
                Vector2 next=PointerLocal(e.position),d=next-_lastPointer;_lastPointer=next;
                if(_dragMode==0)
                    _applyPlacement(PlacementCm()+MoveDelta(d),Angles());
                else if(_dragMode==1)
                {
                    var angles=Angles();
                    if(e.shiftKey)angles.z+=d.x*.5f;
                    else if(_axis>=0)angles[_axis]+=Mathf.Clamp(Vector2.Dot(d,_rotationTangent)*_rotationDegreesPerPixel,-30,30);
                    else{angles.x-=d.y*.5f;angles.y+=d.x*.5f;}
                    _applyPlacement(PlacementCm(),angles);
                }
                else if(_dragMode==3)
                {
                    var basis=_viewCamera.transform.rotation;
                    float mPerPixel=2*Mathf.Tan(_viewCamera.fieldOfView*.5f*Mathf.Deg2Rad)*_viewDistance/Mathf.Max(1,RenderedRect().height);
                    _viewPan+=basis*new Vector3(-d.x,d.y,0)*mPerPixel;
                }
                else if(_dragMode==4)
                    _viewDistance=Mathf.Clamp(_viewDistance*Mathf.Exp(-(d.x+d.y)*.015f),.45f,10f);
                else if(_dragMode==5)Look(d);
                else
                {
                    _viewYaw=Mathf.Repeat(_viewYaw+d.x*.35f+180,360)-180;
                    _viewPitch=Mathf.Clamp(_viewPitch-d.y*.35f,-80,80);
                }
                Refresh();e.StopPropagation();
            });
            Element.RegisterCallback<PointerUpEvent>(e=>{
                if(e.pointerId!=_pointer)return;
                CancelNavigation();e.StopPropagation();
            });
            Element.RegisterCallback<PointerCaptureOutEvent>(_=>CancelNavigation());
            Element.RegisterCallback<PointerCancelEvent>(_=>CancelNavigation());
            Element.RegisterCallback<FocusOutEvent>(_=>CancelNavigation());
            Element.RegisterCallback<DetachFromPanelEvent>(_=>CancelNavigation());
            Element.RegisterCallback<WheelEvent>(e=>{
                if(_flight.Active)_flight.AdjustSpeed(e.delta.y);
                else _viewDistance=Mathf.Clamp(_viewDistance*Mathf.Exp(e.delta.y*.07f),.45f,10f);
                Refresh();e.StopPropagation();
            });
        }

        public void Dispose()
        {
            if(_disposed)return;
            SetActive(false);
            _disposed=true;
            Element.RemoveFromHierarchy();
            if(_viewCamera){_viewCamera.targetTexture=null;UnityEngine.Object.Destroy(_viewCamera.gameObject);}
            if(_comparisonCamera){_comparisonCamera.targetTexture=null;UnityEngine.Object.Destroy(_comparisonCamera.gameObject);}
            if(_comparisonTexture)
            {
                if(RenderTexture.active==_comparisonTexture)RenderTexture.active=null;
                _comparisonTexture.Release();UnityEngine.Object.Destroy(_comparisonTexture);
            }
            if(_viewTexture)
            {
                if(RenderTexture.active==_viewTexture)RenderTexture.active=null;
                _viewTexture.Release();UnityEngine.Object.Destroy(_viewTexture);
            }
        }
    }
}
