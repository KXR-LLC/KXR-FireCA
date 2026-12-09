// Layer logic of the terrain shader. The Custom Function node of the FireCATerrain Shader Graph calls FireCATerrain_float.
// Layers, from bottom to top: fuel color, Overlay, burn scar, fire glow. See docs/04-visualization.md.
#ifndef FIRECA_TERRAIN_INCLUDED
#define FIRECA_TERRAIN_INCLUDED

// Overlay identifiers. The values match Overlays.Catalog in Overlays.cs.
#define FIRECA_OVERLAY_NONE 0
#define FIRECA_OVERLAY_FUEL_MODEL 1
#define FIRECA_OVERLAY_FUEL_MOISTURE 2
#define FIRECA_OVERLAY_RATE_OF_SPREAD 3
#define FIRECA_OVERLAY_FLAME_LENGTH 4
#define FIRECA_OVERLAY_ARRIVAL_TIME 5
#define FIRECA_OVERLAY_SURFACE_WIND 6
#define FIRECA_OVERLAY_AIR_TEMPERATURE 7
#define FIRECA_OVERLAY_RELATIVE_HUMIDITY 8
#define FIRECA_OVERLAY_INSOLATION 9
#define FIRECA_OVERLAY_SLOPE 10

// Luminance of the fire glow, in nits. The values are above the sunlit ground, so the glow triggers HDRP bloom.
#define FIRECA_FLAME_NITS 160000.0
#define FIRECA_EMBER_NITS 45000.0
// The Arrival time Overlay has one color map from the first ignition to the Sim Clock value, and a line at each
// 6 hours of the fire (docs/decisions.md, decision D48).
#define FIRECA_ARRIVAL_LINE_S 21600.0
// The shortest span of the color map of the Arrival time Overlay, s.
#define FIRECA_ARRIVAL_MIN_SPAN_S 600.0

#include "Assets/FireCA/Shaders/Compute/FireCACommon.hlsl"
#include "Assets/FireCA/Shaders/Compute/Weather.hlsl"

Texture2D<float> _FireCA_Fuel;
Texture2D<float4> _FireCA_Normal;
Texture2D<float4> _FireCA_Slope;
Texture2D<float> _FireCA_ArrivalTime;
Texture2D<float> _FireCA_Enclosed;      // 1 in a cell with no fuel that the burned ground surrounds (decision D48)
Texture2D<float4> _FireCA_SpreadA;
Texture2D<float4> _FireCA_SpreadB;
Texture2D<float> _FireCA_Elevation;
Texture2D<float> _FireCA_Moisture1h;
Texture2D<float> _FireCA_Insolation;
Texture2D<float4> _FireCA_SurfaceWind;
Texture2D<float4> _FireCA_ColorMap;
Texture2D<float4> _FireCA_FuelPalette;
Texture2D<float4> _FireCA_GroundImage;
Texture2D<float4> _FireCA_Treatment;    // R: Fireline type, G: breach mark, B: retardant ratio, A: water ratio
SamplerState fireca_linear_clamp_sampler;
SamplerState fireca_trilinear_clamp_sampler;

float4 _FireCA_GridParams;      // x: Fire Grid cells per side, y: cell size (m), z: 1 / extent (1/m)
float4 _FireCA_OverlayParams;   // x: Overlay identifier, y: Overlay opacity
float4 _FireCA_TerrainParams;   // x: fuel color smoothing (m), y: Ground Image opacity (0 when the Scenario has none)
float4 _FireCA_FireParams;     // x: Sim Clock (s), y: sourceHoldS (s), z: emberFadeS (s)
float4 _FireCA_WeatherA;        // startSolarHour, weather time (s), tempMaxC, tempMinC
float4 _FireCA_WeatherB;        // rhMinPct, lapseRateCPerKm, referenceElevationM, unused

float FireCA_Hash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Smooth noise from 0 to 1, with one cycle per unit of p.
float FireCA_ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = FireCA_Hash(i), b = FireCA_Hash(i + float2(1.0, 0.0));
    float c = FireCA_Hash(i + float2(0.0, 1.0)), d = FireCA_Hash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float3 FireCA_ColorMap(float t)
{
    return _FireCA_ColorMap.SampleLevel(fireca_linear_clamp_sampler, float2(saturate(t), 0.5), 0).rgb;
}

// The time from the first ignition to the ignition of a cell, s, or -1 when the cell is not ignited at the Sim Clock
// value. _FireCA_FireParams.w is the time of the first ignition.
float FireCA_ArrivalSinceStart(int2 cell, int cells)
{
    cell = clamp(cell, 0, cells - 1);
    float arrival = _FireCA_ArrivalTime.Load(int3(cell, 0));
    if (arrival > 1.0e29 || arrival > _FireCA_FireParams.x)
        return -1.0;
    return max(arrival - _FireCA_FireParams.w, 0.0);
}

// The 6 hour period of the fire in which a cell ignited, or -1 when the cell is not ignited.
float FireCA_ArrivalPeriod(int2 cell, int cells)
{
    float since = FireCA_ArrivalSinceStart(cell, cells);
    return since < 0.0 ? -1.0 : floor(since / FIRECA_ARRIVAL_LINE_S);
}

// The wind speed at which an arrow of the Surface Wind has its full length, m/s (Overlays.ArrowFullSpeedMps).
#define FIRECA_ARROW_FULL_SPEED 8.0

// True inside the arrow of a wind (docs/decisions.md, decision D49). local is the position in the square of the
// arrow, from -0.5 to 0.5 on each axis. The arrow points where the wind goes. The length of the arrow is in
// proportion to the speed, up to the full length at FIRECA_ARROW_FULL_SPEED. An arrow is never shorter than
// FIRECA_ARROW_CALM_SHARE of the full length. The head and the width of the shaft do not change with the speed, so
// the length alone shows the speed (decision D55). lineHalf is the half width of the shaft, in the units of local.
#define FIRECA_ARROW_CALM_SHARE 0.2
bool FireCA_WindArrow(float2 local, float2 wind, float lineHalf)
{
    float speed = length(wind);
    if (speed <= 0.05)
        return false;
    float2 d = wind / speed;
    float len = 0.86 * clamp(speed / FIRECA_ARROW_FULL_SPEED, FIRECA_ARROW_CALM_SHARE, 1.0);
    float headLen = min(0.16, len);
    // along is 0 at the tail and len at the tip. The arrow has its center at the center of the square.
    float along = dot(local, d) + 0.5 * len;
    float across = abs(local.x * d.y - local.y * d.x);
    bool shaft = along > 0.0 && along <= len - headLen && across < max(0.03, lineHalf);
    bool head = along > len - headLen && along < len && across < (len - along) * 0.6;
    return shaft || head;
}

// True in a cell with no fuel that the burned ground surrounds.
bool FireCA_Enclosed(int2 cell)
{
    return _FireCA_Enclosed.Load(int3(cell, 0)) > 0.5;
}

// The Overlay layer of the terrain shader and of the Map Shader. The function blends the color of one Overlay over a
// base color. scarWeight is the share of the burn scar that stays on show: the Arrival time Overlay replaces the scar.
// arrowSpacingM is the spacing of the arrows of the Surface wind Overlay, m. The value 0 draws no arrows.
// lineStepCells is one third of the width of a line of the Arrival time Overlay, in cells.
void FireCA_ApplyOverlay(int overlay, float opacity, float2 worldXZ, int2 cell, int cells, float2 uv, uint fuel, float4 spreadB,
    float arrowSpacingM, int lineStepCells, inout float3 color, out float scarWeight)
{
    scarWeight = 1.0;
    if (overlay == FIRECA_OVERLAY_NONE)
        return;
    {
        float3 overlayColor = color;
        float overlayWeight = opacity;
        if (overlay == FIRECA_OVERLAY_FUEL_MODEL)
        {
            overlayColor = _FireCA_FuelPalette.Load(int3(fuel, 1, 0)).rgb;
        }
        else if (overlay == FIRECA_OVERLAY_SLOPE)
        {
            float2 gradient = _FireCA_Slope.SampleLevel(fireca_linear_clamp_sampler, uv, 0).xy;
            overlayColor = FireCA_ColorMap(length(gradient) * 100.0 / 120.0);
        }
        else if (overlay == FIRECA_OVERLAY_FUEL_MOISTURE)
        {
            // 0 to 25 percent.
            overlayColor = FireCA_ColorMap(_FireCA_Moisture1h.Load(int3(cell, 0)) * 100.0 / 25.0);
        }
        else if (overlay == FIRECA_OVERLAY_SURFACE_WIND)
        {
            // 0 to 20 m/s, with direction arrows on a spacing of 64 cells (128 m with cells of 2 m). The length of an arrow rises with the speed.
            float2 wind = _FireCA_SurfaceWind.SampleLevel(fireca_linear_clamp_sampler, uv, 0).xy;
            overlayColor = FireCA_ColorMap(length(wind) / 20.0);
            float spacing = max(arrowSpacingM, 1.0);
            float2 grid = worldXZ / spacing;
            float2 local = frac(grid) - 0.5;
            float2 centerUv = (floor(grid) + 0.5) * spacing * _FireCA_GridParams.z;
            float2 centerWind = _FireCA_SurfaceWind.SampleLevel(fireca_linear_clamp_sampler, centerUv, 0).xy;
            // The Overlay and its arrows stay in view over the burn scar (docs/decisions.md, decision D49).
            scarWeight = 1.0 - opacity;
            if (arrowSpacingM > 0.0 && FireCA_WindArrow(local, centerWind, 0.035))
            {
                overlayColor = float3(0.95, 0.95, 0.95);
                overlayWeight = 1.0;
                scarWeight = 0.0;
            }
        }
        else if (overlay == FIRECA_OVERLAY_INSOLATION)
        {
            // 0 to 1100 W/m2.
            overlayColor = FireCA_ColorMap(_FireCA_Insolation.Load(int3(cell, 0)) / 1100.0);
        }
        else if (overlay == FIRECA_OVERLAY_AIR_TEMPERATURE)
        {
            // tempMinC - 10 to tempMaxC + 5. The value comes from the functions that the Weather Model calls.
            float elevation = _FireCA_Elevation.SampleLevel(fireca_linear_clamp_sampler, uv, 0);
            float airTempC = FireCA_CellAirTempC(_FireCA_WeatherA, _FireCA_WeatherB, elevation);
            float low = _FireCA_WeatherA.w - 10.0, high = _FireCA_WeatherA.z + 5.0;
            overlayColor = FireCA_ColorMap((airTempC - low) / max(high - low, 1.0e-3));
        }
        else if (overlay == FIRECA_OVERLAY_RELATIVE_HUMIDITY)
        {
            // 0 to 100 percent.
            float elevation = _FireCA_Elevation.SampleLevel(fireca_linear_clamp_sampler, uv, 0);
            overlayColor = FireCA_ColorMap(FireCA_CellRelativeHumidityPct(_FireCA_WeatherA, _FireCA_WeatherB, elevation) / 100.0);
        }
        else if (overlay == FIRECA_OVERLAY_RATE_OF_SPREAD)
        {
            // 0.001 to 5 m/s, logarithmic. A cell that cannot spread keeps the fuel color.
            float rate = _FireCA_SpreadA.Load(int3(cell, 0)).x;
            if (rate > 0.0)
                overlayColor = FireCA_ColorMap((log10(max(rate, 1.0e-6)) + 3.0) / (log10(5.0) + 3.0));
            else
                overlayWeight = 0.0;
        }
        else if (overlay == FIRECA_OVERLAY_FLAME_LENGTH)
        {
            if (FireCA_IsBurnable(fuel))
                overlayColor = FireCA_ColorMap(spreadB.z / 20.0);
            else
                overlayWeight = 0.0;
        }
        else if (overlay == FIRECA_OVERLAY_ARRIVAL_TIME)
        {
            // One color map from the first ignition to the Sim Clock value, with a line where the fire was at each
            // 6 hours (docs/decisions.md, decision D48).
            // The Overlay replaces the burn scar of an ignited cell (docs/decisions.md, decision D11).
            float since = FireCA_ArrivalSinceStart(cell, cells);
            if (since >= 0.0)
            {
                float span = max(_FireCA_FireParams.x - _FireCA_FireParams.w, FIRECA_ARRIVAL_MIN_SPAN_S);
                overlayColor = FireCA_ColorMap(since / span);
                float period = floor(since / FIRECA_ARRIVAL_LINE_S);
                // The line is 3 steps wide, so the line stays visible from the Top Down preset.
                bool edge = false;
                for (int k = 1; k <= 3; k++)
                {
                    int reach = k * max(lineStepCells, 1);
                    edge = edge
                        || FireCA_ArrivalPeriod(cell + int2(reach, 0), cells) > period
                        || FireCA_ArrivalPeriod(cell + int2(-reach, 0), cells) > period
                        || FireCA_ArrivalPeriod(cell + int2(0, reach), cells) > period
                        || FireCA_ArrivalPeriod(cell + int2(0, -reach), cells) > period;
                }
                if (edge)
                    overlayColor *= 0.15;
                scarWeight = 1.0 - opacity;
            }
            else
            {
                overlayWeight = 0.0;
            }
        }
        color = lerp(color, overlayColor, overlayWeight);
    }
}

void FireCATerrain_float(float3 PositionWS, out float3 BaseColor, out float3 NormalWS, out float3 Emission, out float Smoothness)
{
    BaseColor = float3(0.35, 0.33, 0.28);
    NormalWS = float3(0.0, 1.0, 0.0);
    Emission = float3(0.0, 0.0, 0.0);
    Smoothness = 0.08;

#ifndef SHADERGRAPH_PREVIEW
    float cellsF = _FireCA_GridParams.x;
    if (cellsF < 1.0)
        return;
    int cells = (int)cellsF;

    float2 cellF = PositionWS.xz / _FireCA_GridParams.y;
    int2 cell = clamp(int2(floor(cellF)), 0, cells - 1);
    float2 uv = PositionWS.xz * _FireCA_GridParams.z;

    // Normal: the texture holds world X and Z. Rebuild Y.
    float2 nxz = _FireCA_Normal.SampleLevel(fireca_linear_clamp_sampler, uv, 0).xy;
    NormalWS = normalize(float3(nxz.x, sqrt(saturate(1.0 - dot(nxz, nxz))), nxz.y));

    // Cell state, from the Arrival Time and the Sim Clock (docs/02-fire-spread.md, "Cell state").
    float clock = _FireCA_FireParams.x;
    float sourceHold = _FireCA_FireParams.y;
    float emberFade = max(_FireCA_FireParams.z, 1.0);
    float arrival = _FireCA_ArrivalTime.Load(int3(cell, 0));
    float age = clock - arrival;
    bool ignited = arrival < 1.0e29 && age >= 0.0;
    float4 spreadB = _FireCA_SpreadB.Load(int3(cell, 0));
    float residence = spreadB.y;

    // Layer 1: fuel color, with a small noise variation.
    uint fuel = FireCA_LoadFuelCode(_FireCA_Fuel, cell);
    float3 color = _FireCA_FuelPalette.Load(int3(fuel, 0, 0)).rgb;
    // Fuel color smoothing (docs/decisions.md, decision D28): the mean fuel color of 25 cells around a position
    // that a noise field moves. The smoothing changes the fuel color layer only. Every other layer reads the cell.
    float smoothM = _FireCA_TerrainParams.x;
    if (smoothM > 0.5)
    {
        float2 warp = float2(FireCA_ValueNoise(PositionWS.xz / 90.0), FireCA_ValueNoise(PositionWS.xz / 90.0 + 37.7)) - 0.5;
        warp += 0.5 * (float2(FireCA_ValueNoise(PositionWS.xz / 31.0 + 11.3), FireCA_ValueNoise(PositionWS.xz / 31.0 + 71.9)) - 0.5);
        float2 center = cellF + warp * 1.6 * smoothM / _FireCA_GridParams.y;
        float spacing = 0.5 * smoothM / _FireCA_GridParams.y;
        const float weights[5] = { 1.0, 4.0, 6.0, 4.0, 1.0 };
        float3 sum = float3(0.0, 0.0, 0.0);
        for (int tj = 0; tj < 5; tj++)
        {
            for (int ti = 0; ti < 5; ti++)
            {
                int2 tap = clamp(int2(floor(center + float2(ti - 2, tj - 2) * spacing)), 0, cells - 1);
                uint tapFuel = FireCA_LoadFuelCode(_FireCA_Fuel, tap);
                sum += weights[ti] * weights[tj] * _FireCA_FuelPalette.Load(int3(tapFuel, 0, 0)).rgb;
            }
        }
        color = sum / 256.0;
    }
    float fine = FireCA_Hash(float2(cell));
    float coarse = FireCA_Hash(float2(cell >> 3));
    color *= 0.90 + 0.12 * fine + 0.08 * coarse;
    // The Ground Image replaces the fuel color (docs/decisions.md, decision D29). The mip level comes from the
    // screen-space size of a texel, so the image does not shimmer far away.
    float imageOpacity = saturate(_FireCA_TerrainParams.y);
    if (imageOpacity > 0.0)
    {
        float imageWidth, imageHeight;
        _FireCA_GroundImage.GetDimensions(imageWidth, imageHeight);
        float2 texel = uv * float2(imageWidth, imageHeight);
        float2 dx = ddx(texel), dy = ddy(texel);
        float lod = 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1.0e-8));
        float3 image = _FireCA_GroundImage.SampleLevel(fireca_trilinear_clamp_sampler, uv, max(lod, 0.0)).rgb;
        color = lerp(color, image, imageOpacity);
    }

    // Layer 2: Overlay.
    int overlay = (int)round(_FireCA_OverlayParams.x);
    float opacity = saturate(_FireCA_OverlayParams.y);
    float scarWeight;
    FireCA_ApplyOverlay(overlay, opacity, PositionWS.xz, cell, cells, uv, fuel, spreadB, 64.0 * _FireCA_GridParams.y, 1, color, scarWeight);

    // The Treatment (docs/07-suppression-spotting.md): a Fireline is a strip of bare soil, retardant is red, and
    // water darkens the ground.
    float4 treatment = _FireCA_Treatment.Load(int3(cell, 0));
    if (dot(treatment, float4(1.0, 1.0, 1.0, 1.0)) > 0.0)
    {
        color = lerp(color, float3(0.62, 0.07, 0.05), 0.6 * saturate(treatment.b));
        color = lerp(color, color * float3(0.45, 0.60, 0.90), 0.6 * saturate(treatment.a));
        if (treatment.r > 0.001)
            color = float3(0.30, 0.22, 0.15) * (0.85 + 0.3 * FireCA_Hash(float2(cell)));
    }

    // Layer 3: burn scar. Char black after ignition, then ash gray after sourceHoldS.
    if (ignited)
    {
        float3 charColor = float3(0.025, 0.022, 0.020) * (0.8 + 0.4 * fine);
        float3 ashColor = float3(0.20, 0.19, 0.18) * (0.85 + 0.3 * coarse);
        float3 scar = lerp(charColor, ashColor, saturate((age - sourceHold) / 300.0));
        float charred = saturate(age / max(residence, 1.0));
        color = lerp(color, scar, charred * scarWeight);
    }
    else if (FireCA_Enclosed(cell))
    {
        // A cell with no fuel that the burned ground surrounds draws as burned (decision D48).
        color = lerp(color, float3(0.20, 0.19, 0.18) * (0.85 + 0.3 * coarse), scarWeight);
    }

    // Layer 4: fire glow. A flaming cell emits with an intensity that rises with the head flame length.
    // A smoldering cell emits a dim red that fades to zero over emberFadeS.
    if (ignited && age < sourceHold)
    {
        float flicker = 0.75 + 0.5 * FireCA_Hash(float2(cell) + floor(clock * 4.0));
        if (age < residence)
        {
            Emission = float3(1.0, 0.42, 0.08) * FIRECA_FLAME_NITS * (0.5 + spreadB.z) * flicker;
        }
        else
        {
            float fade = saturate(1.0 - (age - residence) / emberFade);
            Emission = float3(1.0, 0.16, 0.03) * FIRECA_EMBER_NITS * fade * fade * flicker;
        }
    }

    BaseColor = color;
#endif
}

#endif
