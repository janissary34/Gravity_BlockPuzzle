Shader "GravityPuzzle/Toy Block"
{
    // Solid toys made of blocks. The 2D renderer has no 3D lights, so the light is part of
    // the shader and stays fixed to the view while the toy turns. Colours come from the
    // mesh's vertex colours, the bevel of each block from its face UV.
    Properties
    {
        _LightDirection("Direction To Light (View)", Vector) = (-.45, .8, .75, 0)
        _Ambient("Ambient", Range(0, 1)) = .42
        _Bevel("Bevel Width", Range(.01, .5)) = .16
        _BevelStrength("Bevel Strength", Range(0, 1)) = .55
        _Gap("Gap Darkness", Range(0, 1)) = .28
        _Gloss("Gloss", Range(0, 1)) = .16
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Cull Back
        ZWrite On
        ZTest LEqual

        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LightDirection;
                half _Ambient;
                half _Bevel;
                half _BevelStrength;
                half _Gap;
                half _Gloss;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
                float2 uv : TEXCOORD0;
                half3 normalVS : TEXCOORD1;
                half3 rightVS : TEXCOORD2;
                half3 upVS : TEXCOORD3;
                float3 positionVS : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionVS = TransformWorldToView(positionWS);
                output.positionCS = TransformWorldToHClip(positionWS);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 rightWS = TransformObjectToWorldDir(input.tangentOS.xyz);
                output.normalVS = TransformWorldToViewDir(normalWS, true);
                output.rightVS = TransformWorldToViewDir(rightWS, true);
                output.upVS = TransformWorldToViewDir(cross(normalWS, rightWS), true);
                output.uv = input.uv;
                // Mesh colours are not converted for the linear colour space.
                output.color = SRGBToLinear(input.color.rgb);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 side = input.uv * 2 - 1;
                float2 edge = smoothstep(1 - 2 * _Bevel, 1, abs(side));
                // A block of only a few pixels would flicker, so its bevel fades out.
                half detail = saturate(1.5 - 5 * max(fwidth(input.uv.x), fwidth(input.uv.y)));
                float2 bend = edge * sign(side) * _BevelStrength * detail;
                half3 normal = normalize(input.normalVS + input.rightVS * bend.x + input.upVS * bend.y);
                half3 light = normalize(_LightDirection.xyz);
                half3 view = normalize(-input.positionVS);

                half diffuse = lerp(_Ambient, 1, saturate(dot(normal, light) * .75 + .25));
                half gloss = pow(saturate(dot(normal, normalize(light + view))), 24) * _Gloss;
                half gap = 1 - _Gap * detail * smoothstep(.9, 1, max(abs(side.x), abs(side.y)));
                return half4(input.color * diffuse * gap + gloss, 1);
            }
            ENDHLSL
        }
    }
}
