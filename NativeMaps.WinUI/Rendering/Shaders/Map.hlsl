// Shaders for drawing map tiles: filled polygons and pixel-width lines, each in one solid colour.
// Compiled at runtime by MapRenderer (Direct3D's shader compiler ships with Windows).

// Set before every draw: where the tile sits on screen, and the style layer's colour and width.
cbuffer DrawConstants : register(b0)
{
    // Tile coordinates (0..4096 across the tile) to clip space (-1..1 across the view, y up).
    // row_major matches System.Numerics.Matrix4x4's memory layout, so the matrix is uploaded as-is.
    row_major float4x4 TileToClip;

    // The layer colour, straight alpha (opacity already folded into A).
    float4 Color;

    // How far one device-independent pixel moves in clip space: (2 / width, -2 / height).
    float2 PixelToClip;

    // Half the line width in device-independent pixels. Unused by fills.
    float HalfWidth;

    float Padding;
};

struct FillInput
{
    float2 Position : POSITION;
};

struct LineInput
{
    float2 Position : POSITION;
    // Which way, and how far, to push this vertex off the line's centre (see LineVertex in Core).
    float2 Extrusion : EXTRUSION;
};

float4 FillVS(FillInput input) : SV_Position
{
    return mul(float4(input.Position, 0, 1), TileToClip);
}

float4 LineVS(LineInput input) : SV_Position
{
    float4 position = mul(float4(input.Position, 0, 1), TileToClip);
    // Widen in screen pixels, so the line is the same width at every zoom. Scaling by w keeps that true once
    // the view tilts (step 3); for the flat view w is 1. PixelToClip.y is negative, which flips tile y-down
    // into clip y-up.
    position.xy += input.Extrusion * HalfWidth * PixelToClip * position.w;
    return position;
}

// Premultiplied alpha out, to match the blend state (source * 1 + destination * (1 - source alpha)).
float4 ColorPS(float4 position : SV_Position) : SV_Target
{
    return float4(Color.rgb * Color.a, Color.a);
}
