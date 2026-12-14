Shader "Spacewalk/EarthRealistic"
{
    Properties
    {
        _BaseMap ("Earth Day Albedo", 2D) = "white" {}
        _SpecMap ("Ocean Specular Mask", 2D) = "black" {}
        _BumpMap ("Terrain Normal Map", 2D) = "bump" {}
        _BumpScale ("Terrain Relief Strength", Range(0, 2.5)) = 0.42
        _NightMap ("Earth Night City Lights", 2D) = "black" {}
        _NightStrength ("City Lights Intensity", Range(0, 4)) = 1.65
        _HorizonColor ("Rayleigh Limb Blue", Color) = (0.28, 0.64, 1.0, 1)
        _LimbRimColor ("Horizon Ice-Cyan Glow", Color) = (0.74, 0.92, 1.0, 1)
        _OceanTint ("Ocean Vibrance Tint", Color) = (0.98, 1.02, 1.08, 1)
        _SpecPower ("Ocean Glint Sharpness", Range(8, 128)) = 44
        _SpecStrength ("Ocean Glint Strength", Range(0, 2)) = 0.58
        _HazeStrength ("Surface Atmospheric Haze", Range(0, 1.5)) = 0.92
        _HazePower ("Haze Falloff Power", Range(1.2, 6.0)) = 2.35
        _LimbRimStrength ("Horizon Rim Brightness", Range(0, 2.0)) = 0.85
        _NightAmbient ("Night Side Ambient", Range(0, 0.1)) = 0.010
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "EarthRealisticForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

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
                float3 tangentWS   : TEXCOORD2;
                float3 bitangentWS : TEXCOORD3;
                float3 viewDirWS   : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SpecMap);  SAMPLER(sampler_SpecMap);
            TEXTURE2D(_BumpMap);  SAMPLER(sampler_BumpMap);
            TEXTURE2D(_NightMap); SAMPLER(sampler_NightMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _HorizonColor;
                half4 _LimbRimColor;
                half4 _OceanTint;
                half _BumpScale;
                half _NightStrength;
                half _SpecPower;
                half _SpecStrength;
                half _HazeStrength;
                half _HazePower;
                half _LimbRimStrength;
                half _NightAmbient;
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

                // Analytical spherical tangent frame for equirectangular normal maps
                float3 nOS = normalize(IN.normalOS);
                float3 tOS = float3(nOS.z, 0.0, -nOS.x);
                float tLenSq = dot(tOS, tOS);
                tOS = tLenSq > 1e-6 ? (tOS * rsqrt(tLenSq)) : float3(1.0, 0.0, 0.0);
                float3 bOS = normalize(cross(nOS, tOS));

                OUT.normalWS    = TransformObjectToWorldNormal(nOS);
                OUT.tangentWS   = TransformObjectToWorldDir(-tOS);
                OUT.bitangentWS = TransformObjectToWorldDir(bOS);
                OUT.viewDirWS   = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half3 Ngeo = normalize(IN.normalWS);
                half3 T = normalize(IN.tangentWS);
                half3 B = normalize(IN.bitangentWS);
                half3 V = normalize(IN.viewDirWS);
                Light sun = GetMainLight();
                half3 L = normalize(sun.direction);
                // Keep orbital sunlight crisp without clipping oceans/continents to white under high directional intensity
                half3 sunCol = sun.color / max(max(sun.color.r, max(sun.color.g, sun.color.b)), 1.0h) * 1.15h;

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb * _OceanTint.rgb;
                half oceanMask = smoothstep(0.15h, 0.85h, SAMPLE_TEXTURE2D(_SpecMap, sampler_SpecMap, IN.uv).r);

                // Smooth terrain relief on land; keep oceans glass-smooth and fade bump near grazing limb
                float ndotv = saturate(dot((float3)Ngeo, (float3)V));
                half landMask = saturate(1.0h - oceanMask);
                half bumpFade = (half)smoothstep(0.08, 0.35, ndotv);
                half3 tsNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale * landMask * bumpFade);
                half3 N = normalize(tsNormal.x * T + tsNormal.y * B + tsNormal.z * Ngeo);

                // Smooth orbital day/night terminator
                float ndotlGeo = dot((float3)Ngeo, (float3)L);
                float ndotlDetail = dot((float3)N, (float3)L);
                float dayMask = smoothstep(-0.14, 0.24, ndotlGeo);
                float diffuse = max((float)_NightAmbient, saturate(ndotlDetail) * 0.93 + dayMask * 0.09);

                // Smooth ocean sun glint (crisp highlight + soft broad ocean sheen)
                float3 H = normalize((float3)L + (float3)V);
                float ndoth = saturate(dot((float3)Ngeo, H));
                float specSharp = pow(max(ndoth, 1e-4), (float)_SpecPower) * step(0.01, ndoth);
                float specBroad = pow(max(ndoth, 1e-4), 10.0) * 0.16;
                float spec = (specSharp + specBroad) * (float)oceanMask * (float)_SpecStrength * dayMask;

                // Two-stage Rayleigh atmospheric scattering:
                // 1) Rich orbital cerulean nadir-to-limb scatter across oceans & land
                // 2) Bright pale ice-cyan horizon glow matching the outer atmosphere halo seamlessly
                float invNdotV = max(1.0 - ndotv, 1e-4);
                float broadFresnel = pow(invNdotV, (float)_HazePower);
                float tightLimb = pow(invNdotV, 5.2);

                half3 nadirOceanScatter = half3(0.042, 0.083, 0.145) * oceanMask * (half)(dayMask * 0.78);
                half3 broadScatter = _HorizonColor.rgb * (half)(broadFresnel * (float)_HazeStrength * 0.56 * dayMask);
                half3 limbGlow = _LimbRimColor.rgb * (half)(tightLimb * (float)_LimbRimStrength * dayMask);

                // Aerial perspective: blend surface softly toward atmospheric haze right at the grazing horizon
                half3 surfaceLit = albedo * sunCol * (half)diffuse + nadirOceanScatter + sunCol * (half)spec;
                float horizonFog = saturate(broadFresnel * 0.65 * dayMask);
                half3 atmosSurface = lerp(surfaceLit, _HorizonColor.rgb * sunCol * 0.85h, (half)horizonFog);

                // Subtle warm sunset glow along the day/night terminator
                float terminatorBand = smoothstep(-0.16, 0.04, ndotlGeo) * smoothstep(0.24, 0.02, ndotlGeo);
                half3 terminatorGlow = half3(0.92, 0.40, 0.15) * (half)(terminatorBand * 0.11);

                // Separate the warm light signal from the blue Black Marble background.
                // Work in display values so the threshold is consistent on both render paths.
                half3 night = SAMPLE_TEXTURE2D(_NightMap, sampler_NightMap, IN.uv).rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    night = LinearToSRGB(night);
                #endif
                half darkness = 1 - smoothstep(-0.26, 0.06, ndotlGeo);
                half signal = max(0.h, night.r - night.b * .43h - .007h) * _NightStrength;
                half lights = signal / (1.h + .56h * signal);
                half3 cities = half3(1, .62, .23) * lights + half3(0, .16, .21) * lights * lights;
                half3 moonlit = lerp(half3(.055,.105,.19), half3(.024,.075,.165), oceanMask);
                moonlit += night.b * half3(.22,.32,.50) + broadFresnel * half3(.025,.075,.16);
                half3 nightColor = moonlit + cities;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    nightColor = SRGBToLinear(nightColor);
                #endif
                half3 finalCol = atmosSurface + broadScatter * .12h + limbGlow * .37h
                    + terminatorGlow + nightColor * darkness;
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
}
