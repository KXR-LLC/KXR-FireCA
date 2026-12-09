"""Downloads the elevation, the fuel, and the aerial image of the Rhea Fire box on the Fire Grid."""
import os, sys, time, urllib.request
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from grid import EPSG, GRID, WEST, SOUTH, EAST, NORTH, CELL_M, EXTENT

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BBOX = f"{WEST},{SOUTH},{EAST},{NORTH}"

def get(url, path, tries=4):
    if os.path.exists(path) and os.path.getsize(path) > 10000:
        print("have", path); return
    for k in range(tries):
        try:
            request = urllib.request.Request(url, headers={"User-Agent": "python-urllib"})
            with urllib.request.urlopen(request, timeout=300) as response:
                data = response.read()
            if len(data) > 10000:
                open(path, "wb").write(data); print("wrote", path, len(data)); return
            print("short answer", data[:200])
        except Exception as error:
            print("retry", k, error)
        time.sleep(5)
    raise SystemExit("failed: " + path)

def world_file(path, pixel):
    open(path, "w").write(f"{pixel}\n0.0\n0.0\n{-pixel}\n{WEST + 0.5 * pixel}\n{NORTH - 0.5 * pixel}\n")

common = f"bbox={BBOX}&bboxSR={EPSG}&imageSR={EPSG}&f=image"
get("https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer/exportImage?"
    f"{common}&size={GRID},{GRID}&format=tiff&pixelType=F32&interpolation=RSP_BilinearInterpolation",
    f"{ROOT}/source/elevation_32m_utm14n.tif")
world_file(f"{ROOT}/source/elevation_32m_utm14n.tfw", CELL_M)
get("https://lfps.usgs.gov/arcgis/rest/services/Landfire_LF2016/LF2016_FBFM13_CONUS/ImageServer/exportImage?"
    f"{common}&size={GRID},{GRID}&format=tiff&pixelType=U8&interpolation=RSP_NearestNeighbor",
    f"{ROOT}/source/landfire_lf2016_fbfm13_32m_nearest.tif")
world_file(f"{ROOT}/source/landfire_lf2016_fbfm13_32m_nearest.tfw", CELL_M)
# The NAIP service limits the size of one image, so the aerial image comes as 4 tiles of 2048 pixels.
from PIL import Image
tile, pixels = EXTENT / 2, 2048
mosaic = Image.new("RGB", (2 * pixels, 2 * pixels))
for ty in range(2):
    for tx in range(2):
        x0, y1 = WEST + tx * tile, NORTH - ty * tile
        part = f"{ROOT}/imagery/naip_tile_{ty}_{tx}.png"
        get("https://imagery.nationalmap.gov/arcgis/rest/services/USGSNAIPImagery/ImageServer/exportImage?"
            f"bbox={x0},{y1 - tile},{x0 + tile},{y1}&bboxSR={EPSG}&imageSR={EPSG}&f=image&size={pixels},{pixels}"
            "&format=png&bandIds=0,1,2&interpolation=RSP_BilinearInterpolation", part)
        mosaic.paste(Image.open(part).convert("RGB"), (tx * pixels, ty * pixels))
mosaic.save(f"{ROOT}/imagery/naip_16m_4096.jpg", quality=88)
print("wrote the aerial image")
