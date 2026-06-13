Shader "ProceduralLab/ProceduralWater"
{
    Properties
    {
        _ShallowColor      ("Shallow Color",      Color)             = (0.20, 0.60, 0.80, 0.55)
        _DeepColor         ("Deep Color",         Color)             = (0.04, 0.18, 0.50, 0.90)
        _FoamColor         ("Foam Color",         Color)             = (0.85, 0.93, 1.00, 1.00)
        _WaveSpeed         ("Wave Speed",         Range(0, 2))       = 0.30
        _WaveScale         ("Wave Scale",         Range(1, 20))      = 6.0
        _FoamThreshold     ("Foam Threshold",     Range(0, 1))       = 0.72
        _FresnelPower      ("Fresnel Power",      Range(0.5, 5))     = 2.0
        _ShorelineDist     ("Shoreline Band (0-1 fraction of height)", Range(0.005, 0.3)) = 0.05
        _ShorelineSpeed    ("Shoreline Anim Speed",  Range(0, 4))    = 1.5
        _ShorelineScale    ("Shoreline Noise Scale", Range(1, 30))   = 10.0
        _ShorelineIntensity("Shoreline Intensity",   Range(0, 1))    = 0.9
        _TerrainHeightMap  ("Terrain Height Map", 2D)                = "black" {}
        _TerrainBounds     ("Terrain Bounds (originX, originZ, sizeX, sizeZ)", Vector) = (0,0,128,128)
        _TerrainHeightMul  ("Terrain Height Multiplier", Float)      = 0
        _TerrainOriginY    ("Terrain Origin Y (world)", Float)       = 0
        [Toggle] _DebugDepth ("DEBUG: show foam zone", Float)        = 0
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
        // ZTest Less prevents the water drawing exactly where terrain clips through the
        // water plane, which was causing foam to bleed visually onto terrain slopes.
        ZTest Less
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

            TEXTURE2D(_TerrainHeightMap);
            SAMPLER(sampler_TerrainHeightMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FoamColor;
                float  _WaveSpeed;
                float  _WaveScale;
                float  _FoamThreshold;
                float  _FresnelPower;
                float  _ShorelineDist;
                float  _ShorelineSpeed;
                float  _ShorelineScale;
                float  _ShorelineIntensity;
                float4 _TerrainBounds;
                float  _TerrainHeightMul;
                float  _TerrainOriginY;
                float  _DebugDepth;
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

                float3 viewDir = normalize(_WorldSpaceCameraPos - IN.positionWS);
                float  NdotV   = saturate(dot(normalize(IN.normalWS), viewDir));
                float  fresnel = pow(1.0 - NdotV, _FresnelPower);

                float3 color = lerp(_ShallowColor.rgb, _DeepColor.rgb, fresnel);

                float foam = smoothstep(_FoamThreshold, 1.0, wave);
                color = lerp(color, _FoamColor.rgb, foam * 0.55);

                // ── Shoreline foam via terrain heightmap ──────────────────────────
                // waterDepth: normalised depth of water above terrain at this XZ.
                //   0   = shoreline (terrain flush with water surface)
                //   > 0 = underwater, fraction of heightMultiplier
                //   1e6 = dry land (terrain above water) — fragment not reached because
                //         ZTest Less already discards those pixels before frag runs.
                float waterDepth = 1e6;
                if (_TerrainHeightMul > 0.0)
                {
                    float2 boundsSize = max(float2(1,1), _TerrainBounds.zw);
                    float2 terrainUV  = (IN.positionWS.xz - _TerrainBounds.xy) / boundsSize;

                    if (all(terrainUV >= 0.0) && all(terrainUV <= 1.0))
                    {
                        float terrainH = SAMPLE_TEXTURE2D(_TerrainHeightMap,
                                             sampler_TerrainHeightMap, terrainUV).r
                                         * _TerrainHeightMul;
                        float waterY = IN.positionWS.y - _TerrainOriginY;
                        float diff   = waterY - terrainH;
                        waterDepth   = (diff < 0.0) ? 1e6 : (diff / _TerrainHeightMul);
                    }
                }

                // Debug: yellow = foam zone, blue = deep water, red = no heightmap set.
                if (_DebugDepth > 0.5)
                {
                    if (_TerrainHeightMul <= 0.0) return half4(1,0,0,1);
                    return waterDepth < _ShorelineDist
                        ? half4(1,1,0,1)
                        : half4(0,0.3,0.8,1);
                }

                float t   = _Time.y * _ShorelineSpeed;
                float2 wp = IN.positionWS.xz;
                float sn = sin(wp.x * _ShorelineScale + wp.y * _ShorelineScale * 0.6 + t * 1.5) * 0.5 + 0.5;
                sn      *= sin(wp.x * _ShorelineScale * 0.7 - wp.y * _ShorelineScale * 0.4 + t) * 0.3 + 0.7;

                float shoreFoam = (1.0 - smoothstep(0.0, _ShorelineDist, waterDepth)) * sn;
                color = lerp(color, _FoamColor.rgb, shoreFoam * _ShorelineIntensity);

                float alpha = lerp(_ShallowColor.a, _DeepColor.a, fresnel);
                alpha = max(alpha, shoreFoam * _ShorelineIntensity);

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
