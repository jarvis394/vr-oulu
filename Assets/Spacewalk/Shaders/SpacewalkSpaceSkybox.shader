Shader "Spacewalk/SpaceSkybox"
{
    Properties
    {
        [Header(Starfield and Milky Way)]
        _MainTex ("Starfield Equirectangular (8K)", 2D) = "black" {}
        _Tint ("Sky Tint", Color) = (1, 1, 1, 1)
        _Exposure ("Starfield Exposure", Range(0.2, 4.0)) = 1.65
        _StarContrast ("Starfield Contrast", Range(0.5, 2.0)) = 0.92
        _Rotation ("Sky Yaw Rotation", Range(0, 360)) = 25
        _MilkyWayTilt ("Milky Way Tilt", Range(-90, 90)) = 38

        [Header(Orbital Sun)]
        _SunColor ("Sun Color", Color) = (1.0, 0.96, 0.88, 1)
        _SunSize ("Sun Disc Radius (Deg)", Range(0.2, 4.0)) = 1.05
        _SunIntensity ("Sun Brightness", Range(0.0, 4.0)) = 1.35
        _SunSpikeStrength ("Visor Sunburst Spikes", Range(0.0, 1.5)) = 0.45

        [Header(3D Lit Moon)]
        _MoonTex ("Moon Surface Albedo (8K)", 2D) = "gray" {}
        _MoonDirection ("Moon Direction (XYZ)", Vector) = (-0.32, 0.30, 0.90, 0)
        _MoonSize ("Moon Angular Radius (Deg)", Range(0.3, 6.0)) = 2.1
        _MoonBrightness ("Moon Brightness", Range(0.2, 3.0)) = 1.35
        _MoonEarthshine ("Moon Dark Side Earthshine", Range(0.0, 0.15)) = 0.032
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "SpaceSkyboxForward"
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
                float4 positionHCS : SV_POSITION;
                float3 viewDirWS   : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MoonTex); SAMPLER(sampler_MoonTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MoonTex_TexelSize;
                half4 _Tint;
                half _Exposure;
                half _StarContrast;
                float _Rotation;
                float _MilkyWayTilt;
                half4 _SunColor;
                float _SunSize;
                half _SunIntensity;
                half _SunSpikeStrength;
                float4 _MoonDirection;
                float _MoonSize;
                half _MoonBrightness;
                half _MoonEarthshine;
            CBUFFER_END

            float3 RotateY(float3 v, float deg)
            {
                float rad = radians(deg);
                float s, c;
                sincos(rad, s, c);
                return float3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
            }

            float3 RotateX(float3 v, float deg)
            {
                float rad = radians(deg);
                float s, c;
                sincos(rad, s, c);
                return float3(v.x, c * v.y - s * v.z, s * v.y + c * v.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.viewDirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 dir = normalize(IN.viewDirWS);

                // 1. Crisp 8K Equirectangular Starfield & Milky Way (seam-free mip derivatives)
                float3 starDir = RotateX(RotateY(dir, _Rotation), _MilkyWayTilt);
                float u = atan2(starDir.x, starDir.z) * (0.5 / PI) + 0.5;
                float uWrap = frac(u + 0.5);
                float v = asin(clamp(starDir.y, -1.0, 1.0)) / PI + 0.5;

                float2 dx = ddx(float2(u, v));
                float2 dy = ddy(float2(u, v));
                float2 dxW = ddx(float2(uWrap, v));
                float2 dyW = ddy(float2(uWrap, v));
                dx.x = abs(dx.x) < abs(dxW.x) ? dx.x : dxW.x;
                dy.x = abs(dy.x) < abs(dyW.x) ? dy.x : dyW.x;

                half3 skySample = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, float2(u, v), dx, dy).rgb;
                // Mobile GLES3 safe: suppress ETC2/ASTC dark-space compression noise and avoid undefined pow(0, y) in mediump
                float3 skyF = max((float3)skySample - 0.022, 0.0);
                float3 starMask = step(0.0005, skyF);
                half3 sky = (half3)(pow(max(skyF, 1e-4), (float)_StarContrast) * starMask * (float)_Exposure) * _Tint.rgb;

                // Main directional light direction (points TOWARD the Sun in Unity)
                Light mainLight = GetMainLight();
                float3 sunDir = length(mainLight.direction) > 0.001
                    ? normalize(mainLight.direction)
                    : normalize(float3(0.51, 0.56, -0.65));

                // 2. Ray-Traced 3D Lit Moon with real lunar phase & Earthshine
                float3 moonDir = length(_MoonDirection.xyz) > 0.001
                    ? normalize(_MoonDirection.xyz)
                    : normalize(float3(-0.32, 0.30, 0.90));

                float moonRad = radians(max(0.15, _MoonSize));
                float cosMoonR = cos(moonRad);
                float cosMoon = dot(dir, moonDir);
                float dirPixelRad = max(length(fwidth(dir)), 1e-5);
                float aaWidth = max(fwidth(cosMoon), 1e-5);
                float moonMask = smoothstep(cosMoonR - aaWidth, cosMoonR + aaWidth, cosMoon);

                if (moonMask > 0.001)
                {
                    float insideDisc = max(0.0, cosMoon * cosMoon - cosMoonR * cosMoonR);
                    float3 nMoon = normalize((cosMoon - sqrt(insideDisc)) * dir - moonDir);

                    // Orient the Moon so Earth's iconic near-side Maria face the astronaut
                    float3 moonFwd = -moonDir;
                    float3 refUp = abs(moonFwd.y) > 0.95 ? float3(0.0, 0.0, 1.0) : float3(0.0, 1.0, 0.0);
                    float3 moonRight = normalize(cross(refUp, moonFwd));
                    float3 moonUp = normalize(cross(moonFwd, moonRight));

                    float lx = dot(nMoon, moonRight);
                    float ly = dot(nMoon, moonUp);
                    float lz = dot(nMoon, moonFwd);

                    float uMoon = 0.5 + atan2(lx, max(lz, 1e-4)) * (0.5 / PI);
                    float vMoon = 0.5 + asin(clamp(ly, -1.0, 1.0)) / PI;
                    // Analytical mip level prevents shimmering in VR and avoids branch derivative edge artifacts
                    float moonTexelsPerPx = (0.25 / moonRad) * dirPixelRad * max(_MoonTex_TexelSize.z, 1024.0);
                    float moonMip = clamp(log2(max(moonTexelsPerPx, 1.0)) - 0.5, 0.0, 7.0);
                    half3 moonAlbedo = SAMPLE_TEXTURE2D_LOD(_MoonTex, sampler_MoonTex, float2(uMoon, vMoon), moonMip).rgb;

                    // Dusty regolith (Lommel-Seeliger) shading for realistic lunar phase & crisp terminator
                    float ndotl = dot(nMoon, sunDir);
                    float ndotv = saturate(dot(nMoon, -dir));
                    float litTerm = saturate(ndotl);
                    float lommel = (litTerm / max(0.18, litTerm + ndotv)) * 1.85;
                    float terminator = smoothstep(-0.04, 0.08, ndotl);
                    half3 sunlitMoon = moonAlbedo * mainLight.color * lommel * terminator * _MoonBrightness;
                    half3 earthshine = moonAlbedo * half3(0.45, 0.72, 1.0) * _MoonEarthshine;

                    sky = lerp(sky, sunlitMoon + earthshine, (half)moonMask);
                }

                // 3. Blazing Orbital Sun + Corona + Subtle Helmet Visor Sunburst
                float cosSun = dot(dir, sunDir);
                float sunAngle = acos(clamp(cosSun, -1.0, 1.0));
                float sunRad = radians(max(0.1, _SunSize));

                // Solar disc with limb darkening
                float rNorm = saturate(sunAngle / sunRad);
                float limbDark = sqrt(max(0.0, 1.0 - rNorm * rNorm));
                float sunDisc = smoothstep(sunRad * 1.06, sunRad * 0.88, sunAngle);
                half3 discCol = lerp(half3(1.0, 0.84, 0.58), half3(1.0, 0.99, 0.96), (half)limbDark) * (half)(sunDisc * 5.0);

                // Inner corona + wide optical bloom glare
                float innerCorona = exp(-sunAngle / (sunRad * 2.4)) * 1.9;
                float midGlow = exp(-sunAngle / (sunRad * 9.0)) * 0.42;
                float wideGlare = pow(max(saturate(cosSun), 1e-4), 18.0) * 0.14;

                // Subtle 6-point optical diffraction spikes
                float3 sunRef = abs(sunDir.y) > 0.95 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 sunRight = normalize(cross(sunRef, sunDir));
                float3 sunUp = normalize(cross(sunDir, sunRight));
                float3 perp = dir - sunDir * cosSun;
                float spikeAngle = atan2(dot(perp, sunUp), dot(perp, sunRight));
                float spikes = pow(max(abs(cos(spikeAngle * 3.0)), 1e-4), 32.0) * exp(-sunAngle / (sunRad * 7.5)) * _SunSpikeStrength;

                half3 sunTotal = (discCol + _SunColor.rgb * (half)(innerCorona + midGlow + wideGlare + spikes)) * _SunIntensity;
                sky += sunTotal;

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
