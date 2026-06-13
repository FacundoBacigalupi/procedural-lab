// Terrain coloring computed entirely inside the shader from world position + normal.
// Unlike TerrainVertexColor (which reads pre-baked vertex colours), this shader can
// be dropped onto any mesh and will automatically show the correct biome colours based
// on where each fragment sits in world space — no CPU colour baking required.
Shader "ProceduralLab/TerrainBlend"
{
    Properties
    {
        _SandColor       ("Sand Color",       Color)          = (0.85, 0.80, 0.55, 1)
        _GrassColor      ("Grass Color",      Color)          = (0.30, 0.60, 0.20, 1)
        _RockColor       ("Rock Color",       Color)          = (0.50, 0.40, 0.30, 1)
        _SnowColor       ("Snow Color",       Color)          = (0.90, 0.92, 0.95, 1)
        _HeightMin       ("Height Min",       Float)          = 0.0
        _HeightMax       ("Height Max",       Float)          = 20.0
        _SandLevel       ("Sand Level",       Range(0, 1))    = 0.18
        _GrassLevel      ("Grass Level",      Range(0, 1))    = 0.48
        _RockLevel       ("Rock Level",       Range(0, 1))    = 0.72
        _SlopeStart      ("Slope Rock Start", Range(0, 1))    = 0.50
        _SlopeEnd        ("Slope Rock End",   Range(0, 1))    = 0.70
        _BlendSharpness  ("Blend Sharpness",  Range(0.01, 0.2)) = 0.05
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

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
                float4 _SandColor;
                float4 _GrassColor;
                float4 _RockColor;
                float4 _SnowColor;
                float  _HeightMin;
                float  _HeightMax;
                float  _SandLevel;
                float  _GrassLevel;
                float  _RockLevel;
                float  _SlopeStart;
                float  _SlopeEnd;
                float  _BlendSharpness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Height normalised to [0,1] across the expected world-space range.
                float height = saturate((IN.positionWS.y - _HeightMin) / (_HeightMax - _HeightMin));

                // Slope: 0 = flat (up-facing normal), 1 = fully vertical cliff.
                float3 n     = normalize(IN.normalWS);
                float  slope = 1.0 - saturate(dot(n, float3(0, 1, 0)));

                // Smooth height transitions: each smoothstep window is 2× _BlendSharpness wide,
                // centred on the threshold.  Layers are applied bottom-up so later blends
                // override earlier ones, giving sand → grass → rock → snow with crisp edges.
                float bs = _BlendSharpness;
                float3 color = _SandColor.rgb;
                color = lerp(color, _GrassColor.rgb, smoothstep(_SandLevel  - bs, _SandLevel  + bs, height));
                color = lerp(color, _RockColor.rgb,  smoothstep(_GrassLevel - bs, _GrassLevel + bs, height));
                color = lerp(color, _SnowColor.rgb,  smoothstep(_RockLevel  - bs, _RockLevel  + bs, height));

                // Steep slopes override to rock regardless of altitude.
                color = lerp(color, _RockColor.rgb, smoothstep(_SlopeStart, _SlopeEnd, slope));

                // Lambert diffuse + constant ambient so the mesh is always visible.
                Light mainLight = GetMainLight();
                float NdotL    = saturate(dot(n, mainLight.direction));
                float3 light   = mainLight.color * NdotL + 0.25;

                return half4(color * light, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }

    FallBack "Universal Render Pipeline/Lit"
}
