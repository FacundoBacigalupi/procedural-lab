Shader "ProceduralLab/ProceduralWater"
{
    Properties
    {
        _ShallowColor    ("Shallow Color",     Color)          = (0.20, 0.60, 0.80, 0.55)
        _DeepColor       ("Deep Color",        Color)          = (0.04, 0.18, 0.50, 0.90)
        _FoamColor       ("Foam Color",        Color)          = (0.85, 0.93, 1.00, 1.00)
        _WaveSpeed       ("Wave Speed",        Range(0, 2))    = 0.30
        _WaveScale       ("Wave Scale",        Range(1, 20))   = 6.0
        _FoamThreshold   ("Foam Threshold",    Range(0, 1))    = 0.72
        _FresnelPower    ("Fresnel Power",     Range(0.5, 5))  = 2.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"     = "Transparent"
            "Queue"          = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FoamColor;
                float  _WaveSpeed;
                float  _WaveScale;
                float  _FoamThreshold;
                float  _FresnelPower;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv         = IN.uv;
                return OUT;
            }

            // Two-layer wave pattern.
            // Each layer scrolls in a different direction; their interference
            // creates an organic cresting-wave appearance without a noise texture.
            float WavePattern(float2 uv, float time)
            {
                float2 uv1 = uv + float2( time * _WaveSpeed,        time * _WaveSpeed * 0.70);
                float2 uv2 = uv + float2(-time * _WaveSpeed * 0.55, time * _WaveSpeed * 0.40);

                float w1 = sin(uv1.x * _WaveScale + sin(uv1.y * _WaveScale * 0.70)) * 0.5 + 0.5;
                float w2 = sin(uv2.y * _WaveScale + cos(uv2.x * _WaveScale * 1.30)) * 0.5 + 0.5;
                return w1 * 0.6 + w2 * 0.4;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float wave = WavePattern(IN.uv, _Time.y);

                // Fresnel: at grazing view angles NdotV → 0 → fresnel → 1 → deep colour.
                float3 viewDir = normalize(_WorldSpaceCameraPos - IN.positionWS);
                float  NdotV   = saturate(dot(normalize(IN.normalWS), viewDir));
                float  fresnel = pow(1.0 - NdotV, _FresnelPower);

                float3 color = lerp(_ShallowColor.rgb, _DeepColor.rgb, fresnel);

                // Bright foam where wave crests exceed the threshold.
                float foam = smoothstep(_FoamThreshold, 1.0, wave);
                color = lerp(color, _FoamColor.rgb, foam * 0.55);

                float alpha = lerp(_ShallowColor.a, _DeepColor.a, fresnel);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
