Shader "Rastro/Field"
{
    Properties
    {
        _BaseMap ("Surface", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _Flat ("Flat", Float) = 0
        _WorldSurface ("Architectural UV", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4
        [Toggle] _Hud ("Headset display", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZTest [_ZTest]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ XR_HARD_OCCLUSION
            #pragma multi_compile _ XR_LINEAR_DEPTH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.xr.arfoundation/Assets/Shaders/Utils.hlsl"

            TEXTURE2D_ARRAY_FLOAT(_EnvironmentDepthTexture);
            SAMPLER(sampler_EnvironmentDepthTexture);
            float4x4 _EnvironmentDepthProjectionMatrices[2];
            int _IsOcclusionOn;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Flat;
            half _WorldSurface;
            half _Hud;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half3 normalOS : NORMAL; float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normal : TEXCOORD1; float2 uv : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normal = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(XR_HARD_OCCLUSION)
                if (_IsOcclusionOn != 0 && _Hud < .5)
                {
                    float4 projected = mul(_EnvironmentDepthProjectionMatrices[unity_StereoEyeIndex],float4(i.positionWS,1));
                    float2 uv = projected.xy / projected.w * 0.5 + 0.5;
                    if (projected.w > 0.2 && all(uv >= 0) && all(uv <= 1))
                    {
                        float sensed = SAMPLE_TEXTURE2D_ARRAY(_EnvironmentDepthTexture,sampler_EnvironmentDepthTexture,uv,unity_StereoEyeIndex).r;
                        #if !defined(XR_LINEAR_DEPTH)
                        sensed = LinearizeDepth(ConvertDepthToSymmetricRange(sensed));
                        #endif
                        if (sensed > 0.1 && sensed < 6)
                            clip(sensed + 0.035 - projected.w);
                    }
                }
                #endif

                half3 n = normalize(i.normal);
                half3 v = normalize(GetCameraPositionWS() - i.positionWS);
                half key = saturate(dot(n,half3(-.42,.79,-.44)));
                half fill = saturate(dot(n,half3(.80,.20,.56)));
                half rim = pow(1 - saturate(dot(v,n)), 3);
                float2 detailUV = i.uv;
                if (_WorldSurface > .5)
                {
                    half3 a = abs(n);
                    detailUV = a.y > a.x && a.y > a.z ? i.positionWS.xz :
                        a.x > a.z ? i.positionWS.zy : i.positionWS.xy;
                    detailUV *= .88;
                }
                half3 textureColor = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,detailUV).rgb * _BaseColor.rgb;
                half3 diffuse = textureColor * (half3(.50,.56,.66) + .53 * key + .18 * fill);
                half3 lighting = diffuse + rim * half3(.055,.089,.13);
                return half4(lerp(lighting,textureColor,_Flat),1);
            }
            ENDHLSL
        }
    }
}

