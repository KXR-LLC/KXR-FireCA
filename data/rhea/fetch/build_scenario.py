"""
Builds the settings and the Record of the Rhea Fire Scenario from the downloaded data.

Writes settings.json (weather, moisture, ignition) and record.json (the observed fire perimeters) in data/rhea/build.
tools/import_canyon.py then writes the Scenario. data/rhea/README.md gives the commands and the assumptions.
"""
import csv, datetime, json, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from grid import WEST, SOUTH, EXTENT, UTM_ZONE

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UTC = datetime.timezone.utc
# Hour 0 of the Scenario: 12 April 2018, 17:30 UTC (12:30 CDT), the start time of Lindley and others (2019).
START = datetime.datetime(2018, 4, 12, 17, 30, tzinfo=UTC)
HOURS = 48
ORIGIN_LAT, ORIGIN_LON = 35.84866, -99.21322     # InitialLatitude and InitialLongitude of the IRWIN record
STATIONS = ("WWR", "CSM")                        # Woodward, north of the fire, and Clinton-Sherman, south of the fire
WIND_10M_TO_20FT = 1.0 / 1.15                    # Assumption: the 10 m wind is 1.15 times the 20 ft wind
KNOT = 0.514444

def utm_forward(lat, lon, zone):
    a = 6378137.0; f = 1 / 298.257222101; k0 = 0.9996
    e2 = f * (2 - f); ep2 = e2 / (1 - e2); lon0 = math.radians(zone * 6 - 183)
    phi = math.radians(lat); lam = math.radians(lon)
    n = a / math.sqrt(1 - e2 * math.sin(phi) ** 2); t = math.tan(phi) ** 2; c = ep2 * math.cos(phi) ** 2
    aa = (lam - lon0) * math.cos(phi)
    m = a * ((1 - e2 / 4 - 3 * e2 ** 2 / 64 - 5 * e2 ** 3 / 256) * phi - (3 * e2 / 8 + 3 * e2 ** 2 / 32 + 45 * e2 ** 3 / 1024) * math.sin(2 * phi)
             + (15 * e2 ** 2 / 256 + 45 * e2 ** 3 / 1024) * math.sin(4 * phi) - (35 * e2 ** 3 / 3072) * math.sin(6 * phi))
    x = k0 * n * (aa + (1 - t + c) * aa ** 3 / 6 + (5 - 18 * t + t * t + 72 * c - 58 * ep2) * aa ** 5 / 120) + 500000
    y = k0 * (m + n * math.tan(phi) * (aa * aa / 2 + (5 - t + 9 * c + 4 * c * c) * aa ** 4 / 24 + (61 - 58 * t + t * t + 600 * c - 330 * ep2) * aa ** 6 / 720))
    return x, y

def read_station(station):
    """Rows of (hours from START, temperature C, humidity percent, wind east m/s, wind north m/s) with the wind at 20 ft."""
    rows = []
    for row in csv.DictReader(open(f"{ROOT}/source/weather/asos_{station}_2018-04-12_utc.csv")):
        if "M" in (row["tmpf"], row["relh"], row["drct"], row["sknt"]): continue
        when = datetime.datetime.strptime(row["valid"], "%Y-%m-%d %H:%M").replace(tzinfo=UTC)
        speed = float(row["sknt"]) * KNOT * WIND_10M_TO_20FT
        to = math.radians(float(row["drct"]) + 180.0)
        rows.append(((when - START).total_seconds() / 3600.0, (float(row["tmpf"]) - 32.0) / 1.8, float(row["relh"]),
                     speed * math.sin(to), speed * math.cos(to), speed))
    return rows

def at(rows, hour, column):
    for a, b in zip(rows, rows[1:]):
        if a[0] <= hour <= b[0]:
            w = (hour - a[0]) / (b[0] - a[0])
            return a[column] + (b[column] - a[column]) * w
    raise SystemExit(f"no observation at hour {hour}")

stations = [read_station(s) for s in STATIONS]
wind, observations = [], []
for hour in range(HOURS + 1):
    mean = [sum(at(rows, hour, column) for rows in stations) / len(stations) for column in range(1, 6)]
    temp, rh, east, north, speed = mean
    # The direction is the direction of the mean vector. The speed is the mean of the speeds.
    from_deg = (math.degrees(math.atan2(east, north)) + 180.0) % 360.0
    wind.append({"hour": float(hour), "speedMps": round(speed, 2), "fromDeg": round(from_deg, 1)})
    observations.append({"hour": float(hour), "tempC": round(temp, 1), "rhPct": round(max(rh, 1.0), 1)})

ox, oy = utm_forward(ORIGIN_LAT, ORIGIN_LON, UTM_ZONE)
solar = (START.hour + START.minute / 60.0 + ORIGIN_LON / 15.0) % 24.0
temps = [o["tempC"] for o in observations]
settings = {
    "latitudeDeg": 36.0,
    "dayOfYear": START.timetuple().tm_yday,
    "startSolarHour": round(solar, 2),
    "weather": {
        "tempMaxC": max(temps), "tempMinC": min(temps), "rhMinPct": min(o["rhPct"] for o in observations),
        "referenceElevationM": 626.0, "lapseRateCPerKm": 6.5, "stabilityKPerM": 0.003,
        "wind": wind, "observations": observations,
    },
    # Assumptions. data/rhea/README.md gives the reason of each value.
    "moisture": {"m1Pct": 4.0, "m10Pct": 5.0, "m100Pct": 6.0, "livePct": 30.0},
    "ignitions": [{"hour": 0.0, "xM": round(ox - WEST, 1), "zM": round(oy - SOUTH, 1), "radiusM": 48.0}],
    "recordFile": "record.json",
}

def simplify(ring, tolerance):
    """Douglas-Peucker on a closed ring."""
    def run(points):
        if len(points) < 3: return points
        (x0, y0), (x1, y1) = points[0], points[-1]
        length = math.hypot(x1 - x0, y1 - y0) or 1e-9
        best, index = 0.0, 0
        for i in range(1, len(points) - 1):
            d = abs((x1 - x0) * (y0 - points[i][1]) - (x0 - points[i][0]) * (y1 - y0)) / length
            if d > best: best, index = d, i
        if best <= tolerance: return [points[0], points[-1]]
        return run(points[:index + 1])[:-1] + run(points[index:])
    half = len(ring) // 2
    return run(ring[:half + 1])[:-1] + run(ring[half:])

features = json.load(open(f"{ROOT}/reference/geomac_perimeters_utm14n.geojson"))["features"]
features.sort(key=lambda f: f["properties"]["perimeterdatetime"])
keep = [features[0], features[1], features[-1]]
perimeters = []
for feature in keep:
    properties, geometry = feature["properties"], feature["geometry"]
    when = datetime.datetime.fromtimestamp(properties["perimeterdatetime"] / 1000.0, UTC)
    polygons = geometry["coordinates"] if geometry["type"] == "MultiPolygon" else [geometry["coordinates"]]
    rings = []
    for polygon in polygons:
        for ring in polygon:
            points = simplify([(x - WEST, y - SOUTH) for x, y in ring], 16.0)
            if len(points) >= 4:
                rings.append({"xz": [round(v, 1) for point in points for v in point]})
    perimeters.append({
        "name": when.strftime("%d %B %Y, %H:%M UTC").lstrip("0"),
        "hour": round((when - START).total_seconds() / 3600.0, 2),
        "areaHa": round(properties["gisacres"] * 0.40468564, 0),
        "rings": rings,
    })
record = {
    "source": "GeoMAC historic fire perimeters 2018, incident Rhea, Oklahoma (NIFC Open Data)",
    "perimeters": perimeters,
}
os.makedirs(f"{ROOT}/build", exist_ok=True)
json.dump(settings, open(f"{ROOT}/build/settings.json", "w"), indent=2)
json.dump(record, open(f"{ROOT}/build/record.json", "w"))
print("ignition", settings["ignitions"][0], "solar hour", settings["startSolarHour"], "day", settings["dayOfYear"])
for p in perimeters: print(p["name"], "hour", p["hour"], "ha", p["areaHa"], "rings", len(p["rings"]), "points", sum(len(r["xz"]) // 2 for r in p["rings"]))
for h in (0, 3, 5, 8, 12, 16, 20, 22, 24, 28, 36, 40, 48):
    print(h, wind[h], observations[h])
