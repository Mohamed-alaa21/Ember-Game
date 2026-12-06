Shader "Ember/URP2D/Mesh-Lit-ColorRestore"
{
    Properties
    {
        _MainTex("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 0.95)) = 0.0
        _GrayTint("Grayscale Tint", Color) = (0.72, 0.77, 0.86, 1)
        _SaturationBoost("Restored Saturation", Range(0.5, 2.2)) = 1.42
        _EdgeWidth("Restore Edge Width (u)", Range(0.2, 8.0)) = 2.4
        _EdgeGlowColor("Restore Edge Glow", Color) = (0.42, 0.98, 0.88, 1)
        _FogColor("Depth Fog Color", Color) = (0.085, 0.112, 0.165, 1)
        _FogStartZ("Fog Start Z", Float) = 6.0
        _FogEndZ("Fog End Z", Float) = 38.0
        _FogMax("Max Fog Amount", Range(0.0, 0.95)) = 0.72
        _WindSway("Wind Sway", Range(0.0, 0.2)) = 0.0
        _DepthRestoreMix("Zone Progress Mix", Range(0.0, 1.0)) = 0.25
        _MinLightFloor("Ambient Fill Floor", Range(0.0, 0.8)) = 0.22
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half2 lightingUV  : TEXCOORD1;
                float3 posWS      : TEXCOORD2;
                float3 normalWS   : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;
                half _Cutoff;
                half4 _GrayTint;
                half _SaturationBoost;
                float _EdgeWidth;
                half4 _EdgeGlowColor;
                half4 _FogColor;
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
                    float gust = sin(_Time.y * 1.45 + posWS.x * 0.42 + posWS.z * 0.31) * 0.7
                               + cos(_Time.y * 2.4 + posWS.y * 0.8) * 0.3;
                    float hMask = saturate((posWS.y - 2.5) * 0.14);
                    posWS.x += gust * _WindSway * hMask;
                }

                o.posWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                return o;
            }

            void EvaluateRestore(float3 posWS, out half mask, out half edgeGlow)
            {
                mask = saturate((half)_EmberGlobalRestore + (half)_EmberZoneProgress * _DepthRestoreMix);
                edgeGlow = 0.0h;

                float wave = sin(posWS.x * 0.72 + posWS.y * 0.58 + posWS.z * 0.35) * 0.55
                           + cos(posWS.x * 1.35 - posWS.y * 1.05 + _Time.y * 0.55) * 0.25;

                int count = (int)_EmberRestoreCount;
                [loop]
                for (int i = 0; i < count && i < 16; i++)
                {
                    float4 z = _EmberRestoreZones[i];
                    if (z.z <= 0.001) continue;
                    // Radial distance in XY with gentle Z falloff so background forest blooms along with foreground
                    float2 dxy = posWS.xy - z.xy;
                    float dz = posWS.z * 0.42;
                    float dist = sqrt(dot(dxy, dxy) + dz * dz) + wave;
                    float w = max(0.25, _EdgeWidth);
                    half m = (half)saturate(1.0 - smoothstep(z.z - w, z.z + w * 0.5, dist));
                    mask = max(mask, m);

                    float band = exp(-pow((dist - z.z) / max(0.45, w * 0.48), 2.0));
                    edgeGlow = max(edgeGlow, (half)(band * z.w));
                }

                // Warm subtle glimpse of forest color near Flame Princess's light
                if (_EmberSpiritPos.z > 0.05 && _EmberSpiritPos.w > 0.001)
                {
                    float2 sd = posWS.xy - _EmberSpiritPos.xy;
                    float distS = sqrt(dot(sd, sd) + posWS.z * posWS.z * 0.32);
                    half glimpse = (half)(saturate(1.0 - distS / (_EmberSpiritPos.z * 1.35)) * _EmberSpiritPos.w);
                    mask = max(mask, glimpse);
                }
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 baseCol = tex * _BaseColor;

                if (_Cutoff > 0.001h)
                    clip(baseCol.a - _Cutoff);

                // World-space grayscale -> lush color restoration (SRS 2.2, 6.3)
                half luma = dot(baseCol.rgb, half3(0.299h, 0.587h, 0.114h));
                half3 grayRgb = luma.xxx * _GrayTint.rgb;
                half3 richRgb = saturate(lerp(luma.xxx, baseCol.rgb, _SaturationBoost));

                half restoreMask, edgeGlow;
                EvaluateRestore(input.posWS, restoreMask, edgeGlow);
                half3 albedo = lerp(grayRgb, richRgb, restoreMask);

                // Soft 3D hemisphere + moonlit directional shading so pine trees & floor hills read with rich depth
                half3 n = normalize(input.normalWS);
                half3 keyDir = normalize(half3(0.32h, 0.82h, -0.48h));
                half ndl = abs(dot(n, keyDir)); // abs handles double-sided foliage cards cleanly
                half hemi = saturate(n.y * 0.5h + 0.5h);
                half shade3D = lerp(0.56h, 1.18h, ndl * 0.65h + hemi * 0.35h);

                // Direct 3D warm point-light falloff from Flame Princess's flame so nearby 3D trunks & needles catch warm firelight!
                float3 toFlame = float3(_EmberSpiritPos.xy, -0.6) - input.posWS;
                float dFlame = length(toFlame);
                float flameRange = max(2.2, _EmberSpiritPos.z * 2.1);
                half flameAtten = (half)pow(saturate(1.0 - dFlame / flameRange), 1.8);
                half3 flameContrib = albedo * half3(1.15h, 0.68h, 0.30h) * flameAtten * 0.92h;

                // Combine with URP 2D Light2D screen-space lighting buffer
                SurfaceData2D sData;
                InputData2D iData;
                InitializeSurfaceData(albedo * shade3D, 1.0h, half4(1,1,1,1), half3(0,0,1), sData);
                InitializeInputData(input.uv, input.lightingUV, iData);
                half4 lit2D = CombinedShapeLightShared(sData, iData);

                half3 color = max(lit2D.rgb, albedo * shade3D * _MinLightFloor) + flameContrib;

                // Expanding teal-gold shimmer wave right along the restoration circle boundary
                color += _EdgeGlowColor.rgb * edgeGlow * 0.55h;

                // Soft atmospheric Z-depth fog (warms gently as forest color returns!)
                half fogT = (half)saturate((input.posWS.z - _FogStartZ) / max(1.0, _FogEndZ - _FogStartZ)) * _FogMax;
                half3 fogRestored = lerp(_FogColor.rgb, half3(0.11h, 0.19h, 0.21h), saturate((half)_EmberZoneProgress * 0.7h + (half)_EmberGlobalRestore));
                color = lerp(color, fogRestored, fogT);

                return half4(color, 1.0h);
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;
                half _Cutoff;
                half4 _GrayTint;
                half _SaturationBoost;
                float _EdgeWidth;
                half4 _EdgeGlowColor;
                half4 _FogColor;
                float _FogStartZ;
                float _FogEndZ;
                half _FogMax;
                float _WindSway;
                half _DepthRestoreMix;
                half _MinLightFloor;
            CBUFFER_END

            Varyings VertF(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.normalWS = normalize(TransformObjectToWorldNormal(i.normalOS));
                return o;
            }
            half4 FragF(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _BaseColor;
                if (_Cutoff > 0.001h) clip(c.a - _Cutoff);
                half l = lerp(0.55h, 1.1h, abs(dot(normalize(i.normalWS), normalize(half3(0.3h, 0.8h, -0.5h)))));
                return half4(c.rgb * l, 1.0h);
            }
            ENDHLSL
        }
    }
}
