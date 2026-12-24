Shader "GravityPuzzle/UI Screen Iris"
{
    // UI sprite with a round hole around the screen centre. _ScreenIrisRadius
    // is global (0 = no hole, 1 = reaches the corners), so every image of the
    // loading cover is cut by the same circle.
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        _EdgeSoftness("Edge Softness", Range(0.0005, 0.05)) = 0.003
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screenPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float _EdgeSoftness;
            float _ScreenIrisRadius;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.screenPosition = ComputeScreenPos(output.vertex);
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                fixed4 color = (tex2D(_MainTex, input.uv) + _TextureSampleAdd) * input.color;
                float2 fromCentre = (input.screenPosition.xy / input.screenPosition.w - 0.5) * _ScreenParams.xy;
                float distance01 = length(fromCentre) / (0.5 * length(_ScreenParams.xy));
                // The soft edge lies inside the hole, so radius 0 covers everything.
                color.a *= smoothstep(_ScreenIrisRadius - _EdgeSoftness, _ScreenIrisRadius, distance01);
                return color;
            }
            ENDCG
        }
    }
}
