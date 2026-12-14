// Shared by the GTR shaders: the game's own lights (RetroLights.cs), the time-of-day ambient,
// sky colours and road wetness set by WeatherSystem.cs. Every value is a global that defaults
// to zero, so with no WeatherSystem in the scene (menus, editor previews) nothing changes.
#ifndef GTR_COMMON_INCLUDED
#define GTR_COMMON_INCLUDED

#define GTR_MAX_LIGHTS 32

float4 _GTR_LightPos[GTR_MAX_LIGHTS];    // xyz position, w = 1 / range²
float4 _GTR_LightDir[GTR_MAX_LIGHTS];    // xyz direction a spot shines, w = cos of its outer edge (-2 = point light)
float4 _GTR_LightColor[GTR_MAX_LIGHTS];  // rgb colour × intensity, a = width of the cone's soft edge (in cos)
float _GTR_LightCount;

float4 _GTR_AmbientSky;                  // rgb, w = 1 when WeatherSystem is driving the ambient light
float4 _GTR_AmbientEquator;
float4 _GTR_AmbientGround;
float4 _GTR_SkyTop;
float4 _GTR_SkyHorizon;
float _GTR_Wetness;                      // water on the road, 0..1

// Trilight ambient from the time of day, or the scene's own ambient when nobody set it.
half3 GTR_Ambient(float3 normalWS, half3 sceneAmbient)
{
    if (_GTR_AmbientSky.w < 0.5)
        return sceneAmbient;
    float y = normalWS.y;
    return y >= 0 ? lerp(_GTR_AmbientEquator.rgb, _GTR_AmbientSky.rgb, y)
                  : lerp(_GTR_AmbientEquator.rgb, _GTR_AmbientGround.rgb, -y);
}

// Sky colour seen in a direction (for reflections on a wet road).
half3 GTR_SkyColor(float3 dir)
{
    return lerp(_GTR_SkyHorizon.rgb, _GTR_SkyTop.rgb, pow(saturate(dir.y), 0.55));
}

// How much one GTR light reaches a point (distance and cone), and the direction to it.
float GTR_LightReach(int i, float3 positionWS, out float3 toLightDir)
{
    float3 toLight = _GTR_LightPos[i].xyz - positionWS;
    float d2 = dot(toLight, toLight);
    toLightDir = toLight * rsqrt(max(d2, 1e-4));
    float window = saturate(1.0 - d2 * _GTR_LightPos[i].w);
    float reach = window * window;
    float4 dir = _GTR_LightDir[i];
    if (dir.w > -1.5)
    {
        float edge = saturate((dot(-toLightDir, dir.xyz) - dir.w) / _GTR_LightColor[i].a);
        reach *= edge * edge * (3.0 - 2.0 * edge);
        // Spots fade in over the first fifth of their range, so a headlight doesn't blow out the
        // back of a car a couple of metres ahead (a real beam spreads before it lands anyway).
        float nearFade = saturate(sqrt(d2) * rsqrt(_GTR_LightPos[i].w) * 5.0);
        reach *= nearFade * (0.35 + 0.65 * nearFade);
    }
    return reach;
}

// Diffuse light from the GTR lights. Half-Lambert ("wrapped"), so headlights skimming along the
// road still light it up the way they do in old racing games.
half3 GTR_LightsDiffuse(float3 positionWS, float3 normalWS)
{
    half3 diffuse = 0;
    int count = (int)_GTR_LightCount;
    [loop] for (int i = 0; i < count; i++)
    {
        float3 l;
        float reach = GTR_LightReach(i, positionWS, l);
        if (reach <= 0) continue;
        half ndl = saturate(dot(normalWS, l) * 0.6 + 0.4);
        diffuse += _GTR_LightColor[i].rgb * reach * ndl;
    }
    return diffuse;
}

// Diffuse plus a mirror-like highlight along a reflected view ray (wet roads).
void GTR_LightsDiffuseSpecular(float3 positionWS, float3 normalWS, float3 reflectWS, half power,
                               out half3 diffuse, out half3 specular)
{
    diffuse = 0;
    specular = 0;
    int count = (int)_GTR_LightCount;
    [loop] for (int i = 0; i < count; i++)
    {
        float3 l;
        float reach = GTR_LightReach(i, positionWS, l);
        if (reach <= 0) continue;
        half ndl = saturate(dot(normalWS, l) * 0.6 + 0.4);
        diffuse += _GTR_LightColor[i].rgb * reach * ndl;
        specular += _GTR_LightColor[i].rgb * reach * pow(saturate(dot(reflectWS, l)), power);
    }
}

// Lights reaching a point in space, ignoring surface direction (rain drops, spray).
half3 GTR_LightsAtPoint(float3 positionWS)
{
    half3 light = 0;
    int count = (int)_GTR_LightCount;
    [loop] for (int i = 0; i < count; i++)
    {
        float3 l;
        light += _GTR_LightColor[i].rgb * GTR_LightReach(i, positionWS, l);
    }
    return light;
}

float GTR_Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float GTR_Hash31(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.x + p.y) * p.z);
}

float GTR_ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = GTR_Hash21(i);
    float b = GTR_Hash21(i + float2(1, 0));
    float c = GTR_Hash21(i + float2(0, 1));
    float d = GTR_Hash21(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// 0..1 puddle mask: where water pools first on a wet road.
float GTR_Puddles(float2 xz)
{
    float n = GTR_ValueNoise(xz * 0.09) * 0.65 + GTR_ValueNoise(xz * 0.31 + 17.0) * 0.35;
    return smoothstep(0.48, 0.68, n);
}

#endif
