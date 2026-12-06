Shader "Ember/URP2D/WolfFur-Soft"
{
    Properties
    {
        _MainTex("Fur Shell Albedo & Alpha", 2D) = "white" {}
        _BaseColor("Coat Tint", Color) = (0.86, 0.84, 0.82, 1)
        _AlphaMin("Strand Feather Min", Range(0.0, 0.85)) = 0.34
        _AlphaMax("Strand Feather Max", Range(0.15, 1.0)) = 0.96
        _FurOpacity("Shell Opacity", Range(0.05, 1.0)) = 0.44
        _RimColor("Backlit Fur Rim", Color) = (0.68, 0.72, 0.78, 1)
        _RimStrength("Backlit Rim Strength", Range(0.0, 1.5)) = 0.38
        _ChargeColor("Charge Surge Color", Color) = (0.92, 0.38, 0.20, 1)
        _StaggerColor("Stagger Glow Color", Color) = (1.0, 0.62, 0.18, 1)
        _HitFlash("Hit Flash", Range(0.0, 1.0)) = 0.0
        _StaggerAmount("Stagger Amount", Range(0.0, 1.0)) = 0.0
        _ChargeGlow("Charge Glow", Range(0.0, 1.0)) = 0.0
        _DispelAmount("Dispel Dissolve", Range(0.0, 1.0)) = 0.0
        _AmbientFloor("Ambient Floor", Range(0.0, 0.8)) = 0.28
        _WindFlutter("Fur Wind Flutter", Range(0.0, 0.03)) = 0.004
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 posWS      : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;
                half _AlphaMin;
                half _AlphaMax;
                half _FurOpacity;
                half4 _RimColor;
                half _RimStrength;
                half4 _ChargeColor;
                half4 _StaggerColor;
                half _HitFlash;
                half _StaggerAmount;
                half _ChargeGlow;
                half _DispelAmount;
                half _AmbientFloor;
                float _WindFlutter;
            CBUFFER_END

            float4 _EmberSpiritPos;

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(i.positionOS);
                float3 n = normalize(TransformObjectToWorldNormal(i.normalOS));
                // Subtle natural breeze ruffling outer wolf fur tips
                if (_WindFlutter > 0.00001)
                {
                    float w = sin(_Time.y * 4.2 + p.x * 5.5 + p.y * 6.8 + p.z * 4.1);
                    p += n * (w * _WindFlutter);
                }
                o.posWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.normalWS = n;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                // Smooth wispy hair-strand feathering instead of harsh blocky cutout edges!
                half strand = smoothstep(_AlphaMin, max(_AlphaMin + 0.05h, _AlphaMax), tex.a);
                half alpha = strand * _FurOpacity;
                if (alpha < 0.015h) discard;

                half edgeFlash = 0.0h;
                if (_DispelAmount > 0.001h)
                {
                    float n = hash31(floor(i.posWS * 7.5));
                    float cut = _DispelAmount * 1.15;
                    clip(n - cut);
                    edgeFlash = (half)smoothstep(0.14, 0.0, n - cut);
                    alpha *= saturate(1.0h - _DispelAmount * 0.85h);
                }

                // Soft velvet / wrapped fur lighting (no plastic specular dots!)
                half3 nrm = normalize(i.normalWS);
                half3 keyDir = normalize(half3(0.32h, 0.82h, -0.48h));
                half3 viewDir = half3(0.0h, 0.06h, -1.0h);

                half wrap = saturate((dot(nrm, keyDir) + 0.65h) / 1.65h);
                half hemi = saturate(nrm.y * 0.5h + 0.5h);
                // Slight natural root darkening vs lighter silver-grey tips
                half tipLift = lerp(0.76h, 1.16h, strand);
                half3 coat = tex.rgb * _BaseColor.rgb * tipLift;
                half3 lit = coat * max(_AmbientFloor, 0.30h + wrap * 0.62h + hemi * 0.22h);

                // Warm firelight scatter through wispy fur edges near Flame Princess (SRS NFR-04)
                float2 dSp = _EmberSpiritPos.xy - i.posWS.xy;
                float dist = length(dSp);
                float lightR = max(2.2, _EmberSpiritPos.z * 2.1);
                half nearFlame = (half)pow(saturate(1.0 - dist / lightR), 1.45);
                half fres = pow(1.0h - saturate(abs(dot(nrm, viewDir))), 2.1h);
                lit += coat * half3(1.22h, 0.72h, 0.36h) * nearFlame * (0.48h + fres * 0.72h);

                // Subtle silver-moonlight hair fuzz along silhouette only
                half3 rimTint = lerp(_RimColor.rgb, half3(1.0h, 0.78h, 0.48h), nearFlame * 0.55h);
                lit += rimTint * fres * (_RimStrength + nearFlame * 0.32h) * strand;

                if (_ChargeGlow > 0.001h)
                    lit += _ChargeColor.rgb * fres * _ChargeGlow * 0.85h;
                if (_StaggerAmount > 0.001h)
                    lit += _StaggerColor.rgb * (fres * 0.8h + 0.18h) * _StaggerAmount;

                lit += half3(0.80h, 0.94h, 1.0h) * edgeFlash * 1.8h;
                lit = lerp(lit, half3(1.0h, 0.95h, 0.85h), _HitFlash * 0.72h);

                // Slightly fade flat front-facing fur shells so sculpted eyes/snout/face stay ultra-crisp!
                half grazingBoost = lerp(0.74h, 1.15h, fres);
                return half4(lit, saturate(alpha * grazingBoost));
            }
            ENDHLSL
        }
    }
}
