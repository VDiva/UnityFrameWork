Shader "UI/WindmillGuide"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ViewSize ("View width / height", Vector) = (750,1624,0,0)
        _Target ("Target XY / half size", Vector) = (4,-275,100,100)
        _Player ("Player XY / radius (0 disables)", Vector) = (0,0,84,0)
        _Shape ("Corner / target feather / player feather", Vector) = (100,44,90,0)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 canvasPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color, _TextureSampleAdd;
            float4 _ViewSize, _Target, _Player, _Shape, _ClipRect;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.canvasPosition = v.vertex.xy;
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Vieww has no sprite. Its 0..1 UVs stay local even when the Canvas batches UI.
                float2 p = (i.uv - 0.5) * _ViewSize.xy;
                float radius = clamp(_Shape.x, 0.0, min(_Target.z, _Target.w));
                float2 q = abs(p - _Target.xy) - _Target.zw + radius;
                float outerDistance = length(max(q, 0.0)) - radius;
                float shade = smoothstep(0.0, max(_Shape.y, 0.001), outerDistance);
                if (_Player.z > 0.0)
                {
                    float playerDistance = length(p - _Player.xy) - _Player.z;
                    shade = min(shade, smoothstep(0.0, max(_Shape.z, 0.001), playerDistance));
                }

                fixed4 color = (tex2D(_MainTex, i.uv) + _TextureSampleAdd) * i.color;
                color.a *= shade;
                #ifdef UNITY_UI_CLIP_RECT
                    color.a *= UnityGet2DClipping(i.canvasPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - 0.001);
                #endif
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
