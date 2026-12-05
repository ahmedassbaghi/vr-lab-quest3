Shader "Espectro/OpticaCircular"
{
    Properties { _MainTex ("Vista óptica", 2D) = "black" {} _EdgeColor ("Retícula", Color) = (0.72,0.9,0.67,1) }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; float4 _EdgeColor; CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes i){Varyings o;o.positionHCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=TRANSFORM_TEX(i.uv,_MainTex);return o;}
            half4 frag(Varyings i):SV_Target
            {
                float2 p=(i.uv-.5)*2;float d=length(p);
                if(d>.985)discard;
                half4 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                // Keep the eye box physically open: passthrough stays visible when the RT has no virtual surface.
                float outer=smoothstep(.948,.966,d),inner=smoothstep(.91,.935,d);
                float housing=outer*.94+inner*.25;
                c.rgb=lerp(c.rgb,float3(.012,.016,.02),housing);
                c.a=max(c.a,housing);
                float crosshair=0;
                float ax=abs(p.x),ay=abs(p.y);
                if(ax<.0024&&ay>.03&&ay<.82)crosshair=1;
                if(ay<.0024&&ax>.03&&ax<.82)crosshair=1;
                // Discrete mil-dots replace the box-shaped grid; the center stays open around its aiming point.
                float dotRadius=.006;
                crosshair=max(crosshair,1-smoothstep(dotRadius,dotRadius*1.6,length(p-float2(.12,0))));
                crosshair=max(crosshair,1-smoothstep(dotRadius,dotRadius*1.6,length(p-float2(-.12,0))));
                crosshair=max(crosshair,1-smoothstep(dotRadius,dotRadius*1.6,length(p-float2(0,.12))));
                crosshair=max(crosshair,1-smoothstep(dotRadius,dotRadius*1.6,length(p-float2(0,-.12))));
                crosshair=max(crosshair,(1-smoothstep(.003,.006,abs(d-.11)))*.52);
                float center=1-smoothstep(.012,.019,d);
                float reticleAlpha=saturate(crosshair*.78+center*.38);
                c.rgb=lerp(c.rgb,_EdgeColor.rgb,reticleAlpha);
                c.a=max(c.a,reticleAlpha);
                return c;
            }
            ENDHLSL
        }
    }
}
