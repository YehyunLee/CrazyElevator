// A solid ink edge around passengers so they read clearly against busy world backdrops.
// The back faces are pushed out along their normals by a fixed number of screen pixels,
// so the edge stays visible however small the passenger is on screen.
Shader "Crazy Elevator/Passenger Outline"
{
    Properties
    {
        _OutlineColor ("Outline color", Color) = (0.11,0.13,0.19,1)
        _OutlinePixels ("Width at 1080p (pixels)", Range(0,8)) = 4.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlinePixels;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float fog : TEXCOORD0; };
            Varyings vert(Attributes input)
            {
                Varyings o;
                float4 position = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalCS = TransformWorldToHClipDir(TransformObjectToWorldNormal(input.normalOS));
                float2 direction = normalCS.xy;
                if (dot(direction, direction) > 1e-8)
                {
                    float pixels = max(1.5, _OutlinePixels * _ScreenParams.y / 1080.0);
                    position.xy += normalize(direction) * pixels * 2.0 / _ScreenParams.xy * position.w;
                }
                o.positionCS = position;
                o.fog = ComputeFogFactor(position.z);
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                return half4(MixFog(_OutlineColor.rgb, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
