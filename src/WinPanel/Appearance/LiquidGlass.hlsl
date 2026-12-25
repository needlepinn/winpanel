// A slab of glass with rounded edges over a picture of the screen.
// Rebuild LiquidGlass.ps with tools/Compile-Shader.ps1 after changing this file.

sampler2D Input : register(s0);
float2 Size : register(c0);     // of the slab, in WPF units
float Radius : register(c1);    // of its corners
float4 Tint : register(c2);     // color, and how much of it in alpha

static const int Taps = 28;
static const float Blur = 7;    // how frosted the glass is
static const float Bevel = 20;  // how far the curved edge reaches in
static const float Bend = 30;   // how strongly it bends what is behind

// Distance to the edge: negative inside.
float Distance(float2 p, float2 extent)
{
    float2 q = abs(p) - extent + Radius;
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - Radius;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 extent = Size / 2;
    float2 p = uv * Size - extent;
    float d = Distance(p, extent);

    float2 slope = float2(
        Distance(p + float2(0.5, 0), extent) - Distance(p - float2(0.5, 0), extent),
        Distance(p + float2(0, 0.5), extent) - Distance(p - float2(0, 0.5), extent));
    float2 outward = slope / max(length(slope), 0.0001);

    // The edge is a quarter circle, so it bends more the closer it gets to the rim.
    float curve = saturate(1 + d / Bevel);
    float2 shift = outward * Bend * (1 - sqrt(max(1 - curve * curve, 0)));

    float3 color = 0;
    for (int i = 0; i < Taps; i++)
    {
        float angle = i * 2.39996;
        float2 offset = float2(cos(angle), sin(angle)) * sqrt((i + 0.5) / Taps) * Blur;
        // Red, green and blue bend a little differently, as in real glass.
        color.r += tex2Dlod(Input, float4((p - shift * 0.90 + offset + extent) / Size, 0, 0)).r;
        color.g += tex2Dlod(Input, float4((p - shift + offset + extent) / Size, 0, 0)).g;
        color.b += tex2Dlod(Input, float4((p - shift * 1.10 + offset + extent) / Size, 0, 0)).b;
    }
    color /= Taps;

    float gray = dot(color, float3(0.299, 0.587, 0.114));
    color = lerp(gray, color, 1.3);
    color /= 1 + 0.9 * gray; // darkens white pages more than dark ones, so white text stays readable
    color = lerp(color, Tint.rgb, Tint.a);

    // Light from the top left catches the rim there and on the far side.
    float facing = abs(dot(outward, normalize(float2(-0.55, -0.83))));
    float rim = smoothstep(-1.8, -0.3, d);
    color += rim * (0.12 + 0.5 * facing) + curve * curve * 0.07;

    float alpha = saturate(0.5 - d);
    return float4(saturate(color) * alpha, alpha);
}
