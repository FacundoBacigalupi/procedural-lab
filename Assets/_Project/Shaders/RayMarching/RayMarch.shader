// Ray Marching — SDF Scene with Volumetric Fog
//
// Applied to a large enclosing sphere (see RayMarchController).
// The camera lives INSIDE the sphere; every fragment computes a ray from the
// camera position through that world-space point on the sphere's inner surface,
// then marches the ray through an SDF scene centred at the world origin.
//
// Scene modes:
//   0 Sphere       4 Subtraction
//   1 Box          5 Intersection
//   2 Torus        6 Repetition
//   3 Smooth Union
//   7 Mandelbulb   — power-N fractal, orbit-trap coloring
//   8 Menger Sponge — IFS cube fractal, up to 5 iterations
//
// Volumetric fog:
//   A second march from the camera to the surface (or far clip) samples a
//   3D FBM density field at each step.  Beer-Lambert extinction attenuates the
//   surface color; Henyey-Greenstein phase produces directional in-scattering.
//   _VolFog = 0 disables the pass entirely at zero cost.
Shader "ProceduralLab/RayMarch"
{
    Properties
    {
        _PrimaryColor    ("Primary Color",                Color)               = (0.30, 0.60, 1.00, 1)
        _SecondaryColor  ("Secondary Color",              Color)               = (1.00, 0.40, 0.10, 1)
        _BackgroundColor ("Background Color",             Color)               = (0.04, 0.04, 0.12, 1)
        _SceneMode       ("Scene Mode (0-8)",             Range(0, 8))         = 3
        _MaxSteps        ("Max Steps",                    Range(8, 256))       = 128
        _Epsilon         ("Surface Epsilon",              Range(0.0001, 0.02)) = 0.001
        _SmoothK         ("Smooth Union K",               Range(0.1, 3))       = 0.8
        _AnimSpeed       ("Anim Speed",                   Range(0, 3))         = 0.3
        _FogDensity      ("Distance Fog Density",         Range(0, 0.3))       = 0.03

        [Header(Fractal)]
        _FractalPower    ("Mandelbulb Power",             Range(2, 12))        = 8.0
        _FractalIter     ("Menger Iterations (1-5)",      Range(1,  5))        = 3.0

        [Header(Volumetric Fog)]
        _VolFog          ("Strength  (0 = off)",          Range(0, 1))         = 0.0
        _VolFogSteps     ("March Steps",                  Range(4, 64))        = 24
        _VolFogDensity   ("Density Scale",                Range(0, 10))        = 1.5
        _VolFogHeight    ("Base Height",                  Range(-5, 10))       = 0.0
        _VolFogFalloff   ("Height Falloff",               Range(0.01, 5))      = 0.5
        _VolFogScale     ("Noise Scale",                  Range(0.01, 2))      = 0.15
        _VolFogColor     ("Fog Albedo",                   Color)               = (0.80, 0.85, 0.90, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType"     = "Background"
            "Queue"          = "Background"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull  Front
        ZWrite Off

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
                float  _FractalPower;
                float  _FractalIter;
                float  _VolFog;
                float  _VolFogSteps;
                float  _VolFogDensity;
                float  _VolFogHeight;
                float  _VolFogFalloff;
                float  _VolFogScale;
                float4 _VolFogColor;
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
            // SDF Primitives
            // ──────────────────────────────────────────────────────────────────────

            float sdSphere(float3 p, float r) { return length(p) - r; }

            float sdBox(float3 p, float3 b)
            {
                float3 q = abs(p) - b;
                return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0);
            }

            float sdTorus(float3 p, float2 t)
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

            float  opSubtraction(float a, float b) { return max(-a, b); }
            float  opIntersect  (float a, float b) { return max(a, b);  }

            // Returns float2(distance, blend01): blend=0 near a, 1 near b.
            float2 opSmoothUnion(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return float2(lerp(b, a, h) - k * h * (1.0 - h), 1.0 - h);
            }

            // ──────────────────────────────────────────────────────────────────────
            // 3-D Noise  (hash → value noise → 4-octave FBM)
            // Used by the volumetric fog density field.
            // ──────────────────────────────────────────────────────────────────────

            float Hash13(float3 p)
            {
                p  = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            // Trilinear value noise with smoothstep → [0, 1].
            float Noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * (3.0 - 2.0 * f);

                return lerp(
                    lerp(lerp(Hash13(i),                    Hash13(i + float3(1,0,0)), u.x),
                         lerp(Hash13(i + float3(0,1,0)),    Hash13(i + float3(1,1,0)), u.x), u.y),
                    lerp(lerp(Hash13(i + float3(0,0,1)),    Hash13(i + float3(1,0,1)), u.x),
                         lerp(Hash13(i + float3(0,1,1)),    Hash13(i + float3(1,1,1)), u.x), u.y),
                    u.z);
            }

            // 4-octave FBM — range [0, ~0.94], mean ~0.47.
            float FBM3D(float3 p)
            {
                float v = 0.0, a = 0.5;
                float3 shift = float3(100.7, 83.3, 57.1);
                [unroll(4)]
                for (int i = 0; i < 4; i++)
                {
                    v += a * Noise3D(p);
                    p  = p * 2.02 + shift;
                    a *= 0.5;
                }
                return v;
            }

            // ──────────────────────────────────────────────────────────────────────
            // Fractal SDFs
            // ──────────────────────────────────────────────────────────────────────

            // Mandelbulb distance estimator (IQ/DarkBeam).
            // Returns float2(dist, orbitTrap∈[0,1]) for orbit-trap coloring.
            float2 sdMandelbulb(float3 pos)
            {
                float3 z    = pos;
                float  dr   = 1.0, r = 0.0, trap = 1e10;
                float  pw   = max(2.0, _FractalPower);

                for (int i = 0; i < 8; i++)
                {
                    r    = length(z);
                    trap = min(trap, dot(z, z));
                    if (r > 2.0) break;

                    float theta = acos(clamp(z.z / r, -1.0, 1.0));
                    float phi   = atan2(z.y, z.x);
                    dr = min(pow(r, pw - 1.0) * pw * dr + 1.0, 1e15);

                    float zr = pow(r, pw);
                    z = zr * float3(sin(theta * pw) * cos(phi * pw),
                                    sin(phi   * pw) * sin(theta * pw),
                                    cos(theta * pw));
                    z += pos;
                }
                float dist = (r > 1e-4) ? 0.5 * log(r) * r / dr : 0.0;
                return float2(dist, saturate(sqrt(trap) * 0.65));
            }

            // Menger sponge via IFS folding (IQ).
            float sdMengerSponge(float3 p)
            {
                float d = sdBox(p, float3(1.0, 1.0, 1.0));
                float s = 1.0;
                int   n = (int)clamp(_FractalIter, 1.0, 5.0);

                [loop]
                for (int i = 0; i < 5; i++)
                {
                    if (i >= n) break;
                    float3 a = fmod(abs(p) * s, 2.0) - 1.0;
                    s *= 3.0;
                    float3 r = abs(1.0 - 3.0 * abs(a));
                    float da = max(r.x, r.y), db = max(r.y, r.z), dc = max(r.z, r.x);
                    d = max(d, (min(da, min(db, dc)) - 1.0) / s);
                }
                return d;
            }

            // ──────────────────────────────────────────────────────────────────────
            // Scene  →  float2(distance, materialId)
            //   matId  0     = _PrimaryColor
            //   matId  1     = _SecondaryColor
            //   matId [0,1]  = lerp between the two (orbit trap, smooth union…)
            //   matId  2     = floor
            // ──────────────────────────────────────────────────────────────────────

            float2 Scene(float3 p)
            {
                float  time = _Time.y * _AnimSpeed;
                int    mode = (int)round(_SceneMode);

                float floorY = (mode >= 7) ? -2.2 : -1.2;
                float dFloor = p.y - floorY;

                float3 sp      = float3(sin(time) * 1.2, 0.0, cos(time) * 1.2);
                float  dSphere = sdSphere(p - sp, 0.75);
                float  dBox    = sdBox(p, float3(0.65, 0.65, 0.65));
                float  dTorus  = sdTorus(p, float2(1.00, 0.28));

                float dMain, matMain;

                if      (mode == 0) { dMain = dSphere;                        matMain = 0.0; }
                else if (mode == 1) { dMain = dBox;                           matMain = 1.0; }
                else if (mode == 2) { dMain = dTorus;                         matMain = 1.0; }
                else if (mode == 3)
                {
                    float2 su = opSmoothUnion(dSphere, dBox, _SmoothK);
                    dMain = su.x; matMain = su.y;
                }
                else if (mode == 4) { dMain = opSubtraction(dSphere, dBox);   matMain = 1.0; }
                else if (mode == 5) { dMain = opIntersect  (dSphere, dBox);   matMain = 0.5; }
                else if (mode == 6)
                {
                    float  period = 3.0;
                    float2 base   = round(float2(p.x, p.z) / period);
                    float  dRep   = 1e9;
                    for (int ix = -1; ix <= 1; ix++)
                    for (int iz = -1; iz <= 1; iz++)
                    {
                        float2 id = base + float2(ix, iz);
                        float3 c  = float3(id.x * period,
                                           sin(id.x * 0.85 + id.y * 1.3 + time * 0.6) * 0.55,
                                           id.y * period);
                        dRep = min(dRep, sdSphere(p - c, 0.65));
                    }
                    dMain = dRep; matMain = 0.0;
                }
                else if (mode == 7)
                {
                    float  ang = time * 0.18;
                    float  ca  = cos(ang), sa = sin(ang);
                    float3 rp  = float3(p.x * ca - p.z * sa, p.y, p.x * sa + p.z * ca);
                    float2 mb  = sdMandelbulb(rp * 1.2) / 1.2;
                    dMain = mb.x; matMain = mb.y;
                }
                else
                {
                    float  a1 = time * 0.22, a2 = time * 0.13;
                    float  c1 = cos(a1), s1 = sin(a1), c2 = cos(a2), s2 = sin(a2);
                    float3 rp = float3(p.x * c1 - p.z * s1, p.y, p.x * s1 + p.z * c1);
                    rp = float3(rp.x, rp.y * c2 - rp.z * s2, rp.y * s2 + rp.z * c2);
                    dMain = sdMengerSponge(rp); matMain = 0.35;
                }

                if (dFloor < dMain) return float2(dFloor, 2.0);
                return float2(dMain, matMain);
            }

            // ──────────────────────────────────────────────────────────────────────
            // Ray March, Normal, Soft Shadow
            // ──────────────────────────────────────────────────────────────────────

            // Returns float3(t, materialId, steps01).  materialId < 0 = sky/miss.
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

            float3 EstimateNormal(float3 p)
            {
                float2 e = float2(0.001, -0.001);
                return normalize(
                    e.xyy * Scene(p + e.xyy).x + e.yyx * Scene(p + e.yyx).x +
                    e.yxy * Scene(p + e.yxy).x + e.xxx * Scene(p + e.xxx).x);
            }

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
            // Volumetric Fog
            // ──────────────────────────────────────────────────────────────────────

            // 3-D density at world point p: FBM noise shaped by exponential height fog.
            float SampleFogDensity(float3 p)
            {
                float h      = p.y - _VolFogHeight;
                float height = exp(-max(0.0, h) * _VolFogFalloff);
                if (h < -3.0) height = 0.0;               // below ground → no fog

                float  tt = _Time.y * _AnimSpeed * 0.07;
                float3 np = p * _VolFogScale + float3(tt, 0.0, tt * 0.37);
                float  nz = FBM3D(np);
                nz = saturate(nz * 2.3 - 0.55);           // sharpen: dense patches, clear gaps

                return height * nz * _VolFogDensity;
            }

            // March from ro along rd up to tMax.
            // Returns float4(inScatter.rgb, transmittance).
            //
            // Interleaved-gradient jitter (Jimenez 2014) removes banding per pixel.
            // No per-step shadow march — directional contribution from phase function only.
            float4 MarchVolFog(float3 ro, float3 rd, float tMax, float2 screenPos)
            {
                if (_VolFog < 0.001) return float4(0.0, 0.0, 0.0, 1.0);

                int   steps    = clamp((int)_VolFogSteps, 4, 64);
                float marchMax = min(tMax, 55.0);
                float stepSize = marchMax / (float)steps;

                float jitter = frac(52.9829189 * frac(dot(screenPos, float2(0.06711056, 0.00583715))));
                float t      = stepSize * jitter;

                float  transmittance = 1.0;
                float3 scattered     = 0.0;

                Light  mainLight = GetMainLight();

                // Henyey-Greenstein phase (g = 0.5 → mild forward scatter / god-ray look).
                float cosTheta = dot(rd, mainLight.direction);
                float g        = 0.5;
                float denom    = 1.0 + g * g - 2.0 * g * cosTheta;
                float phase    = (1.0 - g * g) / (4.0 * 3.14159265 * pow(abs(denom), 1.5));
                float3 lightIn = mainLight.color * phase + float3(0.05, 0.06, 0.08);  // + ambient

                [loop]
                for (int i = 0; i < 64; i++)
                {
                    if (i >= steps || t >= marchMax || transmittance < 0.005) break;

                    float dens = SampleFogDensity(ro + rd * t);
                    if (dens > 0.001)
                    {
                        float ext     = dens * stepSize;
                        transmittance *= exp(-ext);
                        scattered     += transmittance * dens * stepSize * _VolFogColor.rgb * lightIn;
                    }
                    t += stepSize;
                }

                return float4(scattered * _VolFog, saturate(transmittance));
            }

            // ──────────────────────────────────────────────────────────────────────
            // Fragment Shader
            // ──────────────────────────────────────────────────────────────────────

            half4 frag(Varyings IN) : SV_Target
            {
                float3 ro = _WorldSpaceCameraPos;
                float3 rd = normalize(IN.positionWS - ro);

                float3 result  = RayMarch(ro, rd);
                float  t       = result.x;
                float  matId   = result.y;
                float  steps01 = result.z;

                float3 color;

                if (matId < 0.0)
                {
                    // Sky — background gradient.
                    float up = rd.y * 0.5 + 0.5;
                    color = lerp(_BackgroundColor.rgb, _BackgroundColor.rgb * 1.8 + 0.02, up * up);
                }
                else
                {
                    float3 hitPos = ro + rd * t;
                    float3 N      = EstimateNormal(hitPos);

                    float3 baseColor;
                    if (matId > 1.5)
                        baseColor = float3(0.25, 0.26, 0.28);  // floor
                    else
                        baseColor = lerp(_PrimaryColor.rgb, _SecondaryColor.rgb, saturate(matId));

                    Light  mainLight = GetMainLight();
                    float3 L     = normalize(mainLight.direction);
                    float  NdotL = saturate(dot(N, L));
                    float3 H     = normalize(L + normalize(_WorldSpaceCameraPos - hitPos));
                    float  spec  = pow(saturate(dot(N, H)), 48.0) * 0.35;
                    float  shadow = SoftShadow(hitPos + N * 0.01, L, 0.02, 15.0, 8.0);
                    float  ao     = 1.0 - steps01 * steps01 * 0.4;

                    color = baseColor * 0.10
                          + baseColor * NdotL * shadow * mainLight.color * ao
                          + spec              * shadow * mainLight.color;

                    float fog = 1.0 - exp(-t * _FogDensity);
                    color = lerp(color, _BackgroundColor.rgb, fog);
                }

                // ── Volumetric fog composite ───────────────────────────────────────
                // March from camera to the surface (or 55 units for sky rays).
                // Transmittance attenuates the underlying color; scatter adds fog glow.
                float  tFog = (matId < 0.0) ? 55.0 : min(t, 55.0);
                float4 vf   = MarchVolFog(ro, rd, tFog, IN.positionCS.xy);
                color = color * vf.a + vf.rgb;

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
