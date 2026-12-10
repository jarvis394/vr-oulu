Shader "Spacewalk/AlertVignette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 0.14, 0.18, 1)
        _VrLensMode ("VR Lens Mode (0=Desktop Screen, 1=VR Lens)", Float) = 0
        _InnerRadius ("Inner Clear Radius", Range(0.1, 0.95)) = 0.56
        _OuterRadius ("Outer Edge Radius", Range(0.5, 1.35)) = 1.00
        _Falloff ("Edge Falloff Power", Range(0.5, 4.0)) = 1.55
    }
    SubShader
    {
        Tags
        {
            "Queue"="Overlay+1"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex    : SV_POSITION;
                fixed4 color     : COLOR;
                float4 screenPos : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float _VrLensMode;
            float _InnerRadius;
            float _OuterRadius;
            float _Falloff;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.screenPos = ComputeScreenPos(OUT.vertex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // Per-eye normalized viewport coordinates in [-1, +1] x [-1, +1]
                // In Cardboard multi-pass VR, each eye renders to its own eye texture so (0,0)
                // is the exact optical center of each lens with zero stereo parallax shift.
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float2 p = screenUV * 2.0 - 1.0;
                float2 q = abs(p);

                // Desktop mode: smooth rounded-screen radial contour following screen dimensions
                float rScreenSuper = pow(pow(q.x, 4.0) + pow(q.y, 4.0), 0.25);
                float rScreenEllipse = length(p);
                float rDesktop = lerp(rScreenEllipse * 0.85, rScreenSuper, 0.72);

                // VR mode: circular/squircle lens contour matching Cardboard barrel-distorted eye lens
                // Slightly tighter outer radius (~0.94) so the crimson rim glows cleanly inside the lens border
                float rVrLens = pow(pow(q.x, 2.4) + pow(q.y, 2.4), 1.0 / 2.4);

                float dist = lerp(rDesktop, rVrLens, saturate(_VrLensMode));
                float innerR = lerp(_InnerRadius, _InnerRadius * 0.92, saturate(_VrLensMode));
                float outerR = lerp(_OuterRadius, _OuterRadius * 0.94, saturate(_VrLensMode));

                float edge = smoothstep(innerR, max(outerR, innerR + 0.01), dist);
                float vignette = pow(saturate(edge), _Falloff);

                return fixed4(IN.color.rgb, IN.color.a * vignette);
            }
            ENDCG
        }
    }
}
