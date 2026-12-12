sampler2D input : register(s0);
float4 levels : register(c0);
float4 row0 : register(c1);
float4 row1 : register(c2);
float4 row2 : register(c3);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 pixel = tex2D(input, uv);
    float3 color = pixel.rgb / max(pixel.a, 0.0001);
    color = float3(dot(color, row0.rgb), dot(color, row1.rgb), dot(color, row2.rgb));
    float gray = dot(color, float3(0.2126, 0.7152, 0.0722));
    color = lerp(gray.xxx, color, levels.z);
    color = (color - 0.5) * levels.y + 0.5 + levels.x;
    return float4(saturate(color) * pixel.a, pixel.a);
}
