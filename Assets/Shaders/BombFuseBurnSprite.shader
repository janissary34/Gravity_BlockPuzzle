Shader "GravityPuzzle/Bomb Fuse Burn Sprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _Color ("Tint", Color) = (1,1,1,1)
        _BurnProgress ("Burn Progress", Range(0, 1)) = 0
        _IsBurning ("Is Burning", Range(0, 1)) = 0
        _CharWidth ("Char Width", Range(0.01, 0.25)) = 0.085
        _EmberWidth ("Ember Width", Range(0.005, 0.12)) = 0.04
        _EmberColor ("Ember Color", Color) = (1, 0.42, 0.06, 1)
        _CoreEmberColor ("Core Ember Color", Color) = (1, 0.96, 0.65, 1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _BurnProgress;
                float _IsBurning;
                float _CharWidth;
                float _EmberWidth;
                float4 _EmberColor;
                float4 _CoreEmberColor;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                clip(tex.a - .003);

                float burnCutoff = saturate(1.0 - saturate(_BurnProgress) * 0.96);
                float edgeJitter = _IsBurning > 0.5
                    ? 0.006 * sin(input.uv.y * 32.0 + _Time.y * 22.0)
                    : 0.0;
                float distToEdge = (burnCutoff + edgeJitter) - input.uv.x;
                clip(distToEdge);

                if (_IsBurning > 0.5)
                {
                    float charAmount = smoothstep(_CharWidth, 0.0, distToEdge);
                    half3 charred = lerp(tex.rgb, half3(0.11, 0.06, 0.04), (half)(charAmount * 0.85));

                    float emberBand = smoothstep(_EmberWidth, 0.0, distToEdge);
                    float coreBand = smoothstep(_EmberWidth * 0.45, 0.0, distToEdge);
                    float flicker = 0.88 + 0.12 * sin(_Time.y * 26.0 + input.uv.y * 12.0);
                    half3 emberMix = lerp(charred, _EmberColor.rgb * (half)flicker, (half)emberBand);
                    tex.rgb = lerp(emberMix, _CoreEmberColor.rgb, (half)(coreBand * 0.9));
                }

                return tex;
            }
            ENDHLSL
        }
    }
}
