# Rhea Fire Data

## TL;DR

- This folder holds the data of the Rhea Fire, Oklahoma, April 2018, for the Scenario `rhea-fire`.
- The box is 65.536 km x 65.536 km, with 2048 Fire Grid cells of 32 m.
- The elevation, the fuel, the aerial image, the fire perimeters, and the weather are public data of the United States government.
- Several inputs of the Scenario are assumptions. The Assumptions table lists each one.
- Decision D54 in `docs/decisions.md` holds the first results of the model against the observed perimeters.

## Georeference

The coordinate system is NAD83 / UTM zone 14N (EPSG:26914). `fetch/grid.py` holds the values.

| Property | Value |
|---|---|
| West edge (X = 0) | 466880 m E |
| South edge (Z = 0) | 3951584 m N |
| East edge | 532416 m E |
| North edge | 4017120 m N |
| Fire Grid | 2048 x 2048 cells, 32 m per cell |
| Origin of the fire | 35.84866 N, 99.21322 W, at X = 13866 m and Z = 15600 m |

## Build

The commands below download the data and write the Scenario. Run them from the root of the repository. They need Python with `numpy`, `scipy`, `tifffile`, and `Pillow`.

```text
python data/rhea/fetch/get_rasters.py
python data/rhea/fetch/get_reference.py
python data/rhea/fetch/build_scenario.py
python tools/import_canyon.py --elevation data/rhea/source/elevation_32m_utm14n.tif --fuel data/rhea/source/landfire_lf2016_fbfm13_32m_nearest.tif --out unity/Assets/StreamingAssets/Scenarios/rhea-fire --name rhea-fire --grid-size 2048 --cell-size 32 --west 466880 --south 3951584 --settings data/rhea/build/settings.json --ground-image data/rhea/imagery/naip_16m_4096.jpg --utm-zone 14 --reader tifffile
```

Then copy `data/rhea/build/record.json` to `unity/Assets/StreamingAssets/Scenarios/rhea-fire/record.json`.

## Sources

| Layer | Source | Notes |
|---|---|---|
| Elevation | USGS 3DEP, `3DEPElevation` ImageServer at elevation.nationalmap.gov | Bilinear export at 32 m. Range 432 m to 711 m. |
| Fuel | LANDFIRE LF 2016 Remap, `LF2016_FBFM13_CONUS` ImageServer at lfps.usgs.gov | Nearest-neighbor export at 32 m. The native cell is 30 m. The version nearest before the fire. |
| Aerial | USGS NAIP imagery ImageServer at imagery.nationalmap.gov | 16 m per pixel, 4 tiles |
| Perimeters | GeoMAC historic fire perimeters 2018, NIFC Open Data, incident "Rhea", Oklahoma | 14 perimeters from 13 April to 26 April 2018. The Record uses the first, the second, and the last. |
| Origin | WFIGS incident locations, NIFC Open Data, fire `2018-OKOKS-000818` | The fields InitialLatitude and InitialLongitude |
| Weather | ASOS stations KWWR (Woodward), KGAG (Gage), and KCSM (Clinton-Sherman), from the Iowa Environmental Mesonet | Hourly, 12 to 16 April 2018, UTC. The Scenario uses KWWR and KCSM. |
| Fire behavior | Lindley and others (2019), "Megafires on the Southern Great Plains", Journal of Operational Meteorology 7 (12) | The start time, the run of 12 April, and the wind shift of 13 April |

The interagency fire perimeter history of NIFC does not hold the Rhea Fire. The GeoMAC layer of 2018 holds it.

## Fuel codes in the box

| Code | Meaning | Share of cells |
|---|---|---|
| 1 | Short grass | 10.9 percent |
| 2 | Timber grass and understory | 44.8 percent |
| 3 | Tall grass | 0.2 percent |
| 5 | Brush | 6.9 percent |
| 8 | Closed timber litter | 1.6 percent |
| 9 | Hardwood litter | 6.2 percent |
| 91 | Urban, with the roads | 3.1 percent |
| 93 | Agriculture | 25.6 percent |
| 98 | Water | 0.4 percent |
| 99 | Barren | 0.2 percent |

The codes 4, 6, and 10 have under 0.1 percent each. 70.7 percent of the cells can burn.

## Assumptions

| Value | Assumption |
|---|---|
| Hour 0 of the Scenario, 12 April 2018 17:30 UTC (12:30 CDT) | The start time of Lindley and others (2019). The IRWIN record gives a discovery time of 19:07 UTC, and a fact sheet gives "about 2 p.m." local time. |
| `startSolarHour` 10.89 | 17:30 UTC at 99.2 degrees west, with no equation of time |
| Wind | The mean of KWWR and KCSM at each hour. The speed is the mean of the two speeds, and the direction is the direction of the mean vector. The 10 m wind divided by 1.15 gives the wind at 6.1 m. The gusts are not in the Scenario. |
| Air temperature and humidity | The mean of KWWR and KCSM at each hour. KWWR is 45 km northwest of the middle of the fire, and KCSM is 57 km south of the origin. |
| `referenceElevationM` 626 | The mean elevation of the two stations |
| Fuel moisture at the start | 4, 5, and 6 percent for the 1-hour, 10-hour, and 100-hour fuels. No source gives a measured 1-hour value. Lindley and others give 5 percent for the 1000-hour fuel. |
| Live fuel moisture 30 percent | The grass was dormant. 30 percent is the value of a cured herbaceous fuel. |
| Ignition radius 48 m | 1.5 cells |
| Time of the first perimeter, 13 April 10:00 UTC | The time stamp of GeoMAC. The stamp looks nominal, and the origin of the fire lies outside this perimeter. |

## Notes

- The Oklahoma Mesonet has stations nearer to the fire (Camargo, Putnam, Seiling). Its files carry a copyright notice, so the Scenario uses the ASOS stations.
- The rasters, the images, and the build folder are not in git. The scripts, this file, the perimeters, the origin record, and the weather files are.
