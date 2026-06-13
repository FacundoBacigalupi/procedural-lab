Shader "ProceduralLab/TerrainVertexColor"
{
    // Displays biome vertex colors with simple diffuse lighting.
    // Optionally multiplies a tiling detail texture sampled from world XZ coordinates.
    // DetailStrength = 0 → pure vertex color (original behavior).
    // DetailStrength > 0 → detail texture tints the biome colors (detail * 2 so 50% gray = neutral).
    Properties
    {
        _AmbientStrength ("Ambient Strength",           Range(0, 1))    = 0.25

        [Header(Detail Texture)]
        [NoScaleOffset]
        _DetailTex       ("Detail Texture (optional)",  2D)             = "white" {}
        _DetailScale     ("Detail Scale (world units)", Range(0.01, 200)) = 10.0
        _DetailStrength  ("Detail Blend",               Range(0, 1))    = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"     = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue"          = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex   Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);

            CBUFFER_START(UnityPerMaterial)
                float _AmbientStrength;
                float _DetailScale;
                float _DetailStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float4 color       : COLOR;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionWS  = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color       = IN.color;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                // Detail texture sampled from top-down world XZ projection.
                // detail * 2 remaps: 0.5 gray = neutral (no change), darker = darken, lighter = brighten.
                float2 uv     = IN.positionWS.xz / _DetailScale;
                float3 detail = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv).rgb * 2.0;
                float3 albedo = lerp(IN.color.rgb, IN.color.rgb * detail, _DetailStrength);

                Light  mainLight = GetMainLight();
                float  NdotL     = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                float3 lighting  = mainLight.color * NdotL + _AmbientStrength;
                return half4(albedo * lighting, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
