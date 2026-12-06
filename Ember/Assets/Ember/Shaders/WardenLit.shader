Shader "Ember/URP2D/Warden-Lit"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _RimColor("Light-Radius Rim Color", Color) = (0.74, 0.86, 1.0, 1)
        _WarmRimColor("Flame Rim Color", Color) = (1.0, 0.68, 0.36, 1)
        _RimThickness("Rim Thickness (px)", Range(0.5, 6.0)) = 2.6
        _BaseRim("Ambient Rim Strength", Range(0.0, 1.0)) = 0.24
        _FlameRim("Spirit-Light Rim Strength", Range(0.0, 2.0)) = 0.85
        _HitFlash("Hit Flash", Range(0.0, 1.0)) = 0.0
        _StaggerAmount("Stagger Crack Glow", Range(0.0, 1.0)) = 0.0
        _ChargeGlow("Charge Aggro Glow", Range(0.0, 1.0)) = 0.0
        _DispelAmount("Dispel Shatter Dissolve", Range(0.0, 1.0)) = 0.0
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

            float4 _MainTex_TexelSize;
            float4 _EmberSpiritPos; // xy = spiritWS, z = lightRadius, w = glimpse

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _RimColor;
                half4 _WarmRimColor;
                float _RimThickness;
                half _BaseRim;
                half _FlameRim;
                half _HitFlash;
                half _StaggerAmount;
                half _ChargeGlow;
                half _DispelAmount;
            CBUFFER_END

            // Simple hash for volcanic glass fracture cells
            float GlassHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float GlassNoise(float2 uv)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                float a = GlassHash(i);
                float b = GlassHash(i + float2(1, 0));
                float c = GlassHash(i + float2(0, 1));
                float d = GlassHash(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.emberWorldPos = TransformObjectToWorld(input.positionOS);
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 main = input.color * tex;

                // Angular glass dissolve when dispelled
                float cell = GlassNoise(input.uv * 11.0) * 0.65 + GlassNoise(input.uv * 27.0) * 0.35;
                half dispelEdge = 0.0h;
                if (_DispelAmount > 0.001h)
                {
                    clip(cell - _DispelAmount);
                    dispelEdge = (half)saturate(1.0 - (cell - _DispelAmount) / 0.14);
                }

                // 4-tap silhouette rim detection (NFR-04: readable in darkest areas!)
                float2 stepUV = _MainTex_TexelSize.xy * _RimThickness;
                half aMin = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(stepUV.x, 0)).a;
                aMin = min(aMin, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - float2(stepUV.x, 0)).a);
                aMin = min(aMin, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0, stepUV.y)).a);
                aMin = min(aMin, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - float2(0, stepUV.y)).a);
                half rim = saturate(tex.a - aMin) * main.a;

                // Distance to Spirit's flame light
                float distToSpirit = length(input.emberWorldPos.xy - _EmberSpiritPos.xy);
                float lightRange = max(1.8, _EmberSpiritPos.z * 1.65);
                half nearSpirit = (half)saturate(1.0 - distToSpirit / lightRange);

                // Glowing volcanic amber cracks while staggered
                half crack = 0.0h;
                if (_StaggerAmount > 0.01h)
                {
                    float ridge = abs(GlassNoise(input.uv * 15.0) - 0.5);
                    float pulse = 0.72 + 0.28 * sin(_Time.y * 12.0);
                    crack = (half)(saturate(1.0 - ridge / 0.075) * _StaggerAmount * pulse);
                }

                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);

                half3 rimTint = lerp(_RimColor.rgb, _WarmRimColor.rgb, nearSpirit * 0.75h);
                rimTint = lerp(rimTint, half3(1.0h, 0.35h, 0.25h), _ChargeGlow * 0.7h);
                lit.rgb += rimTint * rim * (_BaseRim + nearSpirit * _FlameRim + _ChargeGlow * 0.55h);
                lit.rgb += half3(1.0h, 0.58h, 0.16h) * crack * main.a * 1.25h;
                lit.rgb += half3(0.55h, 0.96h, 1.0h) * dispelEdge * main.a * 1.5h;
                lit.rgb = lerp(lit.rgb, half3(1.0h, 0.94h, 0.80h), _HitFlash * main.a);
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
                half4 _RimColor;
                half4 _WarmRimColor;
                float _RimThickness;
                half _BaseRim;
                half _FlameRim;
                half _HitFlash;
                half _StaggerAmount;
                half _ChargeGlow;
                half _DispelAmount;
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
                half4 _RimColor;
                half4 _WarmRimColor;
                float _RimThickness;
                half _BaseRim;
                half _FlameRim;
                half _HitFlash;
                half _StaggerAmount;
                half _ChargeGlow;
                half _DispelAmount;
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
