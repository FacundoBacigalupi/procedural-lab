Shader "ProceduralLab/ProceduralLava"
{
    Properties
    {
        _HotColor         ("Hot Color",          Color)         = (1.00, 0.45, 0.00, 1)
        _CoolColor        ("Cool Color",         Color)         = (0.12, 0.02, 0.00, 1)
        _FlowSpeed        ("Flow Speed",         Range(0, 2))   = 0.20
        _NoiseScale       ("Noise Scale",        Range(1, 20))  = 4.0
        _EmissionIntensity("Emission Intensity", Range(0, 6))   = 2.5
        _CrustThreshold   ("Crust Threshold",    Range(0, 0.5)) = 0.28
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

            CBUFFER_START(UnityPerMaterial)
                float4 _HotColor;
                float4 _CoolColor;
                float  _FlowSpeed;
                float  _NoiseScale;
                float  _EmissionIntensity;
                float  _CrustThreshold;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv         = IN.uv;
                return OUT;
            }

            // FBM-style lava pattern built from three layers of sinusoidal noise.
            // Each layer operates at a different frequency and drifts at a different speed,
            // creating the turbulent, eddying look of flowing lava without a noise texture.
            //   Octave 1 (amplitude 1.00): large slow flows
            //   Octave 2 (amplitude 0.50): mid-scale eddies
            //   Octave 3 (amplitude 0.25): fine cooling-crust cracks
            float LavaPattern(float2 uv, float time)
            {
                float2 p = uv * _NoiseScale;
                float speed = time * _FlowSpeed;

                float n  = sin(p.x * 1.0 + speed * 1.00) * sin(p.y * 0.70 + speed * 0.80);
                     n += sin(p.x * 2.0 - speed * 0.70) * sin(p.y * 2.30 + speed * 0.90) * 0.50;
                     n += sin(p.x * 3.7 + speed * 0.40) * sin(p.y * 4.10 - speed * 0.35) * 0.25;

                return n / 1.75 * 0.5 + 0.5; // normalize to [0, 1]
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float lava = LavaPattern(IN.uv, _Time.y);

                // Lerp between dark cooled crust and glowing molten core.
                float3 color = lerp(_CoolColor.rgb, _HotColor.rgb, lava);

                // Hard crust override: very low lava values → near-black solid rock.
                float crust = 1.0 - smoothstep(0.0, _CrustThreshold, lava);
                color = lerp(color, _CoolColor.rgb * 0.25, crust);

                // Additive glow: hot areas emit bright orange/yellow light.
                float3 emission = _HotColor.rgb * lava * _EmissionIntensity;

                return half4(color + emission, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }

    FallBack "Universal Render Pipeline/Lit"
}
