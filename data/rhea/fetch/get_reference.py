"""Downloads the daily perimeters and the origin point of the Rhea Fire, and the ASOS weather of 12 to 15 April 2018."""
import json, os, sys, time, urllib.parse, urllib.request
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from grid import EPSG

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NIFC = "https://services3.arcgis.com/T4QMspbfLg3qTGWY/arcgis/rest/services"

def get(url, path, tries=4, pause=8):
    if os.path.exists(path) and os.path.getsize(path) > 200:
        print("have", path); return
    for k in range(tries):
        try:
            request = urllib.request.Request(url, headers={"User-Agent": "python-urllib"})
            with urllib.request.urlopen(request, timeout=300) as response:
                data = response.read()
            open(path, "wb").write(data); print("wrote", path, len(data)); return
        except Exception as error:
            print("retry", k, error); time.sleep(pause)
    raise SystemExit("failed: " + path)

where = urllib.parse.quote("incidentname='Rhea' AND state='OK'")
get(f"{NIFC}/Historic_Geomac_Perimeters_2018/FeatureServer/0/query?where={where}&outFields=*&outSR={EPSG}&f=geojson",
    f"{ROOT}/reference/geomac_perimeters_utm14n.geojson")
where = urllib.parse.quote("UniqueFireIdentifier='2018-OKOKS-000818'")
get(f"{NIFC}/WFIGS_Incident_Locations/FeatureServer/0/query?where={where}&outFields=*&outSR={EPSG}&f=json",
    f"{ROOT}/reference/wfigs_incident_location.json")
for station in ("WWR", "GAG", "CSM"):
    get("https://mesonet.agron.iastate.edu/cgi-bin/request/asos.py?"
        f"station={station}&data=tmpf&data=dwpf&data=relh&data=drct&data=sknt&data=gust"
        "&year1=2018&month1=4&day1=12&year2=2018&month2=4&day2=16&tz=Etc%2FUTC&format=onlycomma"
        "&latlon=yes&elev=yes&missing=M&trace=T&direct=no&report_type=3",
        f"{ROOT}/source/weather/asos_{station}_2018-04-12_utc.csv")
    time.sleep(8)
