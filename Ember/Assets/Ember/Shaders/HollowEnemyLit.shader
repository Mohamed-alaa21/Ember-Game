Shader "Ember/URP2D/HollowEnemy-Lit"
{
    Properties
    {
        _MainTex("Albedo", 2D) = "white" {}
        _EmissiveTex("Emissive Map", 2D) = "black" {}
        _EmissiveStrength("Emissive Strength", Range(0.0, 2.5)) = 0.0
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 0.95)) = 0.0
        _RimColor("Abyss Rim Color", Color) = (0.48, 0.66, 0.98, 1)
        _RimStrength("Base Rim Strength", Range(0.0, 2.5)) = 0.78
        _ChargeColor("Charge Surge Color", Color) = (0.58, 0.26, 0.98, 1)
        _StaggerColor("Stagger Crack Color", Color) = (1.0, 0.62, 0.18, 1)
        _HitFlash("Hit Flash", Range(0.0, 1.0)) = 0.0
        _StaggerAmount("Stagger Amount", Range(0.0, 1.0)) = 0.0
        _ChargeGlow("Charge Glow", Range(0.0, 1.0)) = 0.0
        _DispelAmount("Dispel Dissolve", Range(0.0, 1.0)) = 0.0
        _AmbientFloor("Ambient Readability Floor", Range(0.0, 0.9)) = 0.34
        _SpecStrength("Specular Strength", Range(0.0, 1.0)) = 0.26
        _ClipWorldY("Clip Below World Y", Float) = -9999.0
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite On
        ZTest LEqual

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_EmissiveTex);
            SAMPLER(sampler_EmissiveTex);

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
                half _EmissiveStrength;
                half4 _BaseColor;
                half _Cutoff;
                half4 _RimColor;
                half _RimStrength;
                half4 _ChargeColor;
                half4 _StaggerColor;
                half _HitFlash;
                half _StaggerAmount;
                half _ChargeGlow;
                half _DispelAmount;
                half _AmbientFloor;
                half _SpecStrength;
                float _ClipWorldY;
            CBUFFER_END

            float4 _EmberSpiritPos; // xy = spiritWS, z = lightRadius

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
                o.posWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.normalWS = normalize(TransformObjectToWorldNormal(i.normalOS));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (i.posWS.y < _ClipWorldY) discard;

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _BaseColor;
                if (_Cutoff > 0.001h)
                    clip(tex.a - _Cutoff);

                // Angular shard dissolve when dispelled
                half edgeFlash = 0.0h;
                if (_DispelAmount > 0.001h)
                {
                    float3 cell = floor(i.posWS * 6.5);
                    float n = hash31(cell);
                    float cut = _DispelAmount * 1.12;
                    clip(n - cut);
                    edgeFlash = (half)smoothstep(0.14, 0.0, n - cut);
                }

                // 3-point stylized lighting for crisp armor plates, blue cloth plume, sword steel, & wolf fur
                half3 nrm = normalize(i.normalWS);
                half3 keyDir = normalize(half3(0.35h, 0.78h, -0.52h));
                half3 fillDir = normalize(half3(-0.55h, 0.25h, -0.60h));
                half3 viewDir = half3(0.0h, 0.06h, -1.0h);

                half key = saturate(dot(nrm, keyDir) * 0.6h + 0.4h);
                half fill = saturate(dot(nrm, fillDir)) * 0.35h;
                half hemi = saturate(nrm.y * 0.5h + 0.5h);
                half spec = pow(saturate(dot(nrm, normalize(keyDir + viewDir))), 18.0h) * _SpecStrength;

                half3 lit = tex.rgb * max(_AmbientFloor, 0.42h + key * 0.72h + fill + hemi * 0.18h) + spec.xxx * half3(0.82h, 0.88h, 1.0h);
                if (_EmissiveStrength > 0.001h)
                    lit += SAMPLE_TEXTURE2D(_EmissiveTex, sampler_EmissiveTex, i.uv).rgb * _EmissiveStrength;

                // Dynamic warm rim & fill from Flame Princess's light radius (SRS NFR-04 readability in darkness!)
                float2 dSp = _EmberSpiritPos.xy - i.posWS.xy;
                float dist = length(dSp);
                float lightR = max(2.2, _EmberSpiritPos.z * 2.2);
                half nearFlame = (half)pow(saturate(1.0 - dist / lightR), 1.35);
                half3 toFlameDir = normalize(half3(dSp.x, dSp.y + 0.35, -0.8));
                half flameWrap = saturate(dot(nrm, toFlameDir) * 0.5h + 0.5h);
                lit += tex.rgb * half3(1.25h, 0.72h, 0.34h) * flameWrap * nearFlame * 0.85h;

                // Fresnel silhouette rim so Knight & Wolf stay unmistakable even deep in The Hollow
                half fres = pow(1.0h - saturate(abs(dot(nrm, viewDir))), 2.3h);
                half3 rimTint = lerp(_RimColor.rgb, half3(1.0h, 0.78h, 0.45h), nearFlame * 0.48h);
                lit += rimTint * fres * (_RimStrength + nearFlame * 0.75h);

                // Charge / Dark Orb casting violet abyss surge
                if (_ChargeGlow > 0.001h)
                {
                    half pulse = 0.78h + 0.22h * (half)sin(_Time.y * 18.0);
                    lit += _ChargeColor.rgb * (fres * 1.45h + 0.22h) * _ChargeGlow * pulse;
                }

                // Stagger glowing amber cracks
                if (_StaggerAmount > 0.001h)
                {
                    float crack = abs(sin(i.posWS.x * 16.0 + i.posWS.y * 11.0) * cos(i.posWS.y * 19.0 - i.posWS.z * 14.0));
                    half crackLine = (half)smoothstep(0.18, 0.02, crack);
                    lit += _StaggerColor.rgb * (crackLine * 1.35h + fres * 0.9h) * _StaggerAmount;
                }

                // Dispel shatter rim & hit flash
                lit += half3(0.75h, 0.92h, 1.0h) * edgeFlash * 2.2h;
                lit = lerp(lit, half3(1.0h, 0.94h, 0.80h), _HitFlash * 0.78h);

                return half4(lit, 1.0h);
            }
            ENDHLSL
        }
    }
}
