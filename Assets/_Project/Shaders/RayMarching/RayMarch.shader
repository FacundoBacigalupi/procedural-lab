// Ray Marching — Phase 9  (Walk-Around Edition)
//
// Applied to a large enclosing sphere (see RayMarchController).
// The camera lives INSIDE the sphere; every fragment computes a ray from the
// camera position through that world-space point on the sphere's inner surface,
// then marches the ray through an SDF scene centred at the world origin.
//
// Because ro = _WorldSpaceCameraPos the user can fly through the scene with a
// FlyCameraController and the geometry responds correctly in all directions.
Shader "ProceduralLab/RayMarch"
{
    Properties
    {
        _PrimaryColor    ("Primary Color",     Color)              = (0.30, 0.60, 1.00, 1)
        _SecondaryColor  ("Secondary Color",   Color)              = (1.00, 0.40, 0.10, 1)
        _BackgroundColor ("Background Color",  Color)              = (0.04, 0.04, 0.12, 1)
        _SceneMode       ("Scene Mode (0-6)",  Range(0, 6))        = 3
        _MaxSteps        ("Max Steps",         Range(8, 256))      = 128
        _Epsilon         ("Surface Epsilon",   Range(0.0001, 0.02))= 0.001
        _SmoothK         ("Smooth Union K",    Range(0.1, 3))      = 0.8
        _AnimSpeed       ("Anim Speed",        Range(0, 3))        = 0.3
        _FogDensity      ("Fog Density",       Range(0, 0.3))      = 0.03
    }

    SubShader
    {
        // Render before all geometry so real scene objects draw on top.
        Tags
        {
            "RenderType"     = "Background"
            "Queue"          = "Background"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull  Front   // render the sphere's inner face
        ZWrite Off    // don't write depth; real objects occlude correctly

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
                float4 _PrimaryColor;
                float4 _SecondaryColor;
                float4 _BackgroundColor;
                float  _SceneMode;
                float  _MaxSteps;
                float  _Epsilon;
                float  _SmoothK;
                float  _AnimSpeed;
                float  _FogDensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                return OUT;
            }

            // ──────────────────────────────────────────────────────────────────────
            // SDF Primitives (world space)
            // ──────────────────────────────────────────────────────────────────────

            float sdSphere (float3 p, float r)           { return length(p) - r; }
            float sdBox    (float3 p, float3 b)
            {
                float3 q = abs(p) - b;
                return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0);
            }
            float sdTorus  (float3 p, float2 t)
            {
                float2 q = float2(length(p.xz) - t.x, p.y);
                return length(q) - t.y;
            }
            float sdCapsule(float3 p, float3 a, float3 b, float r)
            {
                float3 pa = p - a, ba = b - a;
                return length(pa - ba * saturate(dot(pa, ba) / dot(ba, ba))) - r;
            }

            // ──────────────────────────────────────────────────────────────────────
            // Domain Operations
            // ──────────────────────────────────────────────────────────────────────

            float  opUnion      (float a, float b)       { return min(a, b); }
            float  opSubtraction(float a, float b)       { return max(-a, b); }
            float  opIntersect  (float a, float b)       { return max(a, b); }

            // Returns float2(distance, blend01): blend=0 near a, 1 near b.
            float2 opSmoothUnion(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return float2(lerp(b, a, h) - k * h * (1.0 - h), 1.0 - h);
            }

            // ──────────────────────────────────────────────────────────────────────
            // Scene — returns float2(distance, materialId)
            //   materialId 0   = _PrimaryColor
            //   materialId 1   = _SecondaryColor
            //   materialId 0…1 = blend
            //   materialId 2   = floor
            //
            // All shapes near world origin so the default camera (0, 2, -5) has a
            // clear view without being inside any shape.
            // ──────────────────────────────────────────────────────────────────────

            float2 Scene(float3 p)
            {
                float  time  = _Time.y * _AnimSpeed;
                int    mode  = (int)round(_SceneMode);

                // Ground plane at y = -1.2 gives a surface to judge scale.
                float  dFloor  = p.y + 1.2;

                // Animated sphere: orbits the Y axis at a calm pace.
                float3 sp      = float3(sin(time) * 1.2, 0.0, cos(time) * 1.2);
                float  dSphere = sdSphere(p - sp,       0.75);
                float  dBox    = sdBox   (p,             float3(0.65, 0.65, 0.65));
                float  dTorus  = sdTorus (p,             float2(1.00, 0.28));
                float  dCaps   = sdCapsule(p, float3(0,-0.9,0), float3(0,0.9,0), 0.35);

                float dMain, matMain;

                if      (mode == 0) { dMain = dSphere;                           matMain = 0.0; }
                else if (mode == 1) { dMain = dBox;                              matMain = 1.0; }
                else if (mode == 2) { dMain = dTorus;                            matMain = 1.0; }
                else if (mode == 3)
                {
                    // Smooth union — watch the two shapes merge as the sphere orbits.
                    float2 su = opSmoothUnion(dSphere, dBox, _SmoothK);
                    dMain = su.x; matMain = su.y;
                }
                else if (mode == 4) { dMain = opSubtraction(dSphere, dBox);      matMain = 1.0; }
                else if (mode == 5) { dMain = opIntersect  (dSphere, dBox);      matMain = 0.5; }
                else
                {
                    // Mode 6: XZ-only repetition with 3×3 neighbourhood evaluation.
                    // Using only round() causes seams at cell boundaries: the SDF
                    // switches abruptly from one cell's sphere to another, and since
                    // each sphere sits at a different height (sine wave), the distance
                    // field is discontinuous there.  Sampling all 9 potential nearest
                    // cells and taking the minimum gives a smooth, seam-free result.
                    float  period = 3.0;
                    float2 base   = round(float2(p.x, p.z) / period);
                    float  dRep   = 1e9;
                    for (int ix = -1; ix <= 1; ix++)
                    for (int iz = -1; iz <= 1; iz++)
                    {
                        float2 id     = base + float2(ix, iz);
                        float3 centre = float3(
                            id.x * period,
                            sin(id.x * 0.85 + id.y * 1.3 + time * 0.6) * 0.55,
                            id.y * period);
                        dRep = min(dRep, sdSphere(p - centre, 0.65));
                    }
                    dMain   = dRep;
                    matMain = 0.0;
                }

                // Merge main shape with the floor.
                if (dFloor < dMain) return float2(dFloor, 2.0);
                return float2(dMain, matMain);
            }

            // ──────────────────────────────────────────────────────────────────────
            // Ray March (sphere tracing)
            // Returns float3(t, materialId, steps01).  materialId < 0 = miss.
            // ──────────────────────────────────────────────────────────────────────

            float3 RayMarch(float3 ro, float3 rd)
            {
                float t     = 0.0;
                int   maxSt = (int)_MaxSteps;
                [loop]
                for (int i = 0; i < 256; i++)
                {
                    if (i >= maxSt) break;
                    float2 s = Scene(ro + rd * t);
                    if (s.x < _Epsilon) return float3(t, s.y, (float)i / (float)maxSt);
                    t += s.x;
                    if (t > 60.0) break;
                }
                return float3(t, -1.0, 1.0);
            }

            // Surface normal via tetrahedron sampling (IQ, 4 queries instead of 6).
            float3 EstimateNormal(float3 p)
            {
                float2 e = float2(0.001, -0.001);
                return normalize(
                    e.xyy * Scene(p + e.xyy).x +
                    e.yyx * Scene(p + e.yyx).x +
                    e.yxy * Scene(p + e.yxy).x +
                    e.xxx * Scene(p + e.xxx).x );
            }

            // Soft shadow: march toward the light, penumbra from nearest miss distance.
            float SoftShadow(float3 ro, float3 rd, float mint, float maxt, float k)
            {
                float res = 1.0, t = mint;
                [loop]
                for (int i = 0; i < 48; i++)
                {
                    float h = Scene(ro + rd * t).x;
                    res = min(res, k * h / t);
                    t  += clamp(h, 0.02, 0.25);
                    if (res < 0.002 || t > maxt) break;
                }
                return saturate(res);
            }

            // ──────────────────────────────────────────────────────────────────────
            // Fragment Shader
            // ──────────────────────────────────────────────────────────────────────

            half4 frag(Varyings IN) : SV_Target
            {
                // Ray originates at the camera in world space.
                float3 ro = _WorldSpaceCameraPos;
                float3 rd = normalize(IN.positionWS - ro);

                float3 result  = RayMarch(ro, rd);
                float  t       = result.x;
                float  matId   = result.y;
                float  steps01 = result.z;

                // Miss → background sky gradient.
                if (matId < 0.0)
                {
                    float up = rd.y * 0.5 + 0.5;
                    return half4(lerp(_BackgroundColor.rgb, _BackgroundColor.rgb * 1.8 + 0.02, up * up), 1.0);
                }

                float3 hitPos = ro + rd * t;
                float3 N      = EstimateNormal(hitPos);   // already world space

                // Material colour.
                float3 baseColor;
                if (matId > 1.5)
                    baseColor = float3(0.25, 0.26, 0.28); // floor
                else
                    baseColor = lerp(_PrimaryColor.rgb, _SecondaryColor.rgb, saturate(matId));

                // Lighting.
                Light  mainLight = GetMainLight();
                float3 L    = normalize(mainLight.direction);
                float  NdotL = saturate(dot(N, L));
                float3 V    = normalize(_WorldSpaceCameraPos - hitPos);
                float3 H    = normalize(L + V);
                float  spec = pow(saturate(dot(N, H)), 48.0) * 0.35;

                float shadow = SoftShadow(hitPos + N * 0.01, L, 0.02, 15.0, 8.0);

                // AO from step count: tight areas take more steps.
                float ao = 1.0 - steps01 * steps01 * 0.4;

                float3 color = baseColor * 0.10
                             + baseColor * NdotL * shadow * mainLight.color * ao
                             + spec              * shadow * mainLight.color;

                // Distance fog.
                float fog = 1.0 - exp(-t * _FogDensity);
                color = lerp(color, _BackgroundColor.rgb, fog);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
