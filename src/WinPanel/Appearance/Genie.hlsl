// Bends a picture of a window into a funnel that ends at an icon, for GenieFlow.
// Rebuild Genie.ps with tools/Compile-Shader.ps1 after changing this file.

sampler2D Picture : register(s0);
float2 Size : register(c0);     // of the area this draws on. Everything here is in pixels of that area.
float4 Frame : register(c1);    // the window: left, top, width and height
float4 Goal : register(c2);     // the icon: left, where the funnel ends, and width
float4 Flow : register(c3);

#define Bend Flow.x             // from 0, a rectangle, to 1, the whole funnel
#define Top Flow.y              // where the picture starts
#define Bottom Flow.z           // and where it ends
#define Radius Flow.w           // of the corners of the window

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * Size;
    float narrow = smoothstep(Frame.y, Goal.y, p.y) * Bend;
    float left = lerp(Frame.x, Goal.x, narrow);
    float2 extent = float2(lerp(Frame.z, Goal.z, narrow), max(Bottom - Top, 1));
    float2 at = float2(p.x - left, p.y - Top) / extent;

    // Distance to the edge of the window, before it bends: negative inside.
    float2 q = abs(at - 0.5) * Frame.zw - Frame.zw / 2 + Radius;
    float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - Radius;
    float step = max(length(float2(ddx(d), ddy(d))), 0.0001);
    float coverage = saturate(0.5 - d / step);

    // One pixel covers many of the picture where it is narrow, so this takes their average.
    float3 color = 0;
    for (int x = 0; x < 6; x++)
        for (int y = 0; y < 2; y++)
            color += tex2Dlod(Picture, float4(at + (float2((x + 0.5) / 6, (y + 0.5) / 2) - 0.5) * (1 - extent / Frame.zw) / extent, 0, 0)).rgb;
    return float4(color / 12, 1) * coverage;
}
