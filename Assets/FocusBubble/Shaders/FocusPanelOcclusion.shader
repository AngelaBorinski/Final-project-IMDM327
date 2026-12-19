// Focus Bubble panel shader.
// Keeps everything inside the ring visible:
//  1. Depth API (Meta Environment Depth): wherever the real room (your hands, desk, objects) is closer
//     than the wall, the wall is hidden. Enabled by the Environment Depth object in the scene.
//  2. Backup hand cutout: the wall also fades around your tracked hands / controllers, so they stay
//     visible even if depth data is not available yet.
// Uses vertex colours so the panel keeps its gradient and fade.
Shader "FocusBubble/FocusPanelOcclusion"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _BaseMap("Base Map", 2D) = "white" {}
    }

    SubShader
    {
        PackageRequirements
        {
            "com.unity.render-pipelines.universal": "14.0"
        }
        Tags { "RenderType" = "Transparent" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        // Premultiplied-style blend so it composites correctly over passthrough
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            // Enabled globally by EnvironmentDepthManager (HardOcclusion or SoftOcclusion)
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                META_DEPTH_VERTEX_OUTPUT(1)
                float3 wallPosWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
            CBUFFER_END

            // Set every frame by DeskBoundary: xyz = hand / controller position, w = cutout radius (0 = off)
            float4 _FB_HandL;
            float4 _FB_HandR;

            // How much the wall is hidden by one hand: 1 = fully hidden along the line of sight to the hand
            float HandCut(float3 cam, float3 wall, float4 hand)
            {
                if (hand.w <= 0.0) return 0.0;
                float3 ray = wall - cam;
                float len2 = max(dot(ray, ray), 1e-5);
                float t = dot(hand.xyz - cam, ray) / len2;    // 0 at the eye, 1 at the wall
                if (t <= 0.0 || t >= 1.0) return 0.0;          // hand behind you or beyond the wall
                float3 closest = cam + ray * t;
                float d = distance(hand.xyz, closest);
                // Radius shrinks with distance so the hole matches the hand's size on screen
                return 1.0 - smoothstep(hand.w * 0.7, hand.w, d);
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                output.positionCS = TransformObjectToHClip(input.vertex.xyz);
                output.wallPosWS = TransformObjectToWorld(input.vertex.xyz);

                // World position for comparing the wall's depth with the real room's depth
                META_DEPTH_INITIALIZE_VERTEX_OUTPUT(output, input.vertex);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 finalColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor * input.color;

                // Backup cutout around hands / controllers
                float3 cam = GetCameraPositionWS();
                float cut = max(HandCut(cam, input.wallPosWS, _FB_HandL), HandCut(cam, input.wallPosWS, _FB_HandR));
                finalColor.a *= 1.0 - cut;

                // Depth API: hide the wall wherever the real room is closer than it
                META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY(input, finalColor, 0);

                clip(finalColor.a - 0.002);
                return finalColor;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
