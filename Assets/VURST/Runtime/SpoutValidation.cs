using System;
using System.Collections;
using Klak.Spout;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vurst
{
    /// <summary>Opt-in validation sender only: no imported avatar, webcam, audio or network.</summary>
    internal sealed class SpoutValidation : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartWhenRequested()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-vurst-spout-validation")<0)return;
            new GameObject("VURST local Spout validation").AddComponent<SpoutValidation>();
        }
        IEnumerator Start()
        {
            yield return null;
            var rig=FindFirstObjectByType<StudioCamera>();
            var sender=FindFirstObjectByType<SpoutSender>();
            if(!rig||!sender){Application.Quit(1);yield break;}
            rig.SetBackground(true,Color.clear);
            var opaque=Make(rig.Height,new Color(1,0,0,1),-.45f);
            var half=Make(rig.Height,new Color(0,0,1,.5f),.45f);
            var mat=half.GetComponent<Renderer>().sharedMaterial;
            mat.SetFloat("_Surface",1);mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite",0);mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mat.renderQueue=(int)RenderQueue.Transparent;
            sender.spoutName="VURST-Validation";sender.keepAlpha=true;sender.enabled=true;
            Debug.Log("VURST_SPOUT_VALIDATION_READY");
            double until=Time.realtimeSinceStartupAsDouble+90;
            while(Time.realtimeSinceStartupAsDouble<until)
            {
                opaque.transform.Rotate(Vector3.up,Time.unscaledDeltaTime*60,Space.World);
                yield return null;
            }
            sender.enabled=false;
            Application.Quit(0);
        }
        static GameObject Make(float y,Color color,float x)
        {
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position=new Vector3(x,y,0);
            // A flat surface provides a predictable alpha sample (no overlapping back faces).
            cube.transform.localScale=new Vector3(.55f,.55f,.02f);
            var mat=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor",color);cube.GetComponent<Renderer>().sharedMaterial=mat;
            return cube;
        }
    }
}
