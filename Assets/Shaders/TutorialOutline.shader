// 新手教程描边高亮：URP unlit，边缘光 + ZTest Always（可透视穿墙）。
// 用于卧室门 / 灯开关 / 案件简述卡片的引导高亮。
Shader "Game/TutorialOutline"
{
    Properties
    {
        _Color ("Color", Color) = (0.35, 1.0, 0.65, 1)
        _Power ("Fresnel Power", Range(0.5, 8)) = 3
        _Strength ("Strength", Range(0.1, 4)) = 1.6
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+100"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        Pass
        {
            Name "Outline"
            Blend SrcAlpha One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Power;
                float _Strength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
            };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float ndv = abs(dot(
                    normalize(input.normalWS),
                    normalize(input.viewDirWS)));
                float fresnel = pow(1.0 - saturate(ndv), _Power);
                return half4(
                    _Color.rgb * _Strength * fresnel,
                    saturate(fresnel));
            }
            ENDHLSL
        }
    }
}
