Shader "Spacewalk/PolarAurora"
{
    Properties
    {
        _Intensity ("Aurora brightness", Range(0, 3)) = 1
        _LowerColor ("Oxygen green", Color) = (0.12, 0.96, 0.61, 1)
        _UpperColor ("Upper violet", Color) = (0.55, 0.15, 0.39, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _SpacewalkAuroraActivity;

            CBUFFER_START(UnityPerMaterial)
                half4 _LowerColor, _UpperColor;
                half _Intensity;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 curtain : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // Collapse inactive arcs before rasterization.
                if (_SpacewalkAuroraActivity <= 0)
                {
                    o.positionCS = float4(0,0,0,1);
                    o.curtain = 0;
                    return o;
                }
                float a = v.uv.x;
                float t = _Time.y;
                float radius = length(v.positionOS);
                float3 n = v.positionOS / radius;
                // Bend whole field lines together, preserving their radial height.
                float bend = .006 * sin(21*a + .28*t) + .002 * sin(53*a - .49*t);
                n = normalize(n + (float3(0,1,0) - n*n.y) * bend);
                float3 p = n * radius;
                float3 view = GetVertexPositionInputs(p).positionVS;
                o.positionCS = mul(UNITY_MATRIX_P, float4(view * .0005, 1));
                float3 radial = TransformObjectToWorldDir(n);
                float sun = dot(radial, GetMainLight().direction);
                // Suppress face-on views of the thin ribbons and the far side
                // behind the limb. Only grazing, dark-sky arcs should read.
                float facing = dot(radial, GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(p)));
                float limb = 1 - smoothstep(.12, .42, abs(facing));
                float activity = .68 + .21*sin(7*a + .12*t) + .11*sin(17*a - .19*t);
                float night = 1 - smoothstep(-.16, .055, sun);
                o.curtain = float3(v.uv, activity * night * limb * _SpacewalkAuroraActivity);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float a = i.curtain.x;
                float t = _Time.y;
                float h = i.curtain.y;
                float fold = a + .006*sin(83*a + .28*t) + .002*sin(203*a - .4*t);
                float phase = fold*413 + 4*sin(37*a + t*.38) + t*.75;
                float rays = (.76 + .14*sin(phase) + .10*sin(fold*977 - t*.91)) * (.84 + .16*sin(119*fold + .6*t));
                float hem = .055 + .035*sin(11*a + .23*t) + .018*sin(38*a - .16*t);
                float base = smoothstep(hem - .05, hem + .15, h);
                float green = base * exp2(-4.6*h) * (1 - smoothstep(.5,.9,h));
                float red = smoothstep(.12,.42,h) * (1 - smoothstep(.42,1,h));
                half3 emission = _LowerColor.rgb * green + _UpperColor.rgb * (.23 * red);
                half gain = 1.28 * rays * i.curtain.z * _Intensity;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    gain *= gain;
                #endif
                return half4(emission * gain, 0);
            }
            ENDHLSL
        }
    }
}
