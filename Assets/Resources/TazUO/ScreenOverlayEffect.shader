// Unity version of TazUO's ScreenOverlay.fx. When the TazUO pin moves, compare the two.
// Each technique of the original is a pass of the same name; ScreenOverlayEffect.cs picks one by that name.
Shader "TazUO/ScreenOverlayEffect"
{
    Properties
    {
        _Texture0 ("Noise", 2D) = "white" {}
        _Texture3 ("The frame before this layer", 2D) = "black" {}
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

    HLSLINCLUDE
    #pragma target 3.0
    #include "UnityCG.cginc"
    #include "TazUO.cginc"

    sampler2D _Texture0; // noise
    sampler2D _Texture3; // the frame before this layer, for the techniques that distort it
    float4x4 MatrixTransform;

    // ---- Shape: where on screen the effect lives -------------------------------
    float2 Center;        // vignette centre in screen uv; (0.5, 0.5) is the middle
    float2 WobbleFreq;     // rate Center drifts at, in Hz per axis; 0 holds that axis still
    float  WobbleAmp;      // peak drift of Center, in screen uv
    float2 AspectScale;   // (1, height/width); keeps the radial falloff circular
    float  Reach;         // how far in from the edge the effect extends; larger = thicker
    float  Feather;       // width of the falloff band behind the boundary
    float  EdgeBlend;     // 0 = radial vignette, 1 = border trim
    float  CornerBias;    // border trim only: 0 = square corners, 1 = strongly corner-weighted
    float  JitterReach;   // noise displacement of the boundary; 0 = straight, unbroken iso-line
    float  JitterFeather; // noise modulation of the falloff width; 0 = same gradient length everywhere
    float2 JitterScale;   // frequency of both; low values = long, gradual variation
    float2 JitterScroll;
    float4 JitterChannel;
    float2 FocusDir;      // unit vector biasing the effect toward one side or corner
    float  FocusPower;    // higher = tighter lobe
    float  FocusAmount;   // 0 = uniform ring, 1 = fully directional

    // ---- Noise: how it moves ---------------------------------------------------
    float  Time;          // seconds; wrapped by the CPU
    float2 BaseScale;     // frequency of the primary field; x/y ratio is the streak anisotropy
    float2 BaseScroll;
    float4 BaseChannel;   // selects which packed noise channel the primary field reads
    float2 DetailScale;   // frequency of the secondary field, warped by the primary
    float2 DetailScroll;
    float4 DetailChannel;
    float2 NoiseOffset;   // static texture-space shift of both fields; desyncs layers sharing a scroll
    float  WarpStrength;  // domain warp; the gas-vs-fluid dial
    float  RidgeAmount;   // 0 = billowy fbm, 1 = sharp ridges/cracks
    float  Threshold;     // how much of the field survives; higher = sparser
    float  Softness;      // hardness of the surviving field's edges
    float  FlatFloor;     // solid fill under the noise; 1 = flat colour, 0 = fully noise-driven

    // ---- Sampling: distortion of what is already on screen ---------------------
    // All offsets are in scene-texture uv and are pre-multiplied by SceneScale on the CPU, so nothing
    // here has to know where the quad sits inside the scene texture.
    float2 SceneOffset;      // uv of the quad's origin within the scene texture
    float2 SceneScale;       // uv size of the quad within the scene texture
    float2 SampleRadius;     // disk radius for the blur, aspect-corrected so it stays circular
    float  SampleZoom;       // radial blur: how far along the centre ray the taps march
    float  SampleSwirl;      // radial blur: radians the march twists through; 0 = straight rays
    float2 SampleAberration; // chromatic: red/blue separation along the centre ray

    // ---- Appearance ------------------------------------------------------------
    // Uniforms and techniques share one identifier table, so neither of these can take the bare name of
    // the technique that reads it (error X3003) - hence the Colour/Amount suffixes.
    float3 TintColour;
    float  SaturationAmount; // 1 = frame untouched, 0 = fully grey, >1 = pushed; negative inverts the hue
    float  Opacity;
    float  Intensity;
    float  PulseFreq;
    float  PulseAmp;

    XnaPixel vert(XnaVertex IN)
    {
        XnaPixel OUT;

        OUT.Position = XnaToTarget(mul(MatrixTransform, float4(IN.Position.xyz, 1)), OUT.Target);
        OUT.TexCoord = IN.TexCoord;
        OUT.Normal = IN.Normal;
        OUT.Hue = IN.Hue;

        return OUT;
    }

    // Center, drifted by a Lissajous wander when WobbleFreq/WobbleAmp ask for one. Uniform per draw
    // call - both axes read the same Time every pixel - so this costs two sin evaluations for the
    // whole layer, not per pixel. Different X/Y phase (the 1.7 offset) keeps the wander from
    // collapsing onto a straight line when both frequencies happen to match.
    float2 EffectiveCenter()
    {
        float2 drift = float2(
            sin(Time * WobbleFreq.x * 6.28318530718),
            cos(Time * WobbleFreq.y * 6.28318530718 + 1.7)
        );

        return Center + drift * WobbleAmp;
    }

    // How deep into the shape a pixel sits: rises toward the screen edge in border mode, toward the
    // shape's outer ring in radial mode. No texture fetches, so it is cheap enough to gate the
    // early-out below.
    float ShapeDistance(float2 uv)
    {
        float2 offset = (uv - EffectiveCenter()) * AspectScale;
        float radial = length(offset) * 2.0;

        // Per-axis proximity to the nearest edge: 1 at the edge, 0 at the middle of that axis.
        float2 near = saturate(1.0 - min(uv, 1.0 - uv) * 2.0);

        // A p-norm rather than max(). max() is a rectangle - uniform thickness the whole way round and
        // sharp corners - while a lower exponent lets both axes contribute near a corner, so the trim
        // thickens there. Unlike mixing the radial term in to get the same effect, this is measured per
        // axis and so carries no aspect-ratio bias: on a widescreen display the radial distance to the
        // top edge is much shorter than to the left edge, which weights any radial blend toward the
        // left and right sides.
        float power = lerp(8.0, 2.0, CornerBias);
        float border = pow(pow(near.x, power) + pow(near.y, power), 1.0 / power);

        return lerp(radial, border, EdgeBlend);
    }

    // Returns 0 where the effect is absent, 1 where it is at full strength. Takes an already-displaced
    // shape distance and an already-modulated falloff width, so the caller decides both how ragged the
    // boundary is and how long the gradient behind it runs.
    float ShapeMask(float2 uv, float shape, float feather)
    {
        // Reach is expressed as "how far in the effect extends" so callers are not asked to think
        // backwards; the mask itself needs the distance at which it starts, which is the complement.
        float start = 1.0 - Reach;
        float mask = smoothstep(start, start + feather, shape);

        float2 dir = normalize((uv - EffectiveCenter()) * AspectScale + 0.00001);
        float lobe = saturate(dot(dir, FocusDir) * 0.5 + 0.5);
        return mask * lerp(1.0, pow(lobe, FocusPower), FocusAmount);
    }

    // Two scrolling samples of the tiling noise texture, the second one domain-warped
    // by the first. This is what produces motion that never visibly repeats. Returned
    // before thresholding: the shape boundary needs the smooth field, and only the
    // alpha wants the hard-edged one.
    float NoiseField(float2 uv)
    {
        float baseField = dot(tex2D(_Texture0, uv * BaseScale + Time * BaseScroll + NoiseOffset), BaseChannel);

        float2 warped = uv * DetailScale + Time * DetailScroll + NoiseOffset + (baseField - 0.5) * WarpStrength;
        float detailField = dot(tex2D(_Texture0, warped), DetailChannel);

        // Weighted toward the base field: it carries the shape the eye reads, and an even blend lets the
        // detail break that up into mush.
        float field = baseField * 0.55 + detailField * 0.45;

        float ridge = 1.0 - abs(field * 2.0 - 1.0);
        return lerp(field, ridge * ridge, RidgeAmount);
    }

    // ---- Sampling helpers ------------------------------------------------------

    float2 SceneUv(float2 uv)
    {
        return SceneOffset + uv * SceneScale;
    }

    // The ray from the shape centre out to this pixel, in scene-texture uv. Both the radial blur and
    // the chromatic split march along it, which is what makes them read as lens artefacts rather than
    // as a screen-space smear.
    float2 CentreRay(float2 uv)
    {
        return (uv - EffectiveCenter()) * SceneScale;
    }

    // Scatters a pixel's taps along their path so neighbours do not sample the same places, turning
    // too-sparse taps from ghost copies of the frame into noise the eye accepts as blur. A hash, not a
    // noise fetch - the texture tiles, so it would correlate across neighbours.
    //
    // Swirl only: it spreads taps angularly as well as radially, so no affordable tap count covers the
    // gap. The straight marches would also benefit but pay far more for it (see SampleDisk).
    float TapDither(float2 uv)
    {
        return frac(sin(dot(uv, float2(12.9898, 78.233))) * 43758.5453);
    }

    // Golden-angle spiral over a disk: sqrt(t) keeps the points area-uniform rather than bunched at the
    // centre, and the irrational angle step means no tap count lands on a visible rosette. Weighted
    // down toward the rim so the result reads as a soft blur instead of a hard-edged smear of copies.
    //
    // taps must be a literal at every call site. HLSL inlines these, so a literal makes the bound a
    // compile-time constant and [unroll] turns the loop into straight-line instructions. Passing a
    // uniform instead compiles to rep/break_lt, which does not survive translation to GL - the loop
    // exits immediately, leaving only the centre sample, which is the untouched frame drawn over
    // itself. That failure is completely invisible, which is why the tap count is baked per technique.
    float3 SampleDisk(float2 uv, int taps)
    {
        float2 base = SceneUv(uv);
        float3 sum = tex2D(_Texture3, base).rgb;
        float total = 1.0;

        [unroll]
        for (int i = 1; i <= taps; i++)
        {
            // Every term here folds to a literal: i is the unrolled counter, so the whole tap offset and
            // its weight are constants and the loop body is one mad plus the fetch. Anything per-pixel
            // mixed in - a dither, a rotation - makes all of it runtime and costs more than it saves.
            float t = (float)i / (float)taps;
            float angle = (float)i * 2.39996323;
            float2 dir = float2(cos(angle), sin(angle)) * sqrt(t);
            float weight = 1.0 - t * 0.5;

            sum += tex2Dlod(_Texture3, float4(base + dir * SampleRadius, 0, 0)).rgb * weight;
            total += weight;
        }

        return sum / total;
    }

    // Taps march back toward Center, so the streaks converge on it. Zoom blur: head-spin rather than
    // out-of-focus. taps is a literal for the same reason as in SampleDisk.
    //
    // Every tap stays on the segment from the pixel to the centre, so nothing here can leave the quad
    // and no clamp is needed. SampleSwirl is the one thing that breaks that, which is why it gets its
    // own march rather than a branch - see SampleRadialSwirl.
    float3 SampleRadial(float2 uv, int taps)
    {
        float2 base = SceneUv(uv);
        float2 ray = CentreRay(uv) * SampleZoom;
        float3 sum = tex2D(_Texture3, base).rgb;

        [unroll]
        for (int i = 1; i <= taps; i++)
        {
            float t = (float)i / (float)taps;
            sum += tex2Dlod(_Texture3, float4(base - ray * t, 0, 0)).rgb;
        }

        return sum / (float)(taps + 1);
    }

    // SampleRadial with the march turning as it travels - a vortex rather than a rush forward.
    //
    // Its own function, not a branch: SampleSwirl is a uniform, so a shared one would charge every
    // zero-swirl layer for the rotation (313 slots against 168 at 16 taps).
    float3 SampleRadialSwirl(float2 uv, int taps)
    {
        float2 centre = EffectiveCenter();
        float3 sum = tex2D(_Texture3, SceneUv(uv)).rgb;
        float dither = TapDither(uv);

        // Folds SceneUv and the aspect un-scaling out of the loop, leaving one mad per tap.
        float2 baseScene = SceneUv(centre);
        float2 rayScale = SceneScale / AspectScale;

        // Rotation per tap, as (sin, cos). Carried on the offset itself below, so the loop advances the
        // angle with one complex multiply and never calls sincos.
        float2 step;
        sincos(SampleSwirl / (float)taps, step.x, step.y);

        // Pre-rotated by the dither's share of one step, so a pixel's whole spiral shifts with its taps.
        float2 seed;
        sincos(-SampleSwirl * dither / (float)taps, seed.x, seed.y);

        // Aspect-corrected: rotating raw screen uv shears, winding faster across the short axis.
        float2 offset = (uv - centre) * AspectScale;
        float2 spin = float2(
            offset.x * seed.y - offset.y * seed.x,
            offset.x * seed.x + offset.y * seed.y
        );

        [unroll]
        for (int i = 1; i <= taps; i++)
        {
            spin = float2(spin.x * step.y - spin.y * step.x, spin.x * step.x + spin.y * step.y);

            float t = ((float)i - dither) / (float)taps;
            float2 tap = baseScene + spin * rayScale * (1.0 - SampleZoom * t);

            // Un-scaling the rotation makes the path an ellipse reaching 1/AspectScale.y further in uv
            // than the pixel sits - 1.8x on 16:9 - so side-edge taps rotate off the quad. The sampler's
            // clamp guards the scene texture, not the drawn rectangle, so clamp to that here.
            tap = clamp(tap, SceneOffset, SceneOffset + SceneScale);

            sum += tex2Dlod(_Texture3, float4(tap, 0, 0)).rgb;
        }

        return sum / (float)(taps + 1);
    }

    // Red and blue pulled apart along the centre ray, green left where it is. Splitting radially rather
    // than along a fixed axis is what makes it look like a lens: nothing separates at the centre and the
    // fringing grows toward the corners.
    float3 SampleChromatic(float2 uv)
    {
        float2 base = SceneUv(uv);
        float2 split = CentreRay(uv) * SampleAberration;

        return float3(
            tex2D(_Texture3, base + split).r,
            tex2D(_Texture3, base).g,
            tex2D(_Texture3, base - split).b
        );
    }

    // ---- Colour grading --------------------------------------------------------

    // Saturation as a lerp away from the frame's own luma. Rec. 709 weights, so draining does not
    // lighten blues and darken greens. Only the negative side is clipped - channels would go below
    // black - while the top is left to blow out rather than flatten to a hue-shifted plateau.
    float3 ApplySaturation(float3 colour)
    {
        // Rec 709 Luma coefficients
        float luma = dot(colour, float3(0.2126, 0.7152, 0.0722));
        return max(lerp(luma.xxx, colour, SaturationAmount), 0.0);
    }

    // ---- Alpha -----------------------------------------------------------------

    // Everything the shape and noise machinery contributes, shared by every technique: 0 where the
    // effect is absent, up to Opacity where it is fully present. Clips rather than returning 0 so a
    // pixel outside the shape never reaches a texture fetch.
    float OverlayAlpha(float2 uv)
    {
        float shape = ShapeDistance(uv);

        // Conservative early-out ahead of the texture fetches: the displacement below is bounded by
        // +/- JitterReach * 0.5, so nothing past that margin can survive the real mask test.
        clip(shape - (1.0 - Reach) + JitterReach * 0.5 + 0.002);

        // Displacing the boundary is what stops the effect terminating along a straight line. The mask
        // depends only on distance to the nearest edge, so without this every column of a border-shaped
        // overlay ends at exactly the same depth and reads as a rectangle.
        //
        // This is a separate, deliberately lower-frequency field from the one that drives alpha below.
        // Reusing the detail noise makes the boundary buzz at the same rate as the texture; a slow field
        // instead makes some columns reach much deeper than their neighbours and hold it, which is what
        // a run of fluid actually does.
        float jitter = dot(tex2D(_Texture0, uv * JitterScale + Time * JitterScroll), JitterChannel);
        float flux = (jitter - 0.5) * 2.0;

        // The same field also stretches and compresses the falloff, so the effect does not merely reach
        // a varying distance behind a gradient of fixed length - the gradient itself is longer where it
        // reaches further. That correlation is what makes a deep run taper away and a shallow one end
        // bluntly, instead of every column sharing one profile at a different offset.
        float feather = max(Feather * (1.0 + flux * JitterFeather), 0.01);

        float mask = ShapeMask(uv, shape + flux * 0.5 * JitterReach, feather);
        clip(mask - 0.002);

        float noise = NoiseField(uv);
        float shaped = smoothstep(Threshold - Softness, Threshold + Softness, noise);
        float field = lerp(shaped, 1.0, FlatFloor);
        float pulse = 1.0 + PulseAmp * sin(Time * PulseFreq * 6.28318530718); // 2 pi

        return saturate(mask * field * Opacity * Intensity * pulse);
    }

    // OverlayAlpha for a layer whose shape mask is the whole story: no noise fetches, and no
    // conservative pre-clip, which existed only to keep pixels away from them. Exactly equivalent when
    // FlatFloor is 1 (the field multiplies out) and both jitter amounts are 0 (boundary and feather
    // unmoved, and Clamp floors Feather at the 0.01 used above).
    //
    // Only tint, chromatic and saturation pair with this - the passes where those fetches dominate. On a
    // blur or radial march the saving is a few percent and needs one variant per tap count.
    float OverlayAlphaFlat(float2 uv)
    {
        float mask = ShapeMask(uv, ShapeDistance(uv), Feather);
        clip(mask - 0.002);

        float pulse = 1.0 + PulseAmp * sin(Time * PulseFreq * 6.28318530718); // 2 pi

        return saturate(mask * Opacity * Intensity * pulse);
    }

    // ---- Fragments -------------------------------------------------------------

    // The sampling fragments return the distorted scene at the layer's own alpha. Straight-alpha
    // blending then resolves to lerp(sharp, distorted, alpha) against the frame already on screen, so
    // the shape mask doubles as the strength of the distortion at no extra cost.
    //
    // Each *_flat variant differs from its sibling only in taking OverlayAlphaFlat.

    // Blur and the two radial marches need one fragment per tap count: the count cannot be a uniform
    // (see SampleDisk), so every count is stamped out and the CPU picks the one it wants.
    #define BLUR_FRAGMENT(name, taps)                                      \
        float4 name(XnaPixel IN) : SV_Target                               \
        {                                                                  \
            XnaClip(IN.Target);                                            \
            float alpha = OverlayAlpha(IN.TexCoord.xy);                    \
            return float4(SampleDisk(IN.TexCoord.xy, taps), alpha);        \
        }

    #define RADIAL_FRAGMENT(name, taps)                                    \
        float4 name(XnaPixel IN) : SV_Target                               \
        {                                                                  \
            XnaClip(IN.Target);                                            \
            float alpha = OverlayAlpha(IN.TexCoord.xy);                    \
            return float4(SampleRadial(IN.TexCoord.xy, taps), alpha);      \
        }

    #define RADIAL_SWIRL_FRAGMENT(name, taps)                              \
        float4 name(XnaPixel IN) : SV_Target                               \
        {                                                                  \
            XnaClip(IN.Target);                                            \
            float alpha = OverlayAlpha(IN.TexCoord.xy);                    \
            return float4(SampleRadialSwirl(IN.TexCoord.xy, taps), alpha); \
        }

    float4 tint_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        return float4(TintColour, OverlayAlpha(IN.TexCoord.xy));
    }

    // Flat-mask tint: no scene fetch and no noise fetch, so the whole pass is arithmetic.
    // Basically a happy-flow for flat-alpha that avoids texture loads. Much cheaper
    float4 tint_flat_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        return float4(TintColour, OverlayAlphaFlat(IN.TexCoord.xy));
    }

    BLUR_FRAGMENT(blur4_fragment, 4)
    BLUR_FRAGMENT(blur8_fragment, 8)
    BLUR_FRAGMENT(blur12_fragment, 12)
    BLUR_FRAGMENT(blur16_fragment, 16)

    RADIAL_FRAGMENT(radial4_fragment, 4)
    RADIAL_FRAGMENT(radial8_fragment, 8)
    RADIAL_FRAGMENT(radial12_fragment, 12)
    RADIAL_FRAGMENT(radial16_fragment, 16)

    RADIAL_SWIRL_FRAGMENT(radial_swirl4_fragment, 4)
    RADIAL_SWIRL_FRAGMENT(radial_swirl8_fragment, 8)
    RADIAL_SWIRL_FRAGMENT(radial_swirl12_fragment, 12)
    RADIAL_SWIRL_FRAGMENT(radial_swirl16_fragment, 16)

    float4 chromatic_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        float alpha = OverlayAlpha(IN.TexCoord.xy);
        return float4(SampleChromatic(IN.TexCoord.xy), alpha);
    }

    // Same split, flat mask: the three channel taps stay, the mask's three go.
    float4 chromatic_flat_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        float alpha = OverlayAlphaFlat(IN.TexCoord.xy);
        return float4(SampleChromatic(IN.TexCoord.xy), alpha);
    }

    // Re-graded frame at the layer's own alpha, so the shape mask doubles as the strength of the grade.
    // One texture fetch: the cheapest technique that reads the scene.
    float4 saturation_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        float alpha = OverlayAlpha(IN.TexCoord.xy);
        float3 scene = tex2D(_Texture3, SceneUv(IN.TexCoord.xy)).rgb;
        return float4(ApplySaturation(scene), alpha);
    }

    // Same, for a grade with no noise or jitter driving its mask - which is what a full-screen one is.
    float4 saturation_flat_fragment(XnaPixel IN) : SV_Target
    {
        XnaClip(IN.Target);
        float alpha = OverlayAlphaFlat(IN.TexCoord.xy);
        float3 scene = tex2D(_Texture3, SceneUv(IN.TexCoord.xy)).rgb;
        return float4(ApplySaturation(scene), alpha);
    }
    ENDHLSL

    SubShader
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

        Pass { Name "Tint" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment tint_fragment
        ENDHLSL }
        Pass { Name "TintFlat" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment tint_flat_fragment
        ENDHLSL }
        Pass { Name "Blur4" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment blur4_fragment
        ENDHLSL }
        Pass { Name "Blur8" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment blur8_fragment
        ENDHLSL }
        Pass { Name "Blur12" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment blur12_fragment
        ENDHLSL }
        Pass { Name "Blur16" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment blur16_fragment
        ENDHLSL }
        Pass { Name "Radial4" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial4_fragment
        ENDHLSL }
        Pass { Name "Radial8" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial8_fragment
        ENDHLSL }
        Pass { Name "Radial12" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial12_fragment
        ENDHLSL }
        Pass { Name "Radial16" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial16_fragment
        ENDHLSL }
        Pass { Name "RadialSwirl4" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial_swirl4_fragment
        ENDHLSL }
        Pass { Name "RadialSwirl8" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial_swirl8_fragment
        ENDHLSL }
        Pass { Name "RadialSwirl12" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial_swirl12_fragment
        ENDHLSL }
        Pass { Name "RadialSwirl16" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment radial_swirl16_fragment
        ENDHLSL }
        Pass { Name "Chromatic" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment chromatic_fragment
        ENDHLSL }
        Pass { Name "ChromaticFlat" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment chromatic_flat_fragment
        ENDHLSL }
        Pass { Name "Saturation" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment saturation_fragment
        ENDHLSL }
        Pass { Name "SaturationFlat" HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment saturation_flat_fragment
        ENDHLSL }
    }
}
