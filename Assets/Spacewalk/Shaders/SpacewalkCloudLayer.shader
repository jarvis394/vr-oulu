Shader "Spacewalk/EarthClouds"
{
    Properties
    {
        _BaseMap ("Earth Clouds (RGBA)", 2D) = "black" {}
        _BaseColor ("Cloud Tint", Color) = (0.99, 0.995, 1.0, 0.94)
        _HorizonTint ("Horizon Haze Tint", Color) = (0.68, 0.88, 1.0, 1.0)
        _LimbGlowColor ("Limb Scatter Glow", Color) = (0.74, 0.92, 1.0, 1.0)
        _DetailStrength ("Micro-Wisp Smooth Detail", Range(0.0, 0.5)) = 0.22
        _DetailScale ("Micro-Wisp Scale", Range(10.0, 160.0)) = 56.0
        _SelfShadowStrength ("Cloud Relief Shadow", Range(0.0, 0.5)) = 0.20
        _LimbHazeStrength ("Limb Atmospheric Blend", Range(0.0, 1.5)) = 0.85
        _Ambient ("Night Side Ambient", Range(0.0, 0.15)) = 0.012
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "CloudsForward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 viewDirWS   : TEXCOORD2;
                float3 posOS       : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _HorizonTint;
                half4 _LimbGlowColor;
                half _DetailStrength;
                half _DetailScale;
                half _SelfShadowStrength;
                half _LimbHazeStrength;
                half _Ambient;
            CBUFFER_END

            // Lightweight, seamless 3D value noise (zero UV seams or pole pinching on sphere)
            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);

                return lerp(nxy0, nxy1, f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                // Compress only the projected distance to preserve mobile depth precision.
                // World-space lighting and the apparent angular diameter stay at metre scale.
                OUT.positionHCS = mul(UNITY_MATRIX_P, float4(posInputs.positionVS * 0.0005, 1.0));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                // The shared sphere runs eastward when viewed from the inside.
                OUT.uv.x = 1.0 - OUT.uv.x;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                float baseAlpha = (float)tex.a;

                // Seamless 2-octave 3D wispy detail to eliminate close-up texel blockiness in LEO
                float3 p = normalize(IN.posOS) * (float)_DetailScale;
                float n1 = Noise3D(p);
                float n2 = Noise3D(p * 2.15 + float3(7.3, -4.1, 11.7));
                float fbm = n1 * 0.65 + n2 * 0.35;

                // Softly feather cloud edges while preserving solid storm cores
                float edgeMask = smoothstep(0.02, 0.38, baseAlpha) * smoothstep(0.96, 0.45, baseAlpha);
                float fine = SAMPLE_TEXTURE2D(_BaseMap, sampler_LinearRepeat, IN.uv * 41.0).a;
                float smoothAlpha = saturate(baseAlpha + (fine - 0.28) * 0.5 * edgeMask + (fbm - 0.5) * (float)_DetailStrength * edgeMask);
                // Gentle contrast curve for silky photographic cloud wisps
                smoothAlpha = smoothstep(0.01, 0.79, smoothAlpha);

                half3 N = normalize(IN.normalWS);
                half3 V = normalize(IN.viewDirWS);
                Light mainLight = GetMainLight();
                half3 L = normalize(mainLight.direction);
                half3 sunCol = mainLight.color / max(max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b)), 1.0h) * 1.0h;
                float ndotl = dot((float3)N, (float3)L);
                float dayMask = smoothstep(-0.14, 0.32, ndotl);
                half lit = max(_Ambient, (half)(dayMask * 0.93));

                // Subtle cloud relief / self-shadowing from sun direction
                float2 sunStep = float2(0.00045, 0.00028);
                float shadowSample = (float)SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv + sunStep).a;
                float relief = saturate((baseAlpha - shadowSample) * 1.6);
                float selfShadow = 1.0 - saturate(shadowSample - baseAlpha) * (float)_SelfShadowStrength * dayMask;

                float ndotv = saturate(dot((float3)N, (float3)V));
                float invNdotV = max(1.0 - ndotv, 1e-4);
                float limb = pow(invNdotV, 2.5);
                float tightLimb = pow(invNdotV, 4.8);
                float sunset = smoothstep(-0.14, 0.04, ndotl) * smoothstep(0.22, 0.02, ndotl);

                // Crisp white sunlit tops, cool atmospheric shadow tones, seamless blue-white horizon blend
                half3 shadowTint = lerp(half3(0.76, 0.85, 0.96), _BaseColor.rgb, (half)selfShadow);
                half3 tint = shadowTint + (half3)(relief * 0.08 * dayMask);
                tint = lerp(tint, _HorizonTint.rgb, (half)(limb * 0.58));
                tint = lerp(tint, half3(1.0, 0.72, 0.52), (half)(sunset * 0.34));

                half3 col = tint * sunCol * lit;
                // Add bright cyan-white Rayleigh limb haze so clouds melt seamlessly into the outer halo
                col += _LimbGlowColor.rgb * sunCol * (half)(tightLimb * (float)_LimbHazeStrength * dayMask);

                // Soften extreme grazing silhouette so cloud shell never forms a hard ridge over the halo
                float edgeSoften = smoothstep(0.0, 0.065, ndotv);
                half finalAlpha = (half)saturate(smoothAlpha * (float)_BaseColor.a * edgeSoften);

                // Keep moonlit cloud structure visible while letting cities shine through.
                half3 moonlight = half3(.24, .33, .47) * (.8h + .3h * relief);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    moonlight = SRGBToLinear(moonlight);
                #endif
                col += moonlight * (1 - dayMask);
                finalAlpha *= lerp(.62h, 1.h, dayMask);
                return half4(col, finalAlpha);
            }
            ENDHLSL
        }
    }
}
