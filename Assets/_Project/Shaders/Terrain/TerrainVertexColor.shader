Shader "ProceduralLab/TerrainVertexColor"
{
    // Displays vertex colors with simple diffuse lighting.
    // Used by Generated Terrain (Phase 2+) so height-based colors are visible
    // without needing a separate texture atlas.
    Properties
    {
        _AmbientStrength ("Ambient Strength", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderType"      = "Opaque"
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Geometry"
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

            CBUFFER_START(UnityPerMaterial)
                float _AmbientStrength;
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
                float3 normalWS    : TEXCOORD0;
                float4 color       : COLOR;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color       = IN.color;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                // Simple Lambert diffuse so hills and valleys read clearly.
                Light  mainLight = GetMainLight();
                float  NdotL     = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                float3 lighting  = mainLight.color * NdotL + _AmbientStrength;
                return half4(IN.color.rgb * lighting, 1.0);
            }
            ENDHLSL
        }

        // Shadow casting pass so the terrain casts shadows onto itself.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
