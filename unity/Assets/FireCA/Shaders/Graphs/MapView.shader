// The Map Shader: draws the Map View from the simulation textures in one pass (docs/06-instruction-tools.md).
// North is at the top. The pass draws layers 1 to 7 and layer 10. The UI draws layers 11 and 12 over the result
// (docs/decisions.md, decision D36). Every color in this file is linear, and the target is an sRGB texture.
Shader "FireCA/MapView"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "Map"

            HLSLPROGRAM
            #pragma vertex MapVertex
            #pragma fragment MapFragment
            #pragma target 4.5

            #include "Assets/FireCA/Shaders/Graphs/FireCATerrain.hlsl"

            // The ends of the color scale of the fire perimeter, m/s: 1 chain/h and 160 chains/h (MapView.cs holds the same values).
            #define MAP_EDGE_RATE_MIN 0.0055880
            #define MAP_EDGE_RATE_MAX 0.8940800

            float4 _MapView;        // center X (m), center Z (m), meters per pixel
            float4 _MapSize;        // width and height of the target, pixels
            float4 _MapLayers;      // x: contour lines on, y: spacing of the wind arrows (m, 0 is off), z: Map Overlay id, w: Map Overlay opacity
            float4 _MapBase;        // x: 1 when the Scenario has a Ground Image
            float4 _MapScore;       // x: 1 when the fills of a Prediction are on, y: creation time (s), z: target time (s)
            float4 _MapBackground;  // the color outside the Scenario
            float4 _MapFireColor;
            float4 _MapWindColor;
            float4 _MapTeamColor;
            Texture2D<float> _FireCA_PredictionMask;
            float4 _MapTreatment;   // x: 1 when the Treatment holds a value
            float4 _MapFirelineColor;
            float4 _MapRetardantColor;
            float4 _MapWaterColor;
            float4 _MapAlertColor;
            Texture2D<float> _MapGhost0;
            Texture2D<float> _MapGhost1;
            Texture2D<float> _MapGhost2;
            float4 _MapGhostOn;     // x, y, z: 1 when the Ghost Run of the slot is on show
            float4 _MapGhostColor;
            Texture2D<float> _MapRecord;    // the Record: the time of the first observed perimeter with the cell inside, s
            float _MapRecordOn;

            struct MapVaryings
            {
                float4 position : SV_Position;
                float2 uv : TEXCOORD0;
            };

            // One triangle that covers the target. The row v = 0 of the texture is the south edge of the view.
            MapVaryings MapVertex(uint id : SV_VertexID)
            {
                MapVaryings o;
                o.uv = float2((id << 1) & 2, id & 2);
                o.position = float4(o.uv * 2.0 - 1.0, 0.0, 1.0);
            #if !defined(SHADER_API_GLCORE) && !defined(SHADER_API_GLES3)
                o.position.y = -o.position.y;
            #endif
                return o;
            }

            // True in a burned cell: an ignited cell, or a cell with no fuel that the burned ground surrounds (decision D48).
            bool MapIgnited(float2 world, int cells)
            {
                int2 cell = clamp(int2(floor(world / _FireCA_GridParams.y)), 0, cells - 1);
                float arrival = _FireCA_ArrivalTime.Load(int3(cell, 0));
                return (arrival < 1.0e29 && arrival <= _FireCA_FireParams.x) || FireCA_Enclosed(cell);
            }

            // The Arrival Time of a cell, or -1 when the cell is not ignited at the Sim Clock value.
            float MapArrival(int2 cell, int cells)
            {
                float arrival = _FireCA_ArrivalTime.Load(int3(clamp(cell, 0, cells - 1), 0));
                return (arrival < 1.0e29 && arrival <= _FireCA_FireParams.x) ? arrival : -1.0;
            }

            // The rate of spread of the fire edge near a point, m/s (docs/decisions.md, decision D48). The edge cell
            // is the newest ignited cell within 1 pixel. The rate is the cell size over the gradient of the Arrival
            // Time at the edge cell. An edge that stopped has an old edge cell, so the age of the edge cell limits
            // the rate, and an edge cell that is no longer a source has the rate 0.
            float MapEdgeRate(float2 world, int cells)
            {
                float cellSize = _FireCA_GridParams.y;
                float mpp = _MapView.z;
                const float2 dirs[9] =
                {
                    float2(0.0, 0.0), float2(1.0, 0.0), float2(-1.0, 0.0), float2(0.0, 1.0), float2(0.0, -1.0),
                    float2(0.7071, 0.7071), float2(-0.7071, 0.7071), float2(0.7071, -0.7071), float2(-0.7071, -0.7071),
                };
                int2 edge = int2(0, 0);
                float newest = -1.0;
                for (int k = 0; k < 9; k++)
                {
                    int2 cell = clamp(int2(floor((world + dirs[k] * max(mpp, cellSize)) / cellSize)), 0, cells - 1);
                    float arrival = MapArrival(cell, cells);
                    if (arrival > newest)
                    {
                        newest = arrival;
                        edge = cell;
                    }
                }
                if (newest < 0.0)
                    return 0.0;
                float age = _FireCA_FireParams.x - newest;
                if (age > _FireCA_FireParams.y)
                    return 0.0;
                int reach = max(1, (int)round(mpp / cellSize));
                float east = MapArrival(edge + int2(reach, 0), cells), west = MapArrival(edge + int2(-reach, 0), cells);
                float north = MapArrival(edge + int2(0, reach), cells), south = MapArrival(edge + int2(0, -reach), cells);
                // A central difference where both neighbors are ignited, and a difference to the ignited neighbor otherwise.
                float gx = (east >= 0.0 && west >= 0.0) ? 0.5 * (east - west) : (east >= 0.0 ? east - newest : (west >= 0.0 ? newest - west : 0.0));
                float gz = (north >= 0.0 && south >= 0.0) ? 0.5 * (north - south) : (north >= 0.0 ? north - newest : (south >= 0.0 ? newest - south : 0.0));
                float distance = reach * cellSize;
                float rate = distance / max(length(float2(gx, gz)), distance / MAP_EDGE_RATE_MAX);
                return min(rate, 3.0 * max(mpp, cellSize) / max(age, 1.0e-3));
            }

            // The color of the fire perimeter for a rate of spread: black for an edge that does not move, then red,
            // yellow, and white for the fastest edge. The scale is logarithmic from 1 chain/h to 160 chains/h.
            float3 MapEdgeColor(float rate)
            {
                float t = saturate(log(max(rate, 1.0e-6) / MAP_EDGE_RATE_MIN) / log(MAP_EDGE_RATE_MAX / MAP_EDGE_RATE_MIN));
                const float3 red = float3(0.80, 0.03, 0.02);
                const float3 yellow = float3(1.0, 0.80, 0.05);
                if (t < 1.0 / 3.0)
                    return lerp(float3(0.0, 0.0, 0.0), red, t * 3.0);
                if (t < 2.0 / 3.0)
                    return lerp(red, yellow, t * 3.0 - 1.0);
                return lerp(yellow, float3(1.0, 1.0, 1.0), t * 3.0 - 2.0);
            }

            // True when the fire state at one of 8 points at a distance (pixels) differs from the state at the center.
            bool MapBorderWithin(float2 world, float pixels, bool center, int cells)
            {
                float r = pixels * _MapView.z;
                const float2 dirs[8] =
                {
                    float2(1.0, 0.0), float2(-1.0, 0.0), float2(0.0, 1.0), float2(0.0, -1.0),
                    float2(0.7071, 0.7071), float2(-0.7071, 0.7071), float2(0.7071, -0.7071), float2(-0.7071, -0.7071),
                };
                bool found = false;
                for (int k = 0; k < 8; k++)
                    found = found || (MapIgnited(world + dirs[k] * r, cells) != center);
                return found;
            }

            float MapRecordTime(float2 world, int cells)
            {
                int2 cell = clamp(int2(floor(world / _FireCA_GridParams.y)), 0, cells - 1);
                return _MapRecord.Load(int3(cell, 0));
            }

            // The earliest time of a perimeter of the Record that passes within r of the position, or -1 with no perimeter.
            float MapRecordEdge(float2 world, float r, int cells)
            {
                float center = MapRecordTime(world, cells);
                float edge = -1.0;
                const float2 dirs[4] = { float2(1.0, 0.0), float2(-1.0, 0.0), float2(0.0, 1.0), float2(0.0, -1.0) };
                for (int k = 0; k < 4; k++)
                {
                    float other = MapRecordTime(world + dirs[k] * r, cells);
                    if (other == center) continue;
                    float t = min(other, center);
                    edge = edge < 0.0 ? t : min(edge, t);
                }
                return edge;
            }

            bool MapGhostIgnited(Texture2D<float> ghost, float2 world, int cells)
            {
                int2 cell = clamp(int2(floor(world / _FireCA_GridParams.y)), 0, cells - 1);
                return ghost.Load(int3(cell, 0)) <= _FireCA_FireParams.x;
            }

            // True on the outline of a Ghost Run at the Sim Clock time: a band about 2.5 pixels wide.
            bool MapGhostOutline(Texture2D<float> ghost, float2 world, int cells)
            {
                float r = 1.25 * _MapView.z;
                bool center = MapGhostIgnited(ghost, world, cells);
                return MapGhostIgnited(ghost, world + float2(r, 0.0), cells) != center
                    || MapGhostIgnited(ghost, world + float2(-r, 0.0), cells) != center
                    || MapGhostIgnited(ghost, world + float2(0.0, r), cells) != center
                    || MapGhostIgnited(ghost, world + float2(0.0, -r), cells) != center;
            }

            // The Fireline of the cells near a point: x is the largest Fireline type within a distance, and y is 1 when
            // one of the cells is breached. The line is on show at each zoom.
            float2 MapFireline(float2 world, int cells, float pixels)
            {
                float r = pixels * _MapView.z;
                float2 result = float2(0.0, 0.0);
                for (int j = -1; j <= 1; j++)
                {
                    for (int i = -1; i <= 1; i++)
                    {
                        int2 cell = clamp(int2(floor((world + float2(i, j) * r) / _FireCA_GridParams.y)), 0, cells - 1);
                        float4 treatment = _FireCA_Treatment.Load(int3(cell, 0));
                        if (treatment.r > 0.0)
                            result = float2(max(result.x, treatment.r), max(result.y, treatment.g));
                    }
                }
                return result;
            }

            float4 MapFragment(MapVaryings input) : SV_Target
            {
                float cellsF = _FireCA_GridParams.x;
                if (cellsF < 1.0)
                    return float4(_MapBackground.rgb, 1.0);
                int cells = (int)cellsF;
                float cellSize = _FireCA_GridParams.y;
                float extent = cellsF * cellSize;
                float mpp = _MapView.z;
                float2 pixel = input.uv * _MapSize.xy;
                float2 world = _MapView.xy + (pixel - 0.5 * _MapSize.xy) * mpp;
                if (world.x < 0.0 || world.y < 0.0 || world.x >= extent || world.y >= extent)
                    return float4(_MapBackground.rgb, 1.0);

                int2 cell = clamp(int2(floor(world / cellSize)), 0, cells - 1);
                float2 uv = world * _FireCA_GridParams.z;
                uint fuel = FireCA_LoadFuelCode(_FireCA_Fuel, cell);
                float4 spreadB = _FireCA_SpreadB.Load(int3(cell, 0));

                // Layer 1: the base, at 60 percent saturation.
                float3 color = _FireCA_FuelPalette.Load(int3(fuel, 0, 0)).rgb;
                if (_MapBase.x > 0.5)
                {
                    float imageWidth, imageHeight;
                    _FireCA_GroundImage.GetDimensions(imageWidth, imageHeight);
                    float lod = log2(max(mpp * imageWidth / extent, 1.0));
                    color = _FireCA_GroundImage.SampleLevel(fireca_trilinear_clamp_sampler, uv, lod).rgb;
                }
                float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = lerp(float3(luminance, luminance, luminance), color, 0.6);

                // Layer 2: the hillshade, from a light at azimuth 315 degrees and elevation 45 degrees.
                float2 nxz = _FireCA_Normal.SampleLevel(fireca_linear_clamp_sampler, uv, 0).xy;
                float3 normal = normalize(float3(nxz.x, sqrt(saturate(1.0 - dot(nxz, nxz))), nxz.y));
                float shade = saturate(dot(normal, float3(-0.5, 0.70711, 0.5)));
                color *= lerp(0.60, 1.30, shade);

                // Layer 3: the Map Overlay. Layer 10 draws the arrows, so the Overlay draws none.
                float scarWeight;
                // A line of the Arrival time Overlay is 3 pixels wide, and not less than 3 cells.
                int lineStep = max(1, (int)round(mpp / cellSize));
                FireCA_ApplyOverlay((int)round(_MapLayers.z), saturate(_MapLayers.w), world, cell, cells, uv, fuel, spreadB, 0.0, lineStep, color, scarWeight);

                // Layer 4: contour lines. A thin line each 20 m and a thicker line each 100 m.
                if (_MapLayers.x > 0.5)
                {
                    float elevation = _FireCA_Elevation.SampleLevel(fireca_linear_clamp_sampler, uv, 0);
                    float gradient = max(length(float2(ddx(elevation), ddy(elevation))), 1.0e-4);    // m per pixel
                    float to20 = abs(frac(elevation / 20.0 - 0.5) - 0.5) * 20.0 / gradient;        // pixels to the line
                    float to100 = abs(frac(elevation / 100.0 - 0.5) - 0.5) * 100.0 / gradient;
                    // Lines that are closer than 4 pixels fade out.
                    float thin = (1.0 - smoothstep(0.4, 1.0, to20)) * saturate((20.0 / gradient - 4.0) / 4.0);
                    float thick = (1.0 - smoothstep(0.9, 1.6, to100)) * saturate((100.0 / gradient - 4.0) / 4.0);
                    color = lerp(color, color * 0.25, max(0.35 * thin, 0.70 * thick));
                }

                // Layers 5 and 6: the burned area and the flaming cells (docs/02-fire-spread.md, "Cell state").
                float arrival = _FireCA_ArrivalTime.Load(int3(cell, 0));
                float age = _FireCA_FireParams.x - arrival;
                bool ignited = arrival < 1.0e29 && age >= 0.0;
                if (ignited)
                {
                    color = lerp(color, float3(0.004, 0.004, 0.004), 0.55 * scarWeight);
                    if (age < spreadB.y)
                        color = _MapFireColor.rgb;
                }
                else if (FireCA_Enclosed(cell))
                {
                    // A cell with no fuel that the burned ground surrounds draws as burned (decision D48).
                    color = lerp(color, float3(0.004, 0.004, 0.004), 0.55);
                }

                // The fills of a Prediction: hit (solid), over (hatch), and under (dots).
                if (_MapScore.x > 0.5)
                {
                    bool predicted = _FireCA_PredictionMask.Load(int3(cell, 0)) > 0.5;
                    bool before = arrival <= _MapScore.y;
                    bool atTarget = arrival <= _MapScore.z;
                    float pattern = 0.0;
                    if (predicted && atTarget && !before)
                        pattern = 0.60;
                    else if (predicted && !atTarget && FireCA_IsBurnable(fuel))
                        pattern = frac((pixel.x + pixel.y) / 9.0) < 0.38 ? 0.85 : 0.10;
                    else if (!predicted && atTarget && !before)
                        pattern = length(frac(pixel / 9.0) - 0.5) < 0.27 ? 0.90 : 0.0;
                    color = lerp(color, _MapTeamColor.rgb, pattern);
                }

                // Layer 7: the fire perimeter. A line 3 pixels wide: 2 pixels on the fire side of the border and 1 pixel
                // on the other side. The color of the line is the rate of spread of the fire edge (decision D48).
                // A dark edge 1 pixel wide is on each side of the line.
                bool here = MapIgnited(world, cells);
                if (MapBorderWithin(world, here ? 2.0 : 1.0, here, cells))
                    color = MapEdgeColor(MapEdgeRate(world, cells));
                else if (MapBorderWithin(world, here ? 3.0 : 2.0, here, cells))
                    color = float3(0.01, 0.01, 0.012);

                // Layer 8: the dashed outline of each Ghost Run, at the Sim Clock time.
                if (dot(_MapGhostOn.xyz, float3(1.0, 1.0, 1.0)) > 0.5 && frac((pixel.x + pixel.y) / 14.0) < 0.6)
                {
                    bool outline = (_MapGhostOn.x > 0.5 && MapGhostOutline(_MapGhost0, world, cells))
                        || (_MapGhostOn.y > 0.5 && MapGhostOutline(_MapGhost1, world, cells))
                        || (_MapGhostOn.z > 0.5 && MapGhostOutline(_MapGhost2, world, cells));
                    if (outline)
                        color = _MapGhostColor.rgb;
                }

                // The Record (decision D54): each observed perimeter as a black line with a white edge. A perimeter
                // with a time after the Sim Clock time has dashes.
                if (_MapRecordOn > 0.5)
                {
                    float inner = MapRecordEdge(world, 1.0 * _MapView.z, cells);
                    float outer = inner >= 0.0 ? inner : MapRecordEdge(world, 2.2 * _MapView.z, cells);
                    if (outer >= 0.0 && (outer <= _FireCA_FireParams.x || frac((pixel.x + pixel.y) / 14.0) < 0.6))
                        color = inner >= 0.0 ? float3(0.0, 0.0, 0.0) : float3(1.0, 1.0, 1.0);
                }

                // Layer 9: the Treatment. Retardant in red, water in blue, a hand line in brown, and a dozer line in a
                // wider brown. A breached Fireline cell has the Alert color.
                if (_MapTreatment.x > 0.5)
                {
                    float4 treatment = _FireCA_Treatment.Load(int3(cell, 0));
                    color = lerp(color, _MapRetardantColor.rgb, 0.65 * saturate(treatment.b));
                    color = lerp(color, _MapWaterColor.rgb, 0.65 * saturate(treatment.a));
                    float2 hand = MapFireline(world, cells, 1.0);
                    float2 dozer = MapFireline(world, cells, 1.8);
                    bool isDozer = dozer.x > 1.5 / 255.0;
                    float2 fireline = isDozer ? dozer : hand;
                    if (fireline.x > 0.5 / 255.0)
                        color = fireline.y > 0.5 ? _MapAlertColor.rgb : _MapFirelineColor.rgb;
                }

                // Layer 10: the arrows of the Surface Wind. The length of an arrow rises with the speed.
                float spacing = _MapLayers.y;
                if (spacing > 0.0)
                {
                    float2 grid = world / spacing;
                    float2 local = frac(grid) - 0.5;
                    float2 centerUv = (floor(grid) + 0.5) * spacing * _FireCA_GridParams.z;
                    float2 wind = _FireCA_SurfaceWind.SampleLevel(fireca_linear_clamp_sampler, centerUv, 0).xy;
                    if (FireCA_WindArrow(local, wind, 0.9 * mpp / spacing))
                        color = _MapWindColor.rgb;
                }

                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
