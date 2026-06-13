// Terrain coloring from world position + normal.
// Each layer (sand, grass, rock, snow) can have its own texture sampled with
// triplanar projection, which eliminates UV-stretch on vertical cliffs.
// Without textures assigned the shader falls back to plain tint colours.
Shader "ProceduralLab/TerrainBlend"
{
    Properties
    {
        [Header(Layer Colors)]
        _SandColor      ("Sand Tint",  Color) = (0.85, 0.80, 0.55, 1)
        _GrassColor     ("Grass Tint", Color) = (0.30, 0.60, 0.20, 1)
        _RockColor      ("Rock Tint",  Color) = (0.50, 0.40, 0.30, 1)
        _SnowColor      ("Snow Tint",  Color) = (0.90, 0.92, 0.95, 1)

        [Header(Layer Textures)]
        [NoScaleOffset] _SandTex  ("Sand Texture (optional)",  2D) = "white" {}
        [NoScaleOffset] _GrassTex ("Grass Texture (optional)", 2D) = "white" {}
        [NoScaleOffset] _RockTex  ("Rock Texture (optional)",  2D) = "white" {}
        [NoScaleOffset] _SnowTex  ("Snow Texture (optional)",  2D) = "white" {}

        [Header(Triplanar)]
        _TextureScale       ("Texture Scale (world units)",   Range(0.1, 50)) = 4.0
        _TriplanarSharpness ("Triplanar Sharpness",           Range(1, 16))   = 4.0

        [Header(Height Bands)]
        _HeightMin      ("Height Min",       Float)        = 0.0
        _HeightMax      ("Height Max",       Float)        = 20.0
        _SandLevel      ("Sand Level",       Range(0, 1))  = 0.18
        _GrassLevel     ("Grass Level",      Range(0, 1))  = 0.48
        _RockLevel      ("Rock Level",       Range(0, 1))  = 0.72
        _SlopeStart     ("Slope Rock Start", Range(0, 1))  = 0.50
        _SlopeEnd       ("Slope Rock End",   Range(0, 1))  = 0.70
        _BlendSharpness ("Blend Sharpness",  Range(0.01, 0.2)) = 0.05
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

            TEXTURE2D(_SandTex);  SAMPLER(sampler_SandTex);
            TEXTURE2D(_GrassTex); SAMPLER(sampler_GrassTex);
            TEXTURE2D(_RockTex);  SAMPLER(sampler_RockTex);
            TEXTURE2D(_SnowTex);  SAMPLER(sampler_SnowTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _SandColor;
                float4 _GrassColor;
                float4 _RockColor;
                float4 _SnowColor;
                float  _TextureScale;
                float  _TriplanarSharpness;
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

            // ── Triplanar sampling ───────────────────────────────────────────────
            // Samples a texture from the XZ, XY, and ZY world-space planes and
            // blends them weighted by the surface normal, so steep cliffs sample
            // from the side projections instead of the stretched top projection.
            //
            //   worldPos  — fragment world position (used as UV on each plane)
            //   n         — world normal (normalised)
            //   invScale  — 1 / textureScale, converts world units to UV space
            float3 Triplanar(TEXTURE2D_PARAM(tex, samp),
                             float3 worldPos, float3 n, float invScale)
            {
                // Blend weights: how much each axis contributes.
                // abs(n) so back-facing directions still sample the same plane.
                // Power sharpens the seam between projections.
                float3 w = pow(abs(n), _TriplanarSharpness);
                w /= w.x + w.y + w.z; // normalise to sum = 1

                float2 uvX = worldPos.yz * invScale; // sampled from the YZ plane (side)
                float2 uvY = worldPos.xz * invScale; // sampled from the XZ plane (top)
                float2 uvZ = worldPos.xy * invScale; // sampled from the XY plane (front)

                float3 colX = SAMPLE_TEXTURE2D(tex, samp, uvX).rgb;
                float3 colY = SAMPLE_TEXTURE2D(tex, samp, uvY).rgb;
                float3 colZ = SAMPLE_TEXTURE2D(tex, samp, uvZ).rgb;

                return colX * w.x + colY * w.y + colZ * w.z;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 n        = normalize(IN.normalWS);
                float  invScale = 1.0 / _TextureScale;

                // Sample each layer with triplanar projection.
                // With no texture assigned (default "white"), result = tint colour.
                float3 sand  = Triplanar(TEXTURE2D_ARGS(_SandTex,  sampler_SandTex),  IN.positionWS, n, invScale) * _SandColor.rgb;
                float3 grass = Triplanar(TEXTURE2D_ARGS(_GrassTex, sampler_GrassTex), IN.positionWS, n, invScale) * _GrassColor.rgb;
                float3 rock  = Triplanar(TEXTURE2D_ARGS(_RockTex,  sampler_RockTex),  IN.positionWS, n, invScale) * _RockColor.rgb;
                float3 snow  = Triplanar(TEXTURE2D_ARGS(_SnowTex,  sampler_SnowTex),  IN.positionWS, n, invScale) * _SnowColor.rgb;

                // Height normalised to [0,1] across the expected world-space range.
                float height = saturate((IN.positionWS.y - _HeightMin) / (_HeightMax - _HeightMin));

                // Slope: 0 = flat ground, 1 = vertical cliff.
                float slope  = 1.0 - saturate(dot(n, float3(0, 1, 0)));

                // Height bands: blend bottom-up so each layer overrides the previous.
                float bs = _BlendSharpness;
                float3 color = sand;
                color = lerp(color, grass, smoothstep(_SandLevel  - bs, _SandLevel  + bs, height));
                color = lerp(color, rock,  smoothstep(_GrassLevel - bs, _GrassLevel + bs, height));
                color = lerp(color, snow,  smoothstep(_RockLevel  - bs, _RockLevel  + bs, height));

                // Steep slopes override to rock regardless of altitude.
                color = lerp(color, rock, smoothstep(_SlopeStart, _SlopeEnd, slope));

                // Lambert diffuse + ambient floor so unlit faces are visible.
                Light mainLight = GetMainLight();
                float  NdotL    = saturate(dot(n, mainLight.direction));
                float3 light    = mainLight.color * NdotL + 0.25;

                return half4(color * light, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }

    FallBack "Universal Render Pipeline/Lit"
}
