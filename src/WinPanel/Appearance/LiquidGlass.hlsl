// A slab of glass with rounded edges over a picture that is already blurred.
// Rebuild LiquidGlass.ps with tools/Compile-Shader.ps1 after changing this file.

sampler2D Input : register(s0);
float2 Size : register(c0);     // of the slab, in WPF units
float Radius : register(c1);    // of its corners
float4 Tint : register(c2);     // color, and how much of it in alpha
float4 Look : register(c3);

#define Bevel Look.x            // how far the curved edge reaches in
#define Bend Look.y             // how strongly it bends what is behind
#define Saturation Look.z
#define Light Look.w            // along the rim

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

    // Red, green and blue bend a little differently, as in real glass.
    float3 color = float3(
        tex2D(Input, (p - shift * 0.90 + extent) / Size).r,
        tex2D(Input, (p - shift + extent) / Size).g,
        tex2D(Input, (p - shift * 1.10 + extent) / Size).b);
    float gray = dot(color, float3(0.299, 0.587, 0.114));
    color = max(lerp(gray, color, Saturation), 0);
    color /= 1 + 0.9 * gray; // darkens white pages more than dark ones, so white text stays readable
    color = lerp(color, Tint.rgb, Tint.a);

    // Light from the top left catches the rim there and on the far side.
    float facing = abs(dot(outward, normalize(float2(-0.55, -0.83))));
    float rim = smoothstep(-1.8, -0.3, d);
    color += Light * (rim * (0.12 + 0.5 * facing) + curve * curve * 0.07);

    float alpha = saturate(0.5 - d);
    return float4(saturate(color) * alpha, alpha);
}
