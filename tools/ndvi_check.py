"""Optional cross-check: compute NDVI for one point with rasterio and compare with FarmSat.

pip install rasterio pyproj
python tools/ndvi_check.py <scene folder url> <lat> <lon>
e.g. https://sentinel-cogs.s3.us-west-2.amazonaws.com/sentinel-s2-l2a-cogs/36/R/TU/2026/12/S2B_36RTU_20261221_0_L2A 30.4071 30.3908
"""
import sys

import rasterio
from pyproj import Transformer


def main(base: str, lat: float, lon: float) -> None:
    with rasterio.open(f"{base}/B04.tif") as red, rasterio.open(f"{base}/B08.tif") as nir:
        x, y = Transformer.from_crs("EPSG:4326", red.crs, always_xy=True).transform(lon, lat)
        r = next(red.sample([(x, y)]))[0]
        n = next(nir.sample([(x, y)]))[0]
    # FarmSat uses DN * 0.0001 (and drops the -0.1 offset when the file is already harmonized).
    print(f"red DN {r}, nir DN {n}, NDVI {(n - r) / (n + r):.3f}")


if __name__ == "__main__":
    main(sys.argv[1], float(sys.argv[2]), float(sys.argv[3]))
