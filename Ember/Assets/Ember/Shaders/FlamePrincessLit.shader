Shader "Ember/URP2D/FlamePrincess-Lit"
{
    Properties
    {
        _BaseColor("Tint Color", Color) = (1, 1, 1, 1)
        _UseVertexColor("Use Vertex Colors (Polypaint)", Range(0.0, 1.0)) = 1.0
        _EmissiveStrength("Self-Glow Strength", Range(0.0, 2.0)) = 0.52
        _RimColor("Flame Rim Color", Color) = (1.0, 0.90, 0.48, 1)
        _RimStrength("Rim Strength", Range(0.0, 2.0)) = 0.72
        _RimPower("Rim Falloff", Range(0.8, 6.0)) = 2.4
        _FlameLevel("Flame Brightness Factor", Range(0.0, 1.5)) = 0.65
        _HitFlash("Hit / Cast Flash", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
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

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS      : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  vColor     : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _UseVertexColor;
                half _EmissiveStrength;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
                half _FlameLevel;
                half _HitFlash;
            CBUFFER_END

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = normalize(TransformObjectToWorldNormal(i.normalOS));
                o.vColor = i.color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 viewDir = half3(0.0h, 0.08h, -0.996h);
                if (dot(n, viewDir) < 0.0h) n = -n;

                // Blend ZBrush vertex polypaint color with optional material tint
                half3 albedo = lerp(_BaseColor.rgb, i.vColor.rgb * _BaseColor.rgb, _UseVertexColor);
                // Alpha encodes emissive mask (low alpha = dark eyes/mouth so they stay razor-sharp & glossy!)
                half emissiveMask = lerp(1.0h, saturate(i.vColor.a), _UseVertexColor);

                // Warm stylized 3-point sculpting light so ZBrush hair flames, bodice & skirt folds pop!
                half3 keyDir = normalize(half3(0.42h, 0.72h, -0.55h));
                half3 fillDir = normalize(half3(-0.55h, 0.22h, -0.80h));
                half ndl = saturate(dot(n, keyDir));
                half fill = saturate(dot(n, fillDir)) * 0.36h;
                half wrap = smoothstep(0.0h, 0.88h, ndl * 0.78h + 0.22h);

                half3 halfVec = normalize(keyDir + viewDir);
                half spec = pow(saturate(dot(n, halfVec)), 32.0h) * lerp(0.45h, 0.24h, emissiveMask);

                // Fiery Fresnel rim glow scaled by current Flame level (SRS FR-FLM-05, NFR-04)
                half fres = pow(1.0h - saturate(dot(n, viewDir)), _RimPower);
                half glowScale = lerp(0.38h, 1.32h, saturate(_FlameLevel));
                half flicker = 1.0h + 0.045h * sin(_Time.y * 8.5h + i.posWS.y * 5.0h);

                half3 shaded = albedo * (0.48h + wrap * 0.62h + fill);
                half3 emissive = albedo * _EmissiveStrength * emissiveMask * glowScale * flicker;
                half3 rim = _RimColor.rgb * fres * _RimStrength * emissiveMask * glowScale * flicker;

                half3 col = shaded + emissive + rim + spec.xxx * 0.42h;
                col = lerp(col, half3(1.0h, 0.96h, 0.82h), _HitFlash);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex VertF
            #pragma fragment FragF
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; half4 vColor : COLOR; };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _UseVertexColor;
                half _EmissiveStrength;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
                half _FlameLevel;
                half _HitFlash;
            CBUFFER_END
            Varyings VertF(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.normalWS = normalize(TransformObjectToWorldNormal(i.normalOS));
                o.vColor = i.color;
                return o;
            }
            half4 FragF(Varyings i) : SV_Target
            {
                half3 a = lerp(_BaseColor.rgb, i.vColor.rgb * _BaseColor.rgb, _UseVertexColor);
                half l = lerp(0.55h, 1.15h, abs(dot(normalize(i.normalWS), normalize(half3(0.4h, 0.7h, -0.55h)))));
                return half4(a * l, 1.0h);
            }
            ENDHLSL
        }
    }
}
