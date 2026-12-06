Shader "Ember/URP2D/ForestZone2-Lit"
{
    Properties
    {
        _AlphaTex("Alpha Mask (UV0)", 2D) = "white" {}
        _BakedTex("Baked Lighting Map (UV1)", 2D) = "white" {}
        _BaseColor("Tint Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 0.95)) = 0.62
        _IsVFX("Is Glowing VFX Pass", Range(0.0, 1.0)) = 0.0
        _BrightnessBoost("Baked Brightness", Range(0.5, 3.0)) = 1.55
        _GrayTint("Grayscale Tint", Color) = (0.58, 0.64, 0.76, 1)
        _SaturationBoost("Restored Saturation", Range(0.5, 2.2)) = 1.28
        _EdgeWidth("Restore Edge Width (u)", Range(0.2, 8.0)) = 2.6
        _EdgeGlowColor("Restore Edge Glow", Color) = (0.42, 0.98, 0.88, 1)
        _FogColor("Depth Fog Color", Color) = (0.045, 0.042, 0.068, 1)
        _FogRestoredColor("Restored Fog Color", Color) = (0.14, 0.065, 0.045, 1)
        _FogStartZ("Fog Start Z", Float) = 10.0
        _FogEndZ("Fog End Z", Float) = 52.0
        _FogMax("Max Fog Amount", Range(0.0, 0.95)) = 0.68
        _WindSway("Canopy Wind Sway", Range(0.0, 0.25)) = 0.05
        _DepthRestoreMix("Zone Progress Mix", Range(0.0, 1.0)) = 0.30
        _MinLightFloor("Ambient Fill Floor", Range(0.0, 1.0)) = 0.36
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
            #pragma multi_compile_instancing

            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);
            TEXTURE2D(_BakedTex);
            SAMPLER(sampler_BakedTex);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv0        : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv0        : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                half2 lightingUV  : TEXCOORD2;
                float3 posWS      : TEXCOORD3;
                float3 normalWS   : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _AlphaTex_ST;
                float4 _BakedTex_ST;
                half4 _BaseColor;
                half _Cutoff;
                half _IsVFX;
                half _BrightnessBoost;
                half4 _GrayTint;
                half _SaturationBoost;
                float _EdgeWidth;
                half4 _EdgeGlowColor;
                half4 _FogColor;
                half4 _FogRestoredColor;
                float _FogStartZ;
                float _FogEndZ;
                half _FogMax;
                float _WindSway;
                half _DepthRestoreMix;
                half _MinLightFloor;
            CBUFFER_END

            // Global shader state driven by ColorRestore.cs
            float _EmberRestoreCount;
            float4 _EmberRestoreZones[16];
            float _EmberGlobalRestore;
            float _EmberZoneProgress;
            float4 _EmberSpiritPos; // xy = spiritWS, z = lightRadius, w = glimpse

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 posWS = TransformObjectToWorld(input.positionOS);
                if (_WindSway > 0.0001)
                {
                    float gust = sin(_Time.y * 1.3 + posWS.x * 0.35 + posWS.z * 0.27) * 0.7
                               + cos(_Time.y * 2.1 + posWS.y * 0.65) * 0.3;
                    float hMask = saturate((posWS.y - 3.5) * 0.12);
                    posWS.x += gust * _WindSway * hMask;
                    if (_IsVFX > 0.5h)
                        posWS.y += sin(_Time.y * 2.4 + posWS.x * 0.9 + posWS.z * 0.7) * 0.14;
                }

                o.posWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv0 = TRANSFORM_TEX(input.uv0, _AlphaTex);
                o.uv1 = TRANSFORM_TEX(input.uv1, _BakedTex);
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                return o;
            }

            void EvaluateRestore(float3 posWS, out half mask, out half edgeGlow)
            {
                mask = saturate((half)_EmberGlobalRestore + (half)_EmberZoneProgress * _DepthRestoreMix);
                edgeGlow = 0.0h;

                float wave = sin(posWS.x * 0.68 + posWS.y * 0.52 + posWS.z * 0.32) * 0.55
                           + cos(posWS.x * 1.28 - posWS.y * 0.95 + _Time.y * 0.5) * 0.25;

                int count = (int)_EmberRestoreCount;
                [loop]
                for (int i = 0; i < count && i < 16; i++)
                {
                    float4 z = _EmberRestoreZones[i];
                    if (z.z <= 0.001) continue;
                    float2 dxy = posWS.xy - z.xy;
                    float dz = posWS.z * 0.35;
                    float dist = sqrt(dot(dxy, dxy) + dz * dz) + wave;
                    float w = max(0.25, _EdgeWidth);
                    half m = (half)saturate(1.0 - smoothstep(z.z - w, z.z + w * 0.5, dist));
                    mask = max(mask, m);

                    float band = exp(-pow((dist - z.z) / max(0.45, w * 0.48), 2.0));
                    edgeGlow = max(edgeGlow, (half)(band * z.w));
                }

                // Warm glimpse of fiery Hollow color near Flame Princess's flame
                if (_EmberSpiritPos.z > 0.05 && _EmberSpiritPos.w > 0.001)
                {
                    float2 sd = posWS.xy - _EmberSpiritPos.xy;
                    float distS = sqrt(dot(sd, sd) + posWS.z * posWS.z * 0.22);
                    half glimpse = (half)(saturate(1.0 - distS / (_EmberSpiritPos.z * 1.55)) * _EmberSpiritPos.w);
                    mask = max(mask, glimpse);
                }
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half alphaSample = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, input.uv0).a;
                if (_Cutoff > 0.001h)
                    clip(alphaSample - _Cutoff);

                half3 baked = SAMPLE_TEXTURE2D(_BakedTex, sampler_BakedTex, input.uv1).rgb * _BaseColor.rgb;
                // Lift very dark baked bark silhouettes slightly so trunks read cleanly over cave fog
                half3 lifted = (baked + half3(0.032h, 0.022h, 0.024h)) * _BrightnessBoost;

                half luma = dot(lifted, half3(0.299h, 0.587h, 0.114h));
                half emissiveLantern = saturate((luma - 0.55h) * 2.2h);

                half3 grayRgb = luma.xxx * _GrayTint.rgb;
                half3 richRgb = saturate(lerp(luma.xxx, lifted, _SaturationBoost));

                half restoreMask, edgeGlow;
                EvaluateRestore(input.posWS, restoreMask, edgeGlow);

                // Keep tiny warm hint on baked hanging lanterns & fireflies even in the unlit Hollow!
                half effectiveMask = max(restoreMask, emissiveLantern * 0.45h + _IsVFX * 0.65h);
                half3 albedo = lerp(grayRgb, richRgb, saturate(effectiveMask));

                // Gentle 3D shading
                half3 n = normalize(input.normalWS);
                half hemi = saturate(n.y * 0.5h + 0.5h);
                half shade = lerp(0.76h, 1.16h, hemi);

                // Direct 3D warm firelight cast from Flame Princess onto deep Hollow trunks & foliage
                float3 toFlame = float3(_EmberSpiritPos.xy, -0.6) - input.posWS;
                float dFlame = length(toFlame);
                float flameRange = max(3.5, _EmberSpiritPos.z * 2.6);
                half flameAtten = (half)pow(saturate(1.0 - dFlame / flameRange), 1.65);
                half3 flameGlow = (albedo + half3(0.06h, 0.04h, 0.02h)) * half3(1.25h, 0.72h, 0.34h) * flameAtten * 0.85h;

                half flicker = _IsVFX > 0.5h
                    ? (0.85h + 0.25h * (half)sin(_Time.y * 4.8 + input.posWS.x * 2.1 + input.posWS.y * 1.7))
                    : 1.0h;

                // Blend with URP 2D Light2D screen-space lighting
                SurfaceData2D sData;
                InputData2D iData;
                InitializeSurfaceData(albedo * shade, 1.0h, half4(1,1,1,1), half3(0,0,1), sData);
                InitializeInputData(input.uv1, input.lightingUV, iData);
                half4 lit2D = CombinedShapeLightShared(sData, iData);

                half selfEmit = max(_MinLightFloor, max(emissiveLantern * 1.15h, _IsVFX * 1.35h));
                half3 color = max(lit2D.rgb, albedo * shade * selfEmit) * flicker + flameGlow;
                color += _EdgeGlowColor.rgb * edgeGlow * 0.55h;

                half fogT = (half)saturate((input.posWS.z - _FogStartZ) / max(1.0, _FogEndZ - _FogStartZ)) * _FogMax;
                half3 fogCol = lerp(_FogColor.rgb, _FogRestoredColor.rgb, saturate((half)_EmberZoneProgress * 0.75h + (half)_EmberGlobalRestore));
                color = lerp(color, fogCol, fogT * (1.0h - _IsVFX * 0.5h));

                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
