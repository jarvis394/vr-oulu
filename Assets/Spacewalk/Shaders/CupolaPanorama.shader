Shader "Spacewalk/CupolaPanorama"
{
    Properties
    {
        [NoScaleOffset] _Panorama ("Cabin and window cutouts", 2D) = "white" {}
        [NoScaleOffset] _NormalsLED ("Cabin normals (RGB), status LEDs (A)", 2D) = "black" {}
        _Cabin ("Cabin fill", Range(0, 1.5)) = 0.48
        _Earthshine ("Daylight", Range(0, 1.5)) = 0.62
        _BlinkRate ("Status cycles per second", Range(0, 2)) = 0.65
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Panorama); SAMPLER(sampler_Panorama);
            TEXTURE2D(_NormalsLED); SAMPLER(sampler_NormalsLED);
            CBUFFER_START(UnityPerMaterial)
                half _Cabin, _Earthshine, _BlinkRate;
            CBUFFER_END
            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(v.position);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 cabin = SAMPLE_TEXTURE2D(_Panorama, sampler_Panorama, i.uv);
                half4 data = SAMPLE_TEXTURE2D(_NormalsLED, sampler_NormalsLED, i.uv);
                clip(cabin.a - 0.5h);

                // Normals were baked in the lobby's frame. Undo the sphere's UV alignment.
                half3 n = data.rgb * 2 - 1;
                n = TransformObjectToWorldDir(half3(n.z, n.y, -n.x));
                half3 sun = GetMainLight().direction;
                half3 planet = half3(0, -1, 0);
                half day = smoothstep(-0.45h, 0.66h, dot(sun, -planet));
                half bounce = saturate(dot(n, planet));
                half direct = saturate(dot(n, sun));
                half3 light = _Cabin * half3(1, .95, .91)
                    + _Earthshine * day * (.65h + bounce * half3(.44, .68, 1.05) + direct * .65h);

                #if defined(UNITY_COLORSPACE_GAMMA)
                    cabin.rgb = SRGBToLinear(cabin.rgb);
                #endif
                // Keep the bright sill diffusers steady. Offset each bank of rack indicators.
                half steady = smoothstep(.67h, .96h, cabin.g);
                half3 color = cabin.rgb * lerp(light, half3(1,1,1), steady);
                float phase = dot(floor(i.uv * 24), float2(.381, .713));
                half pulse = smoothstep(-.4, .45, sin(6.2831853 * (_Time.y * _BlinkRate + phase)));
                half led = smoothstep(.08h, .74h, data.a) * smoothstep(.001h, .055h, cabin.g);
                color = lerp(color, half3(.12, 1, .74) * lerp(.03h, 1.h, pulse), led);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    color = LinearToSRGB(color);
                #endif
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
