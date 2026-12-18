Shader "Spacewalk/CrewEquipment"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Equipment atlas", 2D) = "white" {}
        [HideInInspector] _CabinCenter ("Cabin center", Vector) = (0,-80,0,1)
        [HideInInspector] _CabinForward ("Cabin forward", Vector) = (0,-.819152,.573576,0)
        _UniformGloss ("Uniform gloss (0 = atlas tiles)", Range(0, 1)) = 0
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
                float4 _CabinCenter;
                float4 _CabinForward;
                float _UniformGloss;
            CBUFFER_END
            struct Attributes
            {
                float3 pos : POSITION;
                float3 normal : NORMAL;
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
                if (_UniformGloss > 0.001)
                {
                    o.finish.x = (half)_UniformGloss;
                    o.finish.y = 0.h;
                }
                else
                {
                    // Atlas rows run top to bottom. UV padding keeps each face in one tile.
                    float tile = floor(v.uv.x * 4) + 4 * floor((1 - v.uv.y) * 4);
                    o.finish.x = (tile == 1 || tile == 2 || tile == 9 || tile == 12) ? .8h : .08h;
                    o.finish.y = (tile == 10 || tile == 15) ? 1.h : 0.h;
                }
                // Match the panorama falloff from 53 to 121 degrees off the window axis.
                // Evaluate in the fixed cabin frame to keep both eyes and all head poses consistent.
                float facing = dot(normalize(world - _CabinCenter.xyz), _CabinForward.xyz);
                half falloff = smoothstep(-.515, .602, facing);
                falloff *= falloff;
                o.finish.z = lerp(.002h, 1.h, falloff * falloff);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    base = SRGBToLinear(base);
                #endif
                half3 n = normalize(i.normal);
                half3 v = normalize(i.view);
                half3 sun = GetMainLight().direction;
                half day = smoothstep(-.45h,.66h,sun.y);
                half3 fill = half3(.39,.36,.33) + .28h*saturate(dot(n,v));
                half3 bounce = half3(.53,.73,1) * saturate(.35h - .65h*n.y);
                half3 lit = base * (fill + day * (bounce + .72h*saturate(dot(n,sun))));
                half3 r = reflect(-v,n);
                half sheen = pow(saturate(dot(r,sun)),32.h)*day;
                half strip = saturate(1 - 9*abs(abs(r.y)-.65h));
                lit += i.finish.x * (.48h*sheen + .26h*strip*strip);
                lit += half3(.11,.18,.23)*pow(1-saturate(dot(v,n)),3.h);
                lit = lerp(lit,base * 1.15h,i.finish.y) * i.finish.z;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    lit = LinearToSRGB(lit);
                #endif
                return half4(lit,1);
            }
            ENDHLSL
        }
    }
}
