Shader "Spacewalk/ServiceHardware"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Brushed metal", 2D) = "white" {}
        [HDR] _EmissionColor ("Gaze highlight", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
            CBUFFER_END
            struct Attributes
            {
                float3 pos : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 view : TEXCOORD2;
                half3 finish : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.pos);
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.view = GetWorldSpaceNormalizeViewDir(world);
                o.uv = v.uv;
                o.finish = v.color.rgb;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // glTF vertex colours contain linear albedo and baked occlusion.
                half grain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).r;
                half3 n = normalize(i.normal);
                half3 v = normalize(i.view);
                half3 sun = GetMainLight().direction;
                half3 fill = half3(.43,.48,.56) + .21h * saturate(-n.y);
                half3 lit = i.finish * (.78h + .46h * grain) * (fill + .96h * saturate(dot(n,sun)));
                half3 r = reflect(-v,n);
                half rim = smoothstep(.2h,.85h,-r.y);
                half glint = pow(saturate(dot(r,sun)),24.h);
                lit += i.finish * (.26h * rim + .62h * glint);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    lit = LinearToSRGB(lit);
                #endif
                return half4(lit + _EmissionColor.rgb,1);
            }
            ENDHLSL
        }
    }
}
