Shader "SketchLand/TerrainTexture"
{
    Properties
    {
        _MainTex ("Repeating Texture", 2D) = "white" {}
        _LayerTint ("Layer Tint", Color) = (1,1,1,1)
        [HideInInspector] _TerrainSurface ("Foreground Terrain", Float) = 1
        [HideInInspector] _WaterMask ("Solid foreground", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Stencil
        {
            Ref 1
            WriteMask [_WaterMask]
            Pass Replace
        }

        Pass
        {
            CGPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            #include "UnityCG.cginc"
            #include "WorldLighting.cginc"

            sampler2D _MainTex;
            float4 _LayerTint;
            float _TerrainSurface;

            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 worldPosition : TEXCOORD2;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.worldPosition = mul(unity_ObjectToWorld, input.position).xy;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, input.uv) * input.color * _LayerTint;
                color.rgb *= _TerrainSurface > 0.5
                    ? SampleTerrainLight(input.worldPosition)
                    : SampleWorldLight(input.worldPosition);
                return color;
            }

            ENDCG
        }
    }
}
