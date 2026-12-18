Shader "Spacewalk/EarthClouds"
{
    Properties
    {
        [NoScaleOffset] _DetailMap ("Ridges / Weather / Lights", 2D) = "gray" {}
        [NoScaleOffset] _NightMap ("Ground illumination", 2D) = "black" {}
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
        Tags { "RenderType"="Transparent" "Queue"="Transparent-30" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "CloudsForward"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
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
                float3 eastWS      : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            TEXTURE2D(_NightMap); SAMPLER(sampler_NightMap);
            float _SpacewalkCloudDrift;
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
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
                float longitude = (OUT.uv.x - .5) * TWO_PI;
                OUT.eastWS = TransformObjectToWorldDir(float3(-sin(longitude), 0, cos(longitude)));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                float baseAlpha = (float)tex.a;

                // Reuse mip-filtered weather detail instead of two octaves of 3D noise.
                float edgeMask = smoothstep(.005,.20,baseAlpha) * (1 - .6*smoothstep(.55,1,baseAlpha));
                float2 detailUV = IN.uv * float2(2,1) * round(_DetailScale);
                float fine = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV).g;
                float wisps = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV * 3.0).g;
                fine = (fine - .5) + .47 * (wisps - .5);
                float smoothAlpha = saturate(baseAlpha + fine * _DetailStrength * 3.5 * edgeMask);
                smoothAlpha = smoothstep(.015, .88, smoothAlpha);

                half3 N = normalize(IN.normalWS);
                half3 V = normalize(IN.viewDirWS);
                Light mainLight = GetMainLight();
                half3 L = normalize(mainLight.direction);
                half3 sunCol = mainLight.color / max(max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b)), 1.0h) * 1.0h;
                float ndotl = dot((float3)N, (float3)L);
                float dayMask = smoothstep(-0.14, 0.32, ndotl);
                half lit = max(_Ambient, (half)(dayMask * 0.93));

                // Project the sunlight and viewing rays through the 8 km cloud deck.
                float3 east = normalize(IN.eastWS);
                float3 north = cross(east, N);
                float2 texelAngle = float2(1 / (TWO_PI * max(.08,abs(cos(PI*(IN.uv.y-.5))))), 1 / PI);
                float2 sunSlope = float2(dot(east,L), dot(north,L)) / max(.15,ndotl);
                float2 viewSlope = float2(dot(east,V), dot(north,V)) / max(.15,dot(N,V));
                float2 shadowUV = IN.uv + (sunSlope - viewSlope) * texelAngle * (8.0 / 6371.0);
                float projected = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, shadowUV).a;
                float neighbour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap,
                    IN.uv + sunSlope * texelAngle * (5.0 / 6371.0)).a;
                float relief = saturate((baseAlpha - neighbour) * 2.5);
                float selfShadow = 1 - saturate((neighbour - baseAlpha)*5) * _SelfShadowStrength * dayMask;

                float ndotv = saturate(dot((float3)N, (float3)V));
                float invNdotV = max(1.0 - ndotv, 1e-4);
                float limb = pow(invNdotV, 2.5);
                float tightLimb = pow(invNdotV, 4.8);
                float sunset = smoothstep(-0.14, 0.04, ndotl) * (1 - smoothstep(.02,.22,ndotl));

                // Crisp white sunlit tops, cool atmospheric shadow tones, seamless blue-white horizon blend
                half3 shadowTint = lerp(half3(0.76, 0.85, 0.96), _BaseColor.rgb, (half)selfShadow);
                half3 tint = shadowTint + (half3)(relief * 0.08 * dayMask);
                tint = lerp(tint, _HorizonTint.rgb, (half)(limb * 0.58));
                tint = lerp(tint, half3(1.0, 0.72, 0.52), (half)(sunset * 0.34));

                half3 col = tint * sunCol * lit * selfShadow * (.76h + .24h * smoothAlpha + .22h * fine);
                // Add bright cyan-white Rayleigh limb haze so clouds melt seamlessly into the outer halo
                col += _LimbGlowColor.rgb * sunCol * (half)(tightLimb * (float)_LimbHazeStrength * dayMask);

                // Soften extreme grazing silhouette so cloud shell never forms a hard ridge over the halo
                float edgeSoften = smoothstep(0.0, 0.065, ndotv);
                half finalAlpha = (half)saturate(smoothAlpha * (float)_BaseColor.a * edgeSoften);

                // Keep moonlit cloud structure visible while letting cities shine through.
                half3 moonlight = half3(.44, .47, .54) * (.87h + .3h * relief + .45h * fine);
                // Clouds start 115 degrees from the ground map. Sample a
                // blurred footprint of the city beneath the moving cloud deck.
                float2 groundUV = IN.uv - float2(115.0/360.0 + _SpacewalkCloudDrift, 0);
                half3 ground = SAMPLE_TEXTURE2D_LOD(_NightMap, sampler_NightMap, groundUV, 3).rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    ground = LinearToSRGB(ground);
                #endif
                half reflected = max(0.h, ground.r - ground.b * .52h - .01h);
                moonlight += half3(1,.52,.21) * reflected * 1.3h;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    moonlight = SRGBToLinear(moonlight);
                #endif
                col += moonlight * (1 - dayMask);
                finalAlpha *= lerp(.63h, 1.h, dayMask);
                // Premultiply to darken the ground without another draw.
                half shadow = projected * dayMask * edgeSoften * .32h;
                return half4(col * finalAlpha, finalAlpha + shadow * (1 - finalAlpha));
            }
            ENDHLSL
        }
    }
}
