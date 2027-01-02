using System;
using System.IO;
using UnityEngine;

namespace Vurst
{
    // Only editable preferences. No capture flags, images, audio, detected human landmarks, credentials or neutral face samples.
    [Serializable]
    public sealed class StudioSettings
    {
        public int version=1;
        public string avatarPath="", cameraId="",smileShape="";
        public string[] avatarHistory=Array.Empty<string>();
        public string[] collapsedSections=Array.Empty<string>();
        public AvatarFaceProfile[] avatarFaceProfiles=Array.Empty<AvatarFaceProfile>();
        public int captureWidth=640,captureFps=30,sensingEdge=640,sensingFps=30,bodyFps=30,outputWidth=1920,renderFps=60,activeTab=0;
        public bool transparent=true,orthographic=false,preview=false,autoFov=true,mirror=false,inspectorVisible=true;
        public int bodyMode=-1; // -1 migrates the previous boolean setting.
        public bool head=true,gaze=true,blink=true,hands=true,body=false,bodyHeadNeck=true,smile=true,gazeInvertX=false,gazeInvertY=false;
        public float inspectorWidth=345;
        public float gazeGain=.65f,gazeDeadZone=.04f,smileGain=1,poseStability=.7f;
        public int trackingTuningVersion;
        public TrackingTuning trackingTuning;
        public Vector4 inputAdjustment=new Vector4(0,1,1,1);
        public Color background=new Color(.12f,.15f,.18f,1);
        public Vector3 virtualFocus=new Vector3(0,.92f,0),virtualAngles=new Vector3(0,180,0);
        public float virtualDistance=3.35f,virtualFov=32,smoothing=25,micGain=12;
        public Vector3 physicalPosition=new Vector3(0,0,60),physicalAngles=Vector3.zero;
        public float manualHorizontalFov=70,manualVerticalFov=43;
        public Rect crop=new Rect(0,0,1,1);

        static float Valid(float v,float fallback,float min,float max)=>float.IsFinite(v)?Mathf.Clamp(v,min,max):fallback;
        static int OneOf(int v,int fallback,params int[] accepted)=>Array.IndexOf(accepted,v)>=0?v:fallback;
        public void Sanitize()
        {
            avatarPath=avatarPath??"";cameraId=cameraId??"";smileShape=smileShape??"";
            avatarHistory=AvatarHistory.Normalize(avatarPath,avatarHistory);
            var sectionKeys=new System.Collections.Generic.List<string>();
            foreach(var key in collapsedSections??Array.Empty<string>())if(!string.IsNullOrWhiteSpace(key)&&key.Length<128&&!sectionKeys.Contains(key)&&sectionKeys.Count<64)sectionKeys.Add(key);
            collapsedSections=sectionKeys.ToArray();
            avatarFaceProfiles=AvatarFaceProfile.Sanitize(avatarFaceProfiles);
            captureWidth=OneOf(captureWidth,640,320,640,1280,1920);captureFps=OneOf(captureFps,30,15,30,60);
            sensingEdge=OneOf(sensingEdge,640,320,480,640,1280,0);sensingFps=OneOf(sensingFps,30,10,15,30,60);bodyFps=OneOf(bodyFps,sensingFps,10,15,30,60);
            outputWidth=OneOf(outputWidth,1920,960,1280,1920,2560);renderFps=OneOf(renderFps,60,30,60,120);
            activeTab=Mathf.Clamp(activeTab,0,5);inspectorWidth=Valid(inspectorWidth,345,300,540);
            bodyMode=bodyMode<0?(body?2:0):Mathf.Clamp(bodyMode,0,2);body=bodyMode!=0;
            virtualFocus=new Vector3(Valid(virtualFocus.x,0,-100,100),Valid(virtualFocus.y,.92f,-100,100),Valid(virtualFocus.z,0,-100,100));
            virtualAngles=new Vector3(Valid(virtualAngles.x,0,-89,89),Valid(virtualAngles.y,180,-180,180),Valid(virtualAngles.z,0,-180,180));
            virtualDistance=Valid(virtualDistance,3.35f,.45f,12);virtualFov=Valid(virtualFov,32,15,90);
            smoothing=Valid(smoothing,25,5,50);poseStability=Valid(poseStability,.7f,0,1);
            trackingTuning??=TrackingTuning.FromLegacy(smoothing,poseStability);
            trackingTuning.Sanitize();trackingTuningVersion=1;
            // Maintain a meaningful legacy representation without letting it override regional settings.
            smoothing=TrackingTuning.Response(trackingTuning.torso);poseStability=TrackingTuning.Stability(trackingTuning.torso);
            micGain=Valid(micGain,12,1,40);
            gazeGain=Valid(gazeGain,.65f,0,2);gazeDeadZone=Valid(gazeDeadZone,.04f,0,.3f);smileGain=Valid(smileGain,1,0,2);
            inputAdjustment=CameraImageAdjustments.Sanitize(inputAdjustment);
            background=new Color(Valid(background.r,.12f,0,1),Valid(background.g,.15f,0,1),Valid(background.b,.18f,0,1),1);
            physicalPosition=new Vector3(Valid(physicalPosition.x,0,-150,150),Valid(physicalPosition.y,0,-100,100),Valid(physicalPosition.z,60,10,300));
            physicalAngles=new Vector3(Valid(physicalAngles.x,0,-90,90),Valid(physicalAngles.y,0,-180,180),Valid(physicalAngles.z,0,-180,180));
            manualHorizontalFov=Valid(manualHorizontalFov,70,1,179);manualVerticalFov=Valid(manualVerticalFov,43,1,179);
            var cropRules=new CameraInputCrop();
            try{cropRules.SetBounds(crop);crop=cropRules.Bounds;}catch(ArgumentException){crop=new Rect(0,0,1,1);}
        }
    }

    internal static class StudioSettingsStore
    {
        public static string DefaultPath=>Path.Combine(Application.persistentDataPath,"studio-settings.json");
        public static StudioSettings Load(string path)
        {
            var settings=new StudioSettings();
            try
            {
                if(!File.Exists(path))return settings;
                var info=new FileInfo(path);
                if(info.Length>1024*1024)return settings;
                settings.bodyFps=0; // Older settings inherit the previous single inference rate.
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path),settings);
                if(settings.version!=1)return new StudioSettings();
                // Unity may instantiate a missing nested serializable object. Use an explicit migration marker.
                if(settings.trackingTuningVersion<1)settings.trackingTuning=null;
                settings.Sanitize();
                return settings;
            }
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException)
            {
                Debug.LogWarning("VURST settings unavailable; using defaults.");
                return new StudioSettings();
            }
        }

        public static string Encode(StudioSettings s){s.Sanitize();return JsonUtility.ToJson(s,true);}

        public static bool Save(string path,string json)
        {
            string temporary=null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                File.WriteAllText(temporary,json);
                // Same-directory atomic publication preserves the last good configuration on failure.
                if(File.Exists(path))File.Replace(temporary,path,null);
                else File.Move(temporary,path);
                return true;
            }
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException)
            {
                Debug.LogWarning("VURST settings could not be saved.");
                return false;
            }
            finally{if(temporary!=null)try{if(File.Exists(temporary))File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
