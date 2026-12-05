// Interior de un boquete: geometría detrás de la pared real, con color por vértice (borde claro,
// fondo oscuro). Se dibuja después del oclusor: fuera del agujero queda tapada por la pared;
// dentro del agujero (stencil Ref 7) la pared no escribe profundidad y se ve la cavidad.
Shader "Espectro/CavityUnlit"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-90" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Cavity"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; half4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(input.color.rgb, 1);
            }
            ENDHLSL
        }
    }
}
