// Markers that stay visible through parts: solid where you can see them,
// faint where they're hidden inside the build (e.g. the balance point inside a fuselage).
// Used by the centre of mass / centre of lift markers in Build mode.
Shader "SkyForge/Marker"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.8, 0.2, 1)
        _HiddenAlpha ("Hidden Alpha", Range(0, 1)) = 0.65
    }

    SubShader
    {
        // Drawn after everything else, so the "hidden" pass can test against the parts already drawn.
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _HiddenAlpha;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }

        // Simple fixed shading (no real lights), just enough to look round.
        half3 Shade(float3 normalWS)
        {
            half light = saturate(dot(normalize(normalWS), normalize(float3(0.4, 0.8, -0.3))));
            return _Color.rgb * lerp(0.55, 1.0, light);
        }
        ENDHLSL

        // Pass 1: the parts of the marker hidden behind something, see-through.
        Pass
        {
            Name "Hidden"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Greater
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return half4(Shade(input.normalWS), _HiddenAlpha); }
            ENDHLSL
        }

        // Pass 2: the visible parts, solid.
        Pass
        {
            Name "Visible"
            Tags { "LightMode" = "UniversalForward" }
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return half4(Shade(input.normalWS), 1); }
            ENDHLSL
        }
    }
}
