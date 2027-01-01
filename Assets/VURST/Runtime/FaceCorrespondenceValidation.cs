using System;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    internal static class FaceCorrespondenceValidation
    {
        internal static void Run()
        {
            var response=new FaceCorrespondence();
            SensingSample Sample(float left,float right,Quaternion rotation,float roll=0,float zoom=1)
            {
                const float aspect=4f/3f;
                var points=new SensingPoint[478];
                Vector2 Transform(Vector2 p)
                {
                    var d=p-new Vector2(.5f,.35f);d.x*=aspect;float a=roll*Mathf.Deg2Rad;
                    d=zoom*new Vector2(Mathf.Cos(a)*d.x-Mathf.Sin(a)*d.y,Mathf.Sin(a)*d.x+Mathf.Cos(a)*d.y);
                    return new Vector2(.5f+d.x/aspect,.35f+d.y);
                }
                void Point(int index,Vector2 p){p=Transform(p);points[index]=new SensingPoint(p.x,p.y,0);}
                Point(362,new Vector2(.59f,.35f));Point(263,new Vector2(.61f,.35f));
                Point(33,new Vector2(.39f,.35f));Point(133,new Vector2(.41f,.35f));
                Point(291,new Vector2(.57f,.60f-left));Point(61,new Vector2(.43f,.60f-right));
                return new SensingSample(new SensingFrame(1,1,points,null,null,
                    new SensingRotation(rotation.x,rotation.y,rotation.z,rotation.w),null,null),aspect);
            }
            var neutral=Sample(0,0,Quaternion.identity);
            var reference=Sample(.03f,.02f,Quaternion.identity);
            if(!FaceCorrespondence.TryLifts(neutral,out var first)||
                !FaceCorrespondence.TryLifts(Sample(0,0,Quaternion.identity,18,.8f),out var second)||
                Vector2.Distance(first,second)>1e-4f)throw new Exception("Face lifts lost roll/scale invariance");
            if(!response.CaptureNeutral(neutral)||!response.CaptureReference(reference))
                throw new Exception("Face reference measurement failed");
            var actual=response.Apply(default,Sample(.015f,0,Quaternion.identity));
            if(actual.SmileLeft<.45f||actual.SmileLeft>.55f||actual.SmileRight>.01f)
                throw new Exception("Asymmetric normalized smile mapping failed");
            var fallback=default(FacePose).WithSmile(.35f,.65f);
            actual=response.Apply(fallback,Sample(.03f,.02f,Quaternion.Euler(0,30,0)));
            if(Mathf.Abs(actual.SmileLeft-.35f)>.001f||Mathf.Abs(actual.SmileRight-.65f)>.001f)
                throw new Exception("Head angle confidence gate failed");
            response.ResetResponse();
            if(response.ReferenceReady||response.Apply(fallback,reference).SmileLeft!=fallback.SmileLeft)
                throw new Exception("Face response reset failed");

            var anchors=new[]{Vector3.left*.03f,Vector3.right*.03f,Vector3.left*.02f+Vector3.down*.05f,Vector3.right*.02f+Vector3.down*.05f};
            var settings=new StudioSettings{avatarFaceProfiles=new[]{
                new AvatarFaceProfile{avatarPath="fixture.vrm",anchors=anchors},
                new AvatarFaceProfile{avatarPath="fixture.vrm",anchors=new Vector3[4]},
                new AvatarFaceProfile{avatarPath="bad.vrm",anchors=new Vector3[2]}
            }};
            settings.Sanitize();
            if(settings.avatarFaceProfiles.Length!=1||settings.avatarFaceProfiles[0].anchors.Length!=4)
                throw new Exception("Invalid or duplicate avatar profile accepted");
            anchors[0]=Vector3.zero;
            if(settings.avatarFaceProfiles[0].anchors[0]==Vector3.zero)
                throw new Exception("Avatar anchors not copied");
            string json=StudioSettingsStore.Encode(settings);
            var read=new StudioSettings();JsonUtility.FromJsonOverwrite(json,read);read.Sanitize();
            if(read.avatarFaceProfiles.Length!=1||Vector3.Distance(read.avatarFaceProfiles[0].anchors[0],Vector3.left*.03f)>.001f||
                json.Contains("_neutral")||json.Contains("_reference"))throw new Exception("Avatar anchors did not round-trip locally");
            Debug.Log("VURST_FACE_CORRESPONDENCE_PASS: roll/scale invariant lift, asymmetric response, angle gate, reset, per-avatar profiles");
        }

        internal static bool CheckAvatar(AvatarSession avatar,UnityEngine.Camera comparison)
        {
            var correspondence=new FaceCorrespondence();
            correspondence.Bind(avatar,"face-correspondence-fixture.vrm");
            if(!correspondence.HasAnchors)return false;
            if(!correspondence.TryProjected(comparison,default,out var projected))
                throw new Exception("Avatar correspondence projection failed");
            var corrected=projected[FaceCorrespondence.LeftMouth]+new Vector2(.01f,.01f);
            if(corrected.x<0||corrected.x>1||corrected.y<0||corrected.y>1)return false;
            if(!correspondence.CorrectProjected(comparison,default,FaceCorrespondence.LeftMouth,corrected)||
                !correspondence.TryProjected(comparison,default,out var after)||
                Vector2.Distance(after[FaceCorrespondence.LeftMouth],corrected)>.002f)
                throw new Exception("Manual projected avatar anchor correction failed");
            if(correspondence.Snapshot().Length!=1)throw new Exception("Manual avatar anchor not saved");
            Debug.Log($"VURST_FACE_ANCHORS_PASS: auto estimated={correspondence.EstimatedFromMorph}, projected anchors, manual correction");
            return true;
        }
    }
}
