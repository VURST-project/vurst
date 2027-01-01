Shader "Hidden/VURST/CameraDebugPreview"
{
    Properties { _MainTex("Camera", 2D)="white" {} _QuarterTurns("Quarter turns",Float)=0 _VerticallyMirrored("Mirrored",Float)=0 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _QuarterTurns,_VerticallyMirrored;
            fixed4 frag(v2f_img i):SV_Target
            {
                float2 uv=i.uv;
                float2 raw=uv;
                if(_QuarterTurns>2.5)raw=float2(uv.y,1-uv.x);
                else if(_QuarterTurns>1.5)raw=1-uv;
                else if(_QuarterTurns>.5)raw=float2(1-uv.y,uv.x);
                if(_VerticallyMirrored>.5)raw.y=1-raw.y;
                return fixed4(tex2D(_MainTex,raw).rgb,1);
            }
            ENDHLSL
        }
    }
}
