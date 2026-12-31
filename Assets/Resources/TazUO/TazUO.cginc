// Shared by the Unity versions of TazUO's shaders. GraphicsDevice.cs in TazUO.Mobile sets every _Xna value.
#ifndef TAZUO_INCLUDED
#define TAZUO_INCLUDED

float4 _XnaViewport; // x, y, width, height in target pixels, from the top left
float4 _XnaScissor;  // left, top, right, bottom in target pixels
float4 _XnaTarget;   // width, height

struct XnaVertex
{
    float4 Position : POSITION;
    float3 Normal : NORMAL;
    float3 TexCoord : TEXCOORD0;
    float3 Hue : TEXCOORD1;
};

struct XnaPixel
{
    float4 Position : SV_POSITION;
    float3 TexCoord : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 Hue : TEXCOORD2;
    float2 Target : TEXCOORD3; // position in target pixels, for clipping
};

// Places an XNA clip position (y up, z from 0 to w) inside the viewport on the current target.
// Every target keeps its top row first, on every graphics API.
float4 XnaToTarget(float4 clip, out float2 target)
{
    target = _XnaViewport.xy + float2(clip.x / clip.w + 1, 1 - clip.y / clip.w) * 0.5 * _XnaViewport.zw;

    float4 result;
    result.x = (target.x / _XnaTarget.x * 2 - 1) * clip.w;
    result.y = (1 - target.y / _XnaTarget.y * 2) * clip.w;
    result.w = clip.w;

#if !UNITY_UV_STARTS_AT_TOP
    result.y = -result.y; // OpenGL stores the bottom row first
#endif

#if defined(UNITY_REVERSED_Z)
    result.z = clip.w - clip.z;
#elif defined(SHADER_API_GLCORE) || defined(SHADER_API_GLES3) || defined(SHADER_API_GLES)
    result.z = clip.z * 2 - clip.w;
#else
    result.z = clip.z;
#endif

    return result;
}

void XnaClip(float2 target)
{
    if (target.x < _XnaScissor.x || target.y < _XnaScissor.y || target.x >= _XnaScissor.z || target.y >= _XnaScissor.w)
        discard;
}

#endif
