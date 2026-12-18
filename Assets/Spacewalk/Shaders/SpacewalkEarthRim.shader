Shader "Spacewalk/EarthAtmosphereRim"
{
    Properties
    {
        _InnerColor ("Inner Horizon Glow", Color) = (0.74, 0.92, 1.0, 1)
        _OuterColor ("Outer Rayleigh Blue", Color) = (0.10, 0.44, 0.98, 1)
        _TwilightColor ("Terminator Twilight Tint", Color) = (0.62, 0.28, 0.12, 1)
        _PlanetRadiusRatio ("Planet-to-Atmo Radius Ratio", Range(0.85, 0.995)) = 0.9845464
        _InnerFalloff ("Inner Horizon Sharpness", Range(4.0, 24.0)) = 12.0
        _OuterFalloff ("Outer Halo Falloff", Range(1.5, 10.0)) = 3.8
        _InnerIntensity ("Inner Horizon Brightness", Range(0.0, 3.0)) = 0.95
        _OuterIntensity ("Outer Halo Brightness", Range(0.0, 3.0)) = 0.78
        _Intensity ("Master Halo Brightness", Range(0.0, 3.0)) = 1.05
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "AtmosphereHaloForward"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS     : SV_POSITION;
                float3 positionWS      : TEXCOORD0;
                float4 centerAndRadius : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _InnerColor;
                half4 _OuterColor;
                half4 _TwilightColor;
                float _PlanetRadiusRatio;
                half _InnerFalloff;
                half _OuterFalloff;
                half _InnerIntensity;
                half _OuterIntensity;
                half _Intensity;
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
                OUT.positionWS = posInputs.positionWS;

                float4x4 m = GetObjectToWorldMatrix();
                float3 centerWS = float3(m._m03, m._m13, m._m23);
                float3 axisX = float3(m._m00, m._m10, m._m20);
                // Sphere mesh has object-space radius 0.5
                float atmoRadius = length(axisX) * 0.5;
                OUT.centerAndRadius = float4(centerWS, atmoRadius);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 centerWS = IN.centerAndRadius.xyz;
                float atmoRadius = max(IN.centerAndRadius.w, 1e-3);
                float planetRadius = atmoRadius * (float)_PlanetRadiusRatio;

                // Analytical ray-sphere closest approach from camera through atmosphere shell
                float3 ro = _WorldSpaceCameraPos - centerWS;
                float3 rd = normalize(IN.positionWS - _WorldSpaceCameraPos);

                float tClosest = -dot(ro, rd);
                float bSq = max(dot(ro, ro) - tClosest * tClosest, 0.0);
                float b = sqrt(bSq);

                // Normalized radial height above Earth's limb: 0 at horizon, 1 at outer shell
                float shellThickness = max(atmoRadius - planetRadius, 1e-3);
                float h = saturate((b - planetRadius) / shellThickness);
                // Safety mask: ensure halo only glows outside Earth's limb and never washes over the disc
                float limbOnlyMask = smoothstep(planetRadius * 0.992, planetRadius * 0.999, b);

                // Two-layer exponential Rayleigh optical depth (dense cyan-white horizon + smooth royal blue upper scatter)
                float innerBand = exp(-h * (float)_InnerFalloff);
                float outerBand = exp(-h * (float)_OuterFalloff * .78);
                // Smoothly vanish before outer mesh boundary so there is never a hard silhouette edge
                float outerFade = (1 - smoothstep(.60, 1.0, h)) * limbOnlyMask;

                // Sun illumination at the limb's closest-approach normal
                float3 limbPos = ro + rd * max(tClosest, 0.0);
                float3 Nlimb = normalize(limbPos + float3(0.0, 1e-5, 0.0));
                Light mainLight = GetMainLight();
                float3 L = normalize((float3)mainLight.direction);
                float ndotl = dot(Nlimb, L);

                float dayMask = smoothstep(-0.30, 0.24, ndotl);
                float twilight = smoothstep(-0.26, -0.03, ndotl) * (1 - smoothstep(-.02, .18, ndotl));

                // Subtle Mie forward-scattering boost when looking toward the sun
                float sunAlign = saturate(dot(rd, L));
                float mieBoost = 1.0 + pow(max(sunAlign, 1e-4), 6.0) * 0.30;

                // Normalize sun color so high directional light intensity doesn't clip the halo to flat white
                half3 sunCol = mainLight.color / max(max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b)), 1.0h);

                half3 scatterCol =
                    _OuterColor.rgb * (half)(outerBand * (float)_OuterIntensity) +
                    _InnerColor.rgb * (half)(innerBand * (float)_InnerIntensity) +
                    _TwilightColor.rgb * (half)(twilight * innerBand * 1.8);

                half3 finalCol = scatterCol * sunCol * (half)(outerFade * dayMask * mieBoost * (float)_Intensity * 0.78);
                half3 airglow = half3(.055, .27, .52);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    airglow = SRGBToLinear(airglow);
                #endif
                finalCol += airglow * (half)(outerBand * outerFade * (1 - dayMask));
                // Looking into sunrise, a tangent ray crosses a much longer
                // sunlit column than a ray pointed down at the night side.
                float forward = pow(sunAlign, 7);
                float sunrise = forward * exp2(-52 * ndotl * ndotl);
                float core = exp2(-5.3 * h * h);
                // Feather the upper airglow into space. Warm light follows the
                // sun-facing twilight arc instead of outlining the entire planet.
                float altitude = h - .66;
                float veil = exp2(-15 * altitude * altitude);
                half3 band = lerp(half3(.016,.047,.068), half3(.16,.085,.045), twilight * sunAlign);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    band = SRGBToLinear(band);
                #endif
                finalCol += (half3(1.7,1.93,2.4) * core * sunrise
                    + band * veil * (1 - dayMask)) * (outerFade * _Intensity);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
}
