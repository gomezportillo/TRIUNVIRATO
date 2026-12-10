Shader "TRIUNVIRATO/Masked Map Motion"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _MaskTex ("Motion Mask", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        _MotionAmount ("Motion Amount (UV)", Range(0, 0.01)) = 0.0018
        _MotionSpeed ("Motion Speed", Range(0, 2)) = 0.35
        _MaskThreshold ("Mask Threshold", Range(0, 1)) = 0.5
        _MaskFeather ("Mask Edge Feather", Range(0.01, 0.4)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _MotionAmount;
                float _MotionSpeed;
                float _MaskThreshold;
                float _MaskFeather;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = CommonUnlitVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float maskValue = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).r;
                float feather = max(_MaskFeather, fwidth(maskValue) * 1.5);
                half maskedArea = 1.0h - smoothstep(_MaskThreshold - feather, _MaskThreshold + feather, maskValue);

                float phase = _Time.y * _MotionSpeed;
                float2 drift = float2(sin(phase), cos(phase * 0.83)) * (_MotionAmount * maskedArea);
                half4 stillColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 movedColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + drift);
                half4 color = lerp(stillColor, movedColor, maskedArea);
                return color * input.color;
            }
            ENDHLSL
        }
    }
}
