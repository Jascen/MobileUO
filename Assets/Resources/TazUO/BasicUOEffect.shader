// Unity version of TazUO's IsometricWorld.fx. When the TazUO pin moves, compare the two.
Shader "TazUO/BasicUOEffect"
{
    Properties
    {
        _Texture1 ("Hues", 2D) = "white" {}
        _Texture2 ("Light colours", 2D) = "white" {}
        _Texture0 ("Texture", 2D) = "white" {}
        [HideInInspector] _SrcColor ("", Float) = 1
        [HideInInspector] _DstColor ("", Float) = 0
        [HideInInspector] _OpColor ("", Float) = 0
        [HideInInspector] _SrcAlpha ("", Float) = 1
        [HideInInspector] _DstAlpha ("", Float) = 0
        [HideInInspector] _OpAlpha ("", Float) = 0
        [HideInInspector] _ColorMask ("", Float) = 15
        [HideInInspector] _ZTest ("", Float) = 8
        [HideInInspector] _ZWrite ("", Float) = 0
        [HideInInspector] _StencilComp ("", Float) = 8
        [HideInInspector] _StencilRef ("", Float) = 0
        [HideInInspector] _StencilRead ("", Float) = 255
        [HideInInspector] _StencilWrite ("", Float) = 0
        [HideInInspector] _StencilPass ("", Float) = 0
        [HideInInspector] _StencilFail ("", Float) = 0
        [HideInInspector] _StencilZFail ("", Float) = 0
    }

    SubShader
    {
        Pass
        {
            Cull Off
            Blend [_SrcColor] [_DstColor], [_SrcAlpha] [_DstAlpha]
            BlendOp [_OpColor], [_OpAlpha]
            ColorMask [_ColorMask]
            ZTest [_ZTest]
            ZWrite [_ZWrite]

            Stencil
            {
                Ref [_StencilRef]
                ReadMask [_StencilRead]
                WriteMask [_StencilWrite]
                Comp [_StencilComp]
                Pass [_StencilPass]
                Fail [_StencilFail]
                ZFail [_StencilZFail]
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "TazUO.cginc"

            #define NONE 0
            #define HUED 1
            #define PARTIAL_HUED 2
            #define HUE_TEXT_NO_BLACK 3
            #define HUE_TEXT 4
            #define LAND 5
            #define LAND_COLOR 6
            #define SPECTRAL 7
            #define SHADOW 8
            #define LIGHTS 9
            #define EFFECT_HUED 10
            #define OUTLINE 11
            #define GUMP 20

            static const float3 LIGHT_DIRECTION = float3(0.0f, 1.0f, 1.0f);

            static const float HUE_ROWS = 1024;
            static const float HUE_COLUMNS = 16;
            static const float HUE_WIDTH = 32;
            static const float HUES_PER_TEXTURE = HUE_ROWS * HUE_COLUMNS;

            sampler2D _Texture0; // what is being drawn
            sampler2D _Texture1; // hues
            sampler2D _Texture2; // light colours
            float4x4 MatrixTransform;
            float4x4 WorldMatrix;
            float2 Viewport;
            float Brightlight;
            float2 TexelSize;

            float3 get_rgb(float gray, float hue)
            {
                float halfPixelX = (1.0f / (HUE_COLUMNS * HUE_WIDTH)) * 0.5f;
                float hueColumnWidth = 1.0f / HUE_COLUMNS;
                float hueStart = frac(hue / HUE_COLUMNS);

                float xPos = hueStart + gray / HUE_COLUMNS;
                xPos = clamp(xPos, hueStart + halfPixelX, hueStart + hueColumnWidth - halfPixelX);
                //float yPos = (hue % HUES_PER_TEXTURE) / (HUES_PER_TEXTURE - 1);
                float yPos = ((float)(hue % HUES_PER_TEXTURE)) / (float)(HUES_PER_TEXTURE - 1);
                return tex2Dlod(_Texture1, float4(xPos, yPos, 0, 0)).rgb;
            }

            float get_light(float3 norm)
            {
                float3 light = normalize(LIGHT_DIRECTION);
                float3 normal = normalize(norm);
                float base = (max(dot(normal, light), 0.0f) / 2.0f) + 0.5f;

                // At 45 degrees (the angle the flat tiles are lit at) it must come out
                // to (cos(45) / 2) + 0.5 or 0.85355339...
                return base + ((Brightlight * (base - 0.85355339f)) - (base - 0.85355339f));
            }

            float3 get_colored_light(float shader, float gray)
            {
                float2 texcoord = float2(gray, (shader - 0.5) / 63);

                return tex2Dlod(_Texture2, float4(texcoord, 0, 0)).rgb;
            }

            XnaPixel vert(XnaVertex IN)
            {
                XnaPixel OUT;

                float4 position = mul(MatrixTransform, mul(WorldMatrix, float4(IN.Position.xyz, 1)));
                // The original shifts everything by a quarter pixel here, a correction for Direct3D 9. On
                // today's graphics APIs it only blurs neighbouring atlas pixels into the edges.

                OUT.Position = XnaToTarget(position, OUT.Target);
                OUT.TexCoord = IN.TexCoord;
                OUT.Normal = IN.Normal;
                OUT.Hue = IN.Hue;

                return OUT;
            }

            float4 frag(XnaPixel IN) : SV_Target
            {
                XnaClip(IN.Target);

                float4 color = tex2D(_Texture0, IN.TexCoord.xy);

                int mode = int(IN.Hue.y + 0.5);

                if (mode == OUTLINE)
                {
                    if (color.a > 0.0f) discard;

                    // Use a fixed thickness
                    const int thickness = 1;

                    for (int x = -thickness; x <= thickness; x++)
                    {
                        for (int y = -thickness; y <= thickness; y++)
                        {
                            float2 offset = float2(x, y) * TexelSize;

                            // 2. Use tex2Dlod to avoid the "Gradient Instruction" warning
                            // float4(UV, 0, MipLevel)
                            float4 neighbour = tex2Dlod(_Texture0, float4(IN.TexCoord.xy + offset, 0, 0));

                            if (neighbour.a > 0.0f)
                            {
                                return float4(IN.Normal.rgb, IN.Hue.z);
                            }
                        }
                    }
                    discard;
                }

                if (color.a == 0.0f)
                    discard;
                float alpha = IN.Hue.z;

                if (mode == NONE)
                {
                    return color * alpha;
                }

                float hue = IN.Hue.x;

                if (mode >= GUMP)
                {
                    mode -= GUMP;

                    if (color.r < 0.02f)
                    {
                        hue = 0;
                    }
                }

                if (mode == HUED || (mode == PARTIAL_HUED && color.r == color.g && color.r == color.b))
                {
                    color.rgb = get_rgb(color.r, hue);
                }
                else if (mode == HUE_TEXT_NO_BLACK)
                {
                    if (color.r > 0.04f || color.g > 0.04f || color.b > 0.04f)
                    {
                        color.rgb *= get_rgb(1.0f, hue);
                    }
                }
                else if (mode == HUE_TEXT)
                {
                    // 31 is max red, so this is just selecting the color of the darkest pixel in the hue
                    //color.rgb = get_rgb(1.0f, hue);
                    color.rgb = color.rgb * IN.Normal;
                }
                else if (mode == LAND)
                {
                    color.rgb *= get_light(IN.Normal);
                }
                else if (mode == LAND_COLOR)
                {
                    color.rgb = get_rgb(color.r, hue) * get_light(IN.Normal);
                }
                else if (mode == SPECTRAL)
                {
                    alpha = 1.0f - (color.r * 1.5f);
                    color.r = 0;
                    color.g = 0;
                    color.b = 0;
                }
                else if (mode == SHADOW)
                {
                    alpha = 0.4f;
                    color.r = 0;
                    color.g = 0;
                    color.b = 0;
                }
                else if (mode == LIGHTS)
                {
                    color.rgb = get_colored_light(IN.Hue.x - 1, color.r);
                }
                else if (mode == EFFECT_HUED)
                {
                    color.rgb = get_rgb(color.g, hue);
                }

                return color * alpha;
            }
            ENDHLSL
        }
    }
}
