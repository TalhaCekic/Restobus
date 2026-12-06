// Restobus stylized toon shader for URP.
// Soft cel-shaded main light, banded additional lights, rim light, SH ambient, emission.
Shader "Restobus/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,0)
        _EmissionMap ("Emission Map", 2D) = "white" {}

        _ShadeColor ("Shade Tint", Color) = (0.62,0.6,0.78,1)
        _ShadeThreshold ("Shade Threshold", Range(-1,1)) = 0.05
        _ShadeSoftness ("Shade Softness", Range(0.001,1)) = 0.18
        _ShadowStrength ("Cast Shadow Strength", Range(0,1)) = 0.85

        _RimColor ("Rim Color", Color) = (1,0.86,0.68,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 3.5
        _RimStrength ("Rim Strength", Range(0,2)) = 0.45

        _SpecColor2 ("Highlight Color", Color) = (1,1,1,1)
        _Glossiness ("Highlight Size", Range(0,1)) = 0.35
        _SpecStrength ("Highlight Strength", Range(0,1)) = 0.25

        _AmbientStrength ("Ambient Strength", Range(0,2)) = 1
        _Saturation ("Saturation", Range(0,2)) = 1.1
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        [Toggle(_WORLDUV)] _WorldUV ("World-space Triplanar UV", Float) = 0
        _WorldScale ("Triplanar Tile Size (m)", Float) = 2
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half4 _EmissionColor;
            half4 _ShadeColor;
            half _ShadeThreshold;
            half _ShadeSoftness;
            half _ShadowStrength;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half4 _SpecColor2;
            half _Glossiness;
            half _SpecStrength;
            half _AmbientStrength;
            half _Saturation;
            half _Cutoff;
            float _WorldScale;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _WORLDUV
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Band(half ndl, half atten)
            {
                half lit = smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness, ndl);
                return lit * lerp(1, atten, _ShadowStrength);
            }

            half4 frag(Varyings i, bool isFront : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(_WORLDUV)
                    // Triplanar in world metres: tiles evenly on any mesh, whatever its UVs.
                    float3 wp = i.positionWS / max(_WorldScale, 0.01);
                    half3 bw = pow(abs(normalize(i.normalWS)), 4);
                    bw /= (bw.x + bw.y + bw.z);
                    half4 albedo = (SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wp.zy) * bw.x
                                  + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wp.xz) * bw.y
                                  + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wp.xy) * bw.z) * _BaseColor;
                    half3 N = normalize(i.normalWS);
                #else
                    half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    half3 bit = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                    half3 N = normalize(mul(nTS, half3x3(i.tangentWS.xyz, bit, i.normalWS)));
                #endif
                #if defined(_ALPHATEST_ON)
                    clip(albedo.a - _Cutoff);
                #endif
                N = isFront ? N : -N;
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = dot(N, mainLight.direction);
                half lit = Band(ndl, mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                half3 shade = albedo.rgb * _ShadeColor.rgb;
                half3 color = lerp(shade * mainLight.color * 0.35, albedo.rgb * mainLight.color, lit);

                // stylized highlight
                half3 H = normalize(mainLight.direction + V);
                half spec = smoothstep(1 - _Glossiness * 0.25 - 0.01, 1 - _Glossiness * 0.25 + 0.01, dot(N, H));
                color += spec * _SpecStrength * _SpecColor2.rgb * mainLight.color * lit;

                // additional lights, banded
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    half a = l.distanceAttenuation * l.shadowAttenuation;
                    half b = smoothstep(0.0, 0.25, dot(N, l.direction)) * smoothstep(0.0, 0.08, a);
                    color += albedo.rgb * l.color * b * saturate(a * 4);
                LIGHT_LOOP_END
                #endif

                // ambient
                color += albedo.rgb * SampleSH(N) * _AmbientStrength;

                // rim
                half rim = pow(1 - saturate(dot(N, V)), _RimPower);
                color += rim * _RimStrength * _RimColor.rgb * (0.35 + 0.65 * lit);

                // emission
                color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;

                half luma = dot(color, half3(0.2126, 0.7152, 0.0722));
                color = lerp(luma.xxx, color, _Saturation);
                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vy { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Vy vertShadow(A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Vy o;
                float3 pws = TransformObjectToWorld(v.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - pws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pws, nws, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half4 fragShadow(Vy i) : SV_Target
            {
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vy { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Vy v(A i){ UNITY_SETUP_INSTANCE_ID(i); Vy o; o.positionCS=TransformObjectToHClip(i.positionOS.xyz); o.uv=TRANSFORM_TEX(i.uv,_BaseMap); return o; }
            half f(Vy i):SV_Target
            {
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vy { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half3 n:TEXCOORD1; };
            Vy v(A i){ UNITY_SETUP_INSTANCE_ID(i); Vy o; o.positionCS=TransformObjectToHClip(i.positionOS.xyz); o.uv=TRANSFORM_TEX(i.uv,_BaseMap); o.n=TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 f(Vy i, bool front:SV_IsFrontFace):SV_Target
            {
                #if defined(_ALPHATEST_ON)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                #endif
                half3 n = normalize(i.n) * (front ? 1 : -1);
                return half4(n, 0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
