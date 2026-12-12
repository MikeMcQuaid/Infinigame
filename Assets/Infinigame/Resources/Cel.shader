Shader "Infinigame/Cel"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Cel shading"
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "Cel.hlsl"

            float EyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                return unity_OrthoParams.w > 0 ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw, _ZBufferParams);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0);
                float depth = EyeDepth(uv);
                // The sky and distant worlds have their own lighting and no close ink detail.
                if (depth >= min(360.0, _ProjectionParams.z)) return scene;

                float4 surface = LOAD_TEXTURE2D_X(_CameraNormalsTexture, uint2(input.positionCS.xy));
                float2 pixel = max(1.0, round(_ScaledScreenParams.y / 600.0)) / _ScaledScreenParams.xy;
                float2 dx = float2(pixel.x, 0), dy = float2(0, pixel.y);

                // Opposing taps cancel a smooth slope. Ink the near side of a break in depth.
                float4 gaps = float4(EyeDepth(uv - dx), EyeDepth(uv + dx), EyeDepth(uv - dy), EyeDepth(uv + dy)) / depth - 1;
                float contour = smoothstep(0.012, 0.05, max(gaps.x + gaps.y, gaps.z + gaps.w));
                float3 across = SampleSceneNormals(uv + dx) - SampleSceneNormals(uv - dx);
                float3 along = SampleSceneNormals(uv + dy) - SampleSceneNormals(uv - dy);
                float crease = smoothstep(0.5, 1.8, max(dot(across, across), dot(along, along)));
                // Keep a blade of grass or a thin instrument needle from turning solid black.
                float narrow = smoothstep(0.01, 0.05, max(min(gaps.x, gaps.y), min(gaps.z, gaps.w)));
                narrow = max(narrow, -surface.a * (1 - smoothstep(8, 40, depth)));
                float ink = max(0.97 * contour, 0.85 * crease) * (1 - 0.82 * narrow);

                // Replace the smooth falloff with blocks of cooler shade and warm sunlight.
                float light = saturate(dot(surface.xyz, _MainLightPosition.xyz));
                float band = CelLight(light);
                half3 tone = scene.rgb * (0.22 + band) / (0.22 + light);
                tone *= lerp(half3(0.86, 0.93, 1.10), half3(1.12, 1.04, 0.94), band);
                // Lift reflected light under armour and inside burrows without raising the black point.
                tone += 0.14 * sqrt(max(0, tone)) * (1 - smoothstep(0, 0.2, Luminance(tone)));
                tone = max(0, lerp(Luminance(tone).xxx, tone, 1.14));
                tone = lerp(tone, half3(0.002, 0.003, 0.008), ink);
                float detail = (1 - smoothstep(45, 360, depth)) * (1 - smoothstep(0.9, 2.0, Luminance(scene.rgb)));
                return half4(lerp(scene.rgb, tone, detail), scene.a);
            }
            ENDHLSL
        }
    }
}
