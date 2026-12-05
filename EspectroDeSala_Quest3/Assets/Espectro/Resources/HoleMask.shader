// Máscara de boquete: marca en el stencil (Ref 7) la forma del agujero sobre la pared real.
// Se dibuja ANTES que el oclusor de la sala; el oclusor no escribe profundidad donde Ref = 7,
// así que lo virtual que hay detrás de la pared (la cavidad) se ve a través del agujero.
Shader "Espectro/HoleMask"
{
    Properties
    {
        _MainTex ("Forma del agujero (alfa)", 2D) = "white" {}
        _Cutoff ("Corte de alfa", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-110" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "HoleMask"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            ColorMask 0
            Cull Off
            Stencil { Ref 7 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Cutoff;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                clip(a - _Cutoff);
                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }
}
