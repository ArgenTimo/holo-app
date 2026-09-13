// Hologram presentation for any skinned mesh (docs/04-presentation.md §4.4).
// One transparent pass, object/world-space effects only, no full-screen pass, no texture samples beyond the avatar's own
// albedo: scanlines and noise are procedural. Per-frame glitch state comes from HologramPresenter via a property block.
// SpatialTerm must stay identical to SpatialMask.Evaluate in C#.
Shader "Holostudio/Hologram"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Colour", Color) = (1, 1, 1, 1)
        [HDR] _AccentColor ("Accent", Color) = (0.35, 0.85, 1.2, 1)
        _AlbedoTint ("Albedo Tint Toward Accent", Range(0, 1)) = 0.6
        _AlphaCentre ("Alpha Centre", Range(0, 1)) = 0.35
        _AlphaEdge ("Alpha Edge", Range(0, 1)) = 0.9
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.5
        _RimIntensity ("Rim Intensity", Float) = 1.6
        _ScanlineDensity ("Scanline Density (per metre)", Float) = 140
        _ScanlineSpeed ("Scanline Speed", Float) = 0.6
        _ScanlineStrength ("Scanline Strength", Range(0, 1)) = 0.35
        _ChromaticAmplitude ("Chromatic Amplitude", Float) = 0.012
        _VertexDisplacement ("Vertex Displacement (m)", Float) = 0.025
        _DisplacementBandSpeed ("Displacement Band Speed", Float) = 1.2
        _TearThreshold ("Tear Threshold", Range(0, 1)) = 0.55
        _TearStrength ("Tear Strength (m)", Float) = 0.06
        _FlickerDepth ("Flicker Depth", Range(0, 1)) = 0.35
        _ThermalHueShift ("Thermal Hue Shift", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Hologram"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _HOLO_DISPLACE
            #pragma multi_compile_local _ _HOLO_TEAR
            #pragma multi_compile_local _ _HOLO_CHROMA

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _AccentColor;
                half _AlbedoTint;
                half _AlphaCentre;
                half _AlphaEdge;
                half _FresnelPower;
                half _RimIntensity;
                float _ScanlineDensity;
                float _ScanlineSpeed;
                half _ScanlineStrength;
                float _ChromaticAmplitude;
                float _VertexDisplacement;
                float _DisplacementBandSpeed;
                half _TearThreshold;
                float _TearStrength;
                half _FlickerDepth;
                half _ThermalHueShift;
            CBUFFER_END

            // Per-frame glitch state (property block).
            float4 _GlitchPoints[4];  // world xyz, radius in metres
            float _GlitchWeights[4];
            float _GlitchGlobal;
            float _GlitchSustained;
            float _GlitchDropout;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            float Hash11(float n)
            {
                return frac(sin(n * 127.1) * 43758.5453);
            }

            // max over points of weight * saturate(1 - d / r)^2 — mirrors SpatialMask.Evaluate.
            float SpatialTerm(float3 positionWS)
            {
                float result = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    float radius = _GlitchPoints[i].w;
                    if (radius <= 0.0) continue;
                    float t = saturate(1.0 - distance(positionWS, _GlitchPoints[i].xyz) / radius);
                    result = max(result, _GlitchWeights[i] * t * t);
                }
                return result;
            }

            float Intensity(float3 positionWS)
            {
                return saturate(_GlitchGlobal + SpatialTerm(positionWS));
            }

            half Scanline(float phase)
            {
                return 1.0 - _ScanlineStrength * (0.5 + 0.5 * sin(phase * 6.28318));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float intensity = Intensity(positionWS);
                float time = _Time.y;

            #if defined(_HOLO_DISPLACE)
                // Offset along the normal inside a moving horizontal noise band.
                float band = frac(positionWS.y * 1.5 - time * _DisplacementBandSpeed);
                float inBand = smoothstep(0.0, 0.08, band) * (1.0 - smoothstep(0.08, 0.16, band));
                float noise = Hash11(floor(positionWS.y * 60.0) + floor(time * 24.0)) * 2.0 - 1.0;
                positionWS += normalWS * (_VertexDisplacement * intensity * inBand * noise);
            #endif

            #if defined(_HOLO_TEAR)
                // Horizontal slices displaced sideways, only in the high intensity range.
                float slice = floor(positionWS.y * 18.0 + floor(time * 12.0) * 7.13);
                float gate = step(_TearThreshold, intensity) * step(0.7, Hash11(slice));
                float3 cameraRight = UNITY_MATRIX_V[0].xyz;
                positionWS += cameraRight * ((Hash11(slice + 3.1) * 2.0 - 1.0) * _TearStrength * gate * intensity);
            #endif

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float intensity = Intensity(input.positionWS);
                float time = _Time.y;

                // Tinted albedo: the character stays recognisable (04 §4.2.1).
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                half luma = dot(albedo.rgb, half3(0.299, 0.587, 0.114));
                half3 tinted = lerp(albedo.rgb, luma * _AccentColor.rgb, _AlbedoTint);

                float nDotV = saturate(dot(normalWS, viewWS));
                half fresnel = pow(1.0 - nDotV, _FresnelPower);

                // Chromatic separation splits procedural layers only, never the albedo (04 §4.4).
                float chroma = 0.0;
            #if defined(_HOLO_CHROMA)
                chroma = _ChromaticAmplitude * intensity;
            #endif
                float phase = input.positionWS.y * _ScanlineDensity - time * _ScanlineSpeed * 10.0;
                float channelShift = chroma * _ScanlineDensity;
                half3 scan = half3(Scanline(phase + channelShift), Scanline(phase), Scanline(phase - channelShift));
                half3 fresnelRgb = half3(
                    pow(1.0 - saturate(nDotV - chroma * 8.0), _FresnelPower),
                    fresnel,
                    pow(1.0 - saturate(nDotV + chroma * 8.0), _FresnelPower));

                half3 colour = tinted * scan + _AccentColor.rgb * fresnelRgb * _RimIntensity;

                // Colour shift toward the accent under thermal load specifically.
                colour = lerp(colour, _AccentColor.rgb * (luma + 0.2), saturate(_GlitchSustained * _ThermalHueShift));

                half alpha = lerp(_AlphaCentre, _AlphaEdge, fresnel) * albedo.a;
                alpha *= 1.0 - _FlickerDepth * intensity * Hash11(floor(time * 30.0) + floor(input.positionWS.y * 40.0));
                alpha *= 1.0 - _GlitchDropout;

                return half4(colour, saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
