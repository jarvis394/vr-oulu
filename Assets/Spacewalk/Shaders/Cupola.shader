Shader "Spacewalk/Cupola"
{
    Properties
    {
        _Plates ("Labels and surface grain", 2D) = "white" {}
        _Cabin ("Cabin exposure", Range(0,2)) = 0.64
        _Earth ("Earth bounce", Range(0,4)) = 1.65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Cabin;
                half _Earth;
            CBUFFER_END
            TEXTURE2D(_Plates);
            SAMPLER(sampler_Plates);

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                half4 color : COLOR;
                float4 surface : TEXCOORD0;
                half3 cabin : TEXCOORD1;
                half3 earth : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                float3 view : TEXCOORD1;
                half4 base : TEXCOORD2;
                half4 illumination : TEXCOORD3;
                float4 surface : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.position);
                o.position = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.view = GetWorldSpaceViewDir(world);
                o.base = half4(SRGBToLinear(v.color.rgb), v.color.a);
                // Normal of the sub-observer point on the moving day/night terminator.
                half day = smoothstep(-0.45h, 0.66h, dot(_MainLightPosition.xyz, half3(0,0.575,-0.818)));
                o.illumination = half4(_Cabin*v.cabin + _Earth*day*v.earth, day);
                o.surface = v.surface;
                if (v.surface.y == 0)
                    o.surface.xy = (v.position.xy + v.position.zz * float2(.68,.77)) * 2.8;
                // Negative roughness identifies the ID decals.
                else
                    o.surface.z = -v.surface.z;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                bool label = i.surface.z < 0;
                float2 uv = label ? i.surface.xy : frac(i.surface.xy)*float2(1,.10)+float2(0,.01);
                half3 tex = SAMPLE_TEXTURE2D(_Plates,sampler_Plates,uv).rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    tex = SRGBToLinear(tex);
                #endif
                half3 base = i.base.rgb * (label ? tex : 0.84h+tex*0.72h);
                half metal = i.base.a;
                half rough = abs(i.surface.z);
                half3 n = normalize(i.normal);
                half3 v = normalize(i.view);
                half3 r = reflect(-v,n);
                // Broad reflected planet and strip lights. No per-eye reflection captures.
                half planet = smoothstep(.40h-rough*.45h,.51h+rough*.45h,dot(r,half3(0,-.575,.818)));
                half width = .015h + rough*rough*.55h;
                half strip = saturate(1-abs(abs(r.y)-.54h)/width) * saturate(-r.z*2);
                half3 env = half3(.09,.085,.08) + half3(.51,.68,.94)*planet*i.illumination.a;
                env += half3(3.2,2.24,1.45)*strip*strip*(1-rough);
                half3 f0 = lerp(half3(.04,.04,.04),base,metal);
                half grazing = 1-saturate(dot(n,v));
                half3 fresnel = lerp(f0,1.0h,grazing*grazing*grazing*grazing*(1-rough));
                half3 light = i.illumination.rgb;
                half3 rgb = base * (light*(1-.66h*metal)+min(i.surface.w,2.4h)*half3(1,.93,.74));
                rgb += fresnel * env * saturate(2*light+.08h);
                // Compress highlights before writing to the Cardboard LDR target.
                rgb = rgb/(1+rgb*.78h);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    rgb = LinearToSRGB(rgb);
                #endif
                return half4(rgb,1);
            }
            ENDHLSL
        }
    }
}
