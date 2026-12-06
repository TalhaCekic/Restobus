// Screen-space outline from depth + normals. Used by a Full Screen Pass Renderer Feature.
Shader "Restobus/OutlineFullscreen"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0.16,0.11,0.09,1)
        _Thickness ("Thickness (px)", Range(0.5,3)) = 1
        _DepthThreshold ("Depth Threshold", Range(0.001,1)) = 0.08
        _NormalThreshold ("Normal Threshold", Range(0.01,1)) = 0.45
        _Strength ("Strength", Range(0,1)) = 0.6
        _FadeDistance ("Fade Distance (m)", Float) = 120
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Outline"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            half4 _OutlineColor;
            float _Thickness, _DepthThreshold, _NormalThreshold, _Strength, _FadeDistance;

            float Eye(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float2 px = _Thickness / _ScreenParams.xy;
                float d0 = Eye(uv);
                float d1 = Eye(uv + float2(px.x, 0));
                float d2 = Eye(uv - float2(px.x, 0));
                float d3 = Eye(uv + float2(0, px.y));
                float d4 = Eye(uv - float2(0, px.y));
                float dd = (abs(d1 - d0) + abs(d2 - d0) + abs(d3 - d0) + abs(d4 - d0)) / max(d0, 0.001);
                float3 n0 = SampleSceneNormals(uv);
                float3 n1 = SampleSceneNormals(uv + float2(px.x, 0));
                float3 n3 = SampleSceneNormals(uv + float2(0, px.y));
                float nd = (1 - dot(n0, n1)) + (1 - dot(n0, n3));
                float edge = max(step(_DepthThreshold, dd), step(_NormalThreshold, nd));
                float fade = saturate(1 - d0 / _FadeDistance);
                edge *= fade * _Strength;
                return half4(lerp(col.rgb, col.rgb * _OutlineColor.rgb, edge), col.a);
            }
            ENDHLSL
        }
    }
}
