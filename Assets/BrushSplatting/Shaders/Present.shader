Shader "Hidden/BrushSplatting/Present"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D(_BrushRelief);
            float4 _BrushStyle;
            int _BrushDebug;
            half Height(float2 uv){return SAMPLE_TEXTURE2D_LOD(_BrushRelief,sampler_LinearClamp,uv,0).a;}
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv=input.texcoord;
                float3 color=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv,0).rgb;
                if(_BrushDebug!=0 && _BrushDebug!=8)return half4(color,1);
                float2 dx=float2(1.0/_ScreenParams.x,0), dy=float2(0,1.0/_ScreenParams.y);
                float2 dh=float2(Height(uv+dx)-Height(uv-dx),Height(uv+dy)-Height(uv-dy));
                float ridge=dot(dh,float2(-.52,-.85));
                float light=1+_BrushStyle.x*clamp(ridge*.55,-.34,.36);
                float glint=saturate(dot(color,12.0))*_BrushStyle.x*.20*pow(saturate(ridge*1.65),3);
                float2 p=input.positionCS.xy;
                float weave=sin(p.x*2.41+sin(p.y*.43)*.16)*sin(p.y*2.06)
                    +frac(52.982*frac(dot(p,float2(.06711,.005837))))-.5;
                float amount=_BrushDebug==8 && uv.x<_BrushStyle.w ? 0 : _BrushStyle.z;
                return half4(max(0,color*(light+weave*_BrushStyle.y*.19)+glint*float3(1,.91,.75)),amount);
            }
            ENDHLSL
        }
    }
}
