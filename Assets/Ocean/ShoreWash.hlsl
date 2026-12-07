#ifndef NORTHERN_SHORE_WASH_INCLUDED
#define NORTHERN_SHORE_WASH_INCLUDED

// RG = ground elevation (0..16 m), B = signed distance to the still shoreline
// (-48..48 m, positive offshore), A = ground slope.
float3 ReadBeach(UnityTexture2D map, float2 p, float4 region)
{
    float2 uv = saturate((p - region.xy) / max(region.zw, 1.0));
    uv = (uv * (map.texelSize.zw - 1.0) + 0.5) * map.texelSize.xy;
    float4 data = SAMPLE_TEXTURE2D_LOD(map.tex, map.samplerstate, uv, 0);
    return float3(dot(data.rg, float2(65280.0, 255.0)) * (16.0 / 65535.0),
                  (data.b - 0.5) * 96.0, data.a);
}

struct SwellTrain
{
    float phase;
    float crossPhase;
    float amplitude;
    float crossAmplitude;
    float skew;
};

SwellTrain SampleSwell(float2 p, float offshore, float t, float swell, float runup)
{
    SwellTrain w;
    // A continuous phase in world metres crosses tile boundaries. In the
    // shallows its gradient bends toward the beach and shortens the wavelength.
    float shoaling = 1.0 - smoothstep(3.0, 41.0, abs(offshore));
    float beachDelay = offshore / (1.0 + abs(offshore) / 24.0);
    w.phase = dot(p, float2(0.026, 0.154)) + 0.14 * beachDelay + 0.88 * t
            + 0.32 * sin(dot(p, float2(0.018, -0.008)));
    w.crossPhase = dot(p, float2(-0.094, 0.128)) + 0.72 * t + 1.4;
    float group = 0.85 + 0.15 * sin(dot(p, float2(0.008, 0.013)) + 0.16 * t);
    w.amplitude = lerp(swell, runup, shoaling) * group;
    w.crossAmplitude = swell * lerp(0.29, 0.14, shoaling);
    w.skew = lerp(0.10, 0.25, shoaling);
    return w;
}

// Positive delay samples a previously passing crest. Retain the same slowly
// varying group amplitude over the short lifetime of the trailing bubbles.
float SwellHeight(SwellTrain w, float delay)
{
    float phase = w.phase - 0.88 * delay;
    return w.amplitude * (sin(phase) + w.skew * sin(2.0 * phase + 0.32))
         + w.crossAmplitude * sin(w.crossPhase - 0.72 * delay);
}

void ShoreRunup_float(float3 World, UnityTexture2D Map, float4 Region, float Time,
                      float Runup, float OriginalHeight, float Swell, float3 OriginalNormal,
                      out float Height, out float3 Normal)
{
    Height = OriginalHeight;
    Normal = OriginalNormal;
    if (Runup <= 0.0 && Swell <= 0.0) return;

    float2 p = World.xz;
    float3 beach = ReadBeach(Map, p, Region);
    float remnant = 0.34 * smoothstep(7.0, 30.0, beach.y);
    SwellTrain w = SampleSwell(p, beach.y, Time, Swell, Runup);
    float h = SwellHeight(w, 0.0);
    Height = h + remnant * OriginalHeight;

    float2 stepSize = Region.zw / max(Map.texelSize.zw - 1.0, 1.0);
    float2 adjacent = beach.yy;
    if (abs(beach.y) < 47.9)
    {
        adjacent.x = ReadBeach(Map, p + float2(stepSize.x, 0), Region).y;
        adjacent.y = ReadBeach(Map, p + float2(0, stepSize.y), Region).y;
    }
    float hx = SwellHeight(SampleSwell(p + float2(stepSize.x, 0), adjacent.x, Time, Swell, Runup), 0.0);
    float hz = SwellHeight(SampleSwell(p + float2(0, stepSize.y), adjacent.y, Time, Swell, Runup), 0.0);
    float3 baseNormal = TransformObjectToWorldNormal(OriginalNormal);
    float2 slope = (float2(hx, hz) - h) / stepSize - remnant * baseNormal.xz / max(baseNormal.y, 0.1);
    Normal = TransformWorldToObjectNormal(normalize(float3(-slope.x, 1.0, -slope.y)));

    // Keep a thin renderable sheet on recently washed sand. Coverage is
    // decided per pixel, so falling water does not cut off its foam at once.
    float bank = 1.0 - smoothstep(9.0, 20.0, abs(beach.y));
    float filmFloor = min(beach.x - World.y + 0.075, Runup * 1.65 + 0.18);
    Height = lerp(Height, max(Height, filmFloor), bank);
}

float BeachHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float BeachNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(BeachHash(i), BeachHash(i + float2(1, 0)), f.x),
                lerp(BeachHash(i + float2(0, 1)), BeachHash(i + 1), f.x), f.y);
}

void ShoreFoam_float(float3 World, UnityTexture2D Map, float4 Region, float Time,
                     float Runup, float3 Water, float Swell, out float3 Color, out float Alpha,
                     out float Smoothness, out float3 Emission)
{
    Color = Water;
    Alpha = 0.85;
    Smoothness = 0.91;
    Emission = 0.0;
    if (Runup <= 0.0 && Swell <= 0.0) return;
    float2 p = World.xz;
    float3 beach = ReadBeach(Map, p, Region);
    if (abs(beach.y) >= 24.0) return;

    SwellTrain w = SampleSwell(p, beach.y, Time, Swell, Runup);
    float stillDepth = TransformObjectToWorld(float3(0,0,0)).y - beach.x;
    float depth = stillDepth + SwellHeight(w, 0.0);
    float cover = smoothstep(-0.025, 0.095, depth);
    float forwardSpeed = cos(w.phase) + 2.0 * w.skew * cos(2.0 * w.phase + 0.32);
    float uprush = smoothstep(-0.37, 0.65, forwardSpeed);
    float across = max(depth, 0.0) / clamp(beach.z, 0.10, 0.85);

    // Reconstruct recent wetting at this point with a decaying history kernel.
    // During backwash this outlives the instantaneous position of the water.
    float residual = 0.0;
    [unroll] for (int i = 1; i <= 6; ++i)
    {
        float age = i * 0.48;
        float pastDepth = stillDepth + SwellHeight(w, age);
        residual += smoothstep(-0.035, 0.13, pastDepth) * exp2(-0.95 * age);
    }
    residual = saturate(residual * 0.43);
    float2 stepSize = Region.zw / max(Map.texelSize.zw - 1, 1.0);
    float2 gradient = (float2(ReadBeach(Map, p + float2(stepSize.x, 0), Region).y,
                              ReadBeach(Map, p + float2(0, stepSize.y), Region).y) - beach.y) / stepSize;
    float2 seaward = gradient / max(length(gradient), 0.24);
    float2 flow = p + seaward * (0.61 * sin(w.phase) + 0.13 * sin(w.crossPhase));
    float patches = BeachNoise(flow * 0.67);
    float grain = BeachNoise(flow * 3.65 + 0.2 * patches);
    float drain = BeachNoise((flow - seaward * dot(seaward,flow - p) * 0.55) * 1.12
                            + seaward * (0.34 * cos(w.phase)));
    float pore = BeachNoise(flow * 6.8 + patches * 1.4);
    float lace = 1.0 - smoothstep(0.018, 0.13, abs(patches + 0.30 * (grain - 0.5) - 0.49));
    float lip = (1.0 - smoothstep(0.12, 0.90 + 0.55 * patches, across)) * cover;
    float front = lip * lerp(0.13, 0.86, uprush) * (0.53 + 0.47 * grain);
    float aerated = smoothstep(0.22, 0.88, sin(w.phase + 0.38))
                  * (1.0 - smoothstep(0.32, 1.0, depth));
    float tail = residual * (1.0 - smoothstep(0.4, 5.5, across))
               * (0.09 + 0.91 * lace) * smoothstep(0.23, 0.66, drain)
               * lerp(0.32, 1.0, smoothstep(0.18, 0.60, pore + residual * 0.10));
    float influence = 1.0 - smoothstep(11.0, 23.0, abs(beach.y));
    float foam = saturate(front + tail * 0.76 + aerated * lace * cover * 0.44) * influence;
    float3 bubbles = float3(0.81, 0.89, 0.91);
    float waterAlpha = cover * lerp(0.16, 0.85, smoothstep(0.0, 1.05, depth));
    Alpha = lerp(0.85, max(waterAlpha, 0.075 * residual), influence);
    // Composite white bubbles above the transparent film in straight alpha.
    float composite = Alpha + foam * (1.0 - Alpha);
    Color = lerp(Water, bubbles, foam / max(composite, 0.001));
    Alpha = composite;
    Smoothness = lerp(Smoothness, 0.36, foam);
    Emission = bubbles * (foam * 0.05);
}

#endif
