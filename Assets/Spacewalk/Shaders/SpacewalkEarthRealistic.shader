Shader "Spacewalk/EarthRealistic"
{
    Properties
    {
        [NoScaleOffset] _DetailMap ("Ridges / Weather / Lights", 2D) = "gray" {}
        _BaseMap ("Earth Day Albedo", 2D) = "white" {}
        [Normal] _NormalMap ("Terrain relief", 2D) = "bump" {}
        _WaterMap ("Water mask", 2D) = "black" {}
        _Relief ("Relief strength", Range(0, 6)) = 3.4
        _Glint ("Ocean sun glitter", Range(0, 2)) = 0.85
        _NightMap ("Earth Night City Lights", 2D) = "black" {}
        _NightStrength ("City Lights Intensity", Range(0, 4)) = 1.65
        _HorizonColor ("Rayleigh Limb Blue", Color) = (0.28, 0.64, 1.0, 1)
        _LimbRimColor ("Horizon Ice-Cyan Glow", Color) = (0.74, 0.92, 1.0, 1)
        _OceanTint ("Ocean Vibrance Tint", Color) = (0.98, 1.02, 1.08, 1)
        _HazeStrength ("Surface Atmospheric Haze", Range(0, 1.5)) = 0.92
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
                float3 viewDirWS   : TEXCOORD2;
                float3 eastWS : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NightMap); SAMPLER(sampler_NightMap);

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_WaterMap); SAMPLER(sampler_WaterMap);

            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _HorizonColor;
                half4 _LimbRimColor;
                half4 _OceanTint;
                half _Relief, _Glint;
                half _NightStrength;
                half _HazeStrength;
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

                float longitude = (OUT.uv.x - .5) * TWO_PI;
                OUT.eastWS = TransformObjectToWorldDir(float3(-sin(longitude), 0, cos(longitude)));
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS   = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half3 normalWS = normalize(IN.normalWS);
                half3 viewWS = normalize(IN.viewDirWS);
                half3 L = GetMainLight().direction;
                half ndotlGeo = dot(normalWS, L);
                half dayMask = smoothstep(-.105h, .19h, ndotlGeo);
                half water = SAMPLE_TEXTURE2D(_WaterMap, sampler_WaterMap, IN.uv).r;
                half3 relief = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv));
                half3 east = normalize(IN.eastWS);
                half3 north = cross(east, normalWS);
                float2 detailUV = IN.uv * float2(112,56);
                half3 detail = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV).rgb;
                half rugged = saturate(length(relief.xy) * 9);
                // Combine the mapped slopes with the gradient of finer ridges.
                // This keeps small sun-facing edges and shadowed valleys paired.
                half2 adjacent = half2(
                    SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV + float2(.001,0)).r,
                    SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV + float2(0,.001)).r);
                half2 slope = relief.xy + (detail.r - adjacent) * (.065h + .37h * rugged);
                half3 terrain = normalize(normalWS + (east * slope.x + north * slope.y)
                    * (_Relief * (1 - water)));
                half diffuse = saturate(dot(terrain, L)) * .88h + .12h;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    diffuse = sqrt(diffuse);
                #endif
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                // Keep geographic detail in the NASA maps. Break up magnified texels
                // only over land, with stronger ridges where the relief is steep.

                half ridge = (detail.r - .5h) * (.17h + .63h * rugged);
                half3 sea = half3(.095,.215,.40) * _OceanTint.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    sea = SRGBToLinear(sea);
                #endif
                // Suppress seams between the source's near-black offshore tiles.
                half coast = smoothstep(.08h,.26h,albedo.g);
                albedo = albedo * (1.14h + ridge * (1 - water)) * lerp(1.h,coast,water) + sea * water;
                half3 surface = albedo * max(_NightAmbient, diffuse * dayMask);

                // Two lobe widths approximate the sun path across wave facets.
                float reflection = saturate(dot(reflect(-viewWS, normalWS), L));
                float glitter = pow(reflection, 85) + .25 * pow(reflection, 12);
                half grazing = 1.0h - saturate(dot(normalWS, viewWS));
                surface += half3(1,.92,.78) * (water * dayMask * _Glint * glitter * (.35 + grazing*grazing));
                surface *= lerp(half3(1,.56,.31), half3(1,1,1), smoothstep(-.08,.24,ndotlGeo));
                half haze = grazing * grazing;
                half3 horizon = _HorizonColor.rgb * (haze * _HazeStrength * 0.56h)
                    + _LimbRimColor.rgb * (haze * haze * grazing * _LimbRimStrength * 0.37h);

                half twilight = smoothstep(-.34,.04,ndotlGeo);
                half forward = saturate(dot(-viewWS,L));
                half3 dawn = half3(.17,.34,.68) * twilight * forward * forward * grazing;
                half3 daylight = surface + horizon * dayMask + dawn;
                float2 uvDx = ddx(IN.uv);
                float2 uvDy = ddy(IN.uv);
                UNITY_BRANCH if (ndotlGeo >= .035h)
                    return half4(daylight, 1);

                // Separate the warm light signal from the blue Black Marble background.
                // Work in display values so the threshold is consistent on both render paths.
                half3 night = SAMPLE_TEXTURE2D_GRAD(_NightMap, sampler_NightMap, IN.uv, uvDx, uvDy).rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    night = LinearToSRGB(night);
                #endif
                half darkness = 1 - smoothstep(-.19, .035, ndotlGeo);
                // The lower mip models light scattered above urban clusters.
                half3 spread = SAMPLE_TEXTURE2D_LOD(_NightMap, sampler_NightMap, IN.uv, 3).rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    spread = LinearToSRGB(spread);
                #endif
                half halo = max(0.h, spread.r - spread.b * .52h - .01h);
                half signal = max(0.h, night.r - night.b * .43h - .007h) * _NightStrength;
                // Resolve individual emitters nearby, integrating back to the
                // regional radiance as their footprint drops below a pixel.
                float2 tile = float2(40,20);
                float2 footprint = (abs(uvDx) + abs(uvDy)) * tile * 1024;
                half lamp = SAMPLE_TEXTURE2D_GRAD(_DetailMap, sampler_DetailMap, IN.uv * tile, uvDx * tile, uvDy * tile).b;
                half district = SAMPLE_TEXTURE2D_GRAD(_DetailMap, sampler_DetailMap,
                    IN.uv * float2(12,6), uvDx * float2(12,6), uvDy * float2(12,6)).b;
                half farField = smoothstep(.8, 4.5, max(footprint.x,footprint.y));
                half points = max(0.h, lamp - .23h);
                half energy = lerp(.03h + points * points * 18.h, .24h, farField)
                    + district * district * 1.8h;
                half lights = min(1.7h, (signal + .28h * saturate(signal * 4)) * energy * (1 - water));
                half3 cities = half3(1,.54,.16) * lights + half3(.06,.18,.38) * lights * lights
                    + half3(1,.48,.19) * halo * .23h;
                // Low, cool fill reveals the same mountain slopes after sunset.
                half moon = saturate(.48h + dot(terrain - normalWS, half3(.76,.38,-.53)));
                half3 moonlit = half3(.012,.029,.061) + night.b * half3(.15,.21,.31)
                    + albedo * half3(.19,.235,.32) * moon + haze * half3(.035,.075,.16);
                half3 nightColor = moonlit + cities;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    nightColor = SRGBToLinear(nightColor);
                #endif
                half3 finalCol = daylight + nightColor * darkness;
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
}
