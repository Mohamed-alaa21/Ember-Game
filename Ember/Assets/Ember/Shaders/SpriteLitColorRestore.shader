Shader "Ember/URP2D/Sprite-Lit-ColorRestore"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _GrayTint("Grayscale Tint", Color) = (0.72, 0.76, 0.84, 1)
        _SaturationBoost("Restored Saturation", Range(0.5, 2.0)) = 1.24
        _EdgeWidth("Restore Edge Width (u)", Range(0.1, 6.0)) = 1.8
        _EdgeGlowColor("Restore Edge Glow", Color) = (0.42, 0.96, 0.86, 1)
        _WindSway("Wind Sway Amplitude", Range(0.0, 0.25)) = 0.0
        _WindSpeed("Wind Sway Speed", Range(0.0, 6.0)) = 1.8
        _ParallaxRestoreScale("Global/Parallax Restore Mix", Range(0.0, 1.0)) = 0.0
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float3 emberWorldPos : TEXCOORD5;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GrayTint;
                half _SaturationBoost;
                half _EdgeWidth;
                half4 _EdgeGlowColor;
                float _WindSway;
                float _WindSpeed;
                float _ParallaxRestoreScale;
            CBUFFER_END

            // Driven globally by ColorRestore.cs
            float _EmberRestoreCount;
            float4 _EmberRestoreZones[16]; // xy = centerWS, z = radius, w = edgeGlowIntensity
            float _EmberGlobalRestore;     // 0..1 across entire map
            float _EmberZoneProgress;      // 0..1 fraction of Dead Spirits awake (softly tints distant parallax)
            float4 _EmberSpiritPos;        // xy = spiritWS, z = lightRadius, w = glimpseStrength

            void EvaluateColorRestore(float2 posWS, out half restoreMask, out half edgeGlow)
            {
                restoreMask = saturate(_EmberGlobalRestore + _EmberZoneProgress * _ParallaxRestoreScale * 0.85);
                edgeGlow = 0.0h;

                // Subtle organic radial noise along circle borders
                float wave = sin(posWS.x * 0.85 + posWS.y * 0.65) * 0.42
                           + cos(posWS.x * 1.6 - posWS.y * 1.3 + _Time.y * 0.6) * 0.22;

                int count = (int)_EmberRestoreCount;
                [loop]
                for (int i = 0; i < count && i < 16; i++)
                {
                    float4 z = _EmberRestoreZones[i];
                    if (z.z <= 0.001) continue;
                    float dist = length(posWS - z.xy) + wave;
                    float w = max(0.15, (float)_EdgeWidth);
                    half m = (half)saturate(1.0 - smoothstep(z.z - w, z.z + w * 0.45, dist));
                    restoreMask = max(restoreMask, m);

                    // Expanding luminous restoration ring right along the boundary
                    float band = exp(-pow((dist - z.z) / max(0.35, w * 0.45), 2.0));
                    edgeGlow = max(edgeGlow, (half)(band * z.w));
                }

                // Faint warm glimpse of color immediately inside the Spirit's flickering flame
                if (_EmberSpiritPos.z > 0.05 && _EmberSpiritPos.w > 0.001)
                {
                    float sd = length(posWS - _EmberSpiritPos.xy);
                    half glimpse = (half)(saturate(1.0 - sd / (_EmberSpiritPos.z * 0.95)) * _EmberSpiritPos.w);
                    restoreMask = max(restoreMask, glimpse);
                }
            }

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 ws = TransformObjectToWorld(input.positionOS);
                if (_WindSway > 0.0001)
                {
                    float swayWeight = saturate(input.uv.y);
                    float gust = sin(_Time.y * _WindSpeed + ws.x * 0.9) * 0.7
                               + sin(_Time.y * _WindSpeed * 2.1 + ws.x * 1.7) * 0.3;
                    input.positionOS.x += gust * _WindSway * swayWeight * swayWeight;
                    ws = TransformObjectToWorld(input.positionOS);
                }

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.emberWorldPos = ws;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 main = input.color * tex;

                half luma = dot(main.rgb, half3(0.299h, 0.587h, 0.114h));
                half3 grayRgb = luma.xxx * _GrayTint.rgb;
                half3 richRgb = saturate(lerp(luma.xxx, main.rgb, _SaturationBoost));

                half restoreMask, edgeGlow;
                EvaluateColorRestore(input.emberWorldPos.xy, restoreMask, edgeGlow);
                half3 albedo = lerp(grayRgb, richRgb, restoreMask);

                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(albedo, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                // Emissive teal-gold shimmer along expanding color restoration wave
                lit.rgb += _EdgeGlowColor.rgb * edgeGlow * main.a * 0.75h;
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GrayTint;
                half _SaturationBoost;
                half _EdgeWidth;
                half4 _EdgeGlowColor;
                float _WindSway;
                float _WindSpeed;
                float _ParallaxRestoreScale;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                SetUpSpriteInstanceProperties();
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue" = "Transparent" "RenderType" = "Transparent" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GrayTint;
                half _SaturationBoost;
                half _EdgeWidth;
                half4 _EdgeGlowColor;
                float _WindSway;
                float _WindSpeed;
                float _ParallaxRestoreScale;
            CBUFFER_END

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                return CommonUnlitFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
