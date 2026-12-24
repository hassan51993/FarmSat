# Data notes

## The -0.1 offset

Since processing baseline 04.00 (January 2022), Sentinel-2 L2A digital numbers carry a +1000 offset, and STAC
items describe it with `raster:bands` `scale: 0.0001, offset: -0.1`.

While building FarmSat (December 2026) the scene `S2B_36RTU_20261221_0_L2A` in the public `sentinel-cogs`
bucket had that offset in its metadata, but about 12% of red pixels in a vegetated area were below DN 1000.
With the offset applied they would be negative reflectance, which is impossible at that scale. So the pixels
were already harmonized.

FarmSat therefore checks each scene: when 1% or more of non-zero red values in the window around the field are
below 1000, it drops the offset for red and NIR and adds a warning. Over a field with no dark pixels at all
(pure sand) the check cannot tell; the error then is small (about 0.03 NDVI on sand).

## Cloud

The `SCL` layer (20 m) marks cloud shadow (3), cloud (8, 9), cirrus (10) and snow (11). FarmSat counts those
only inside the field, not over the 110 km scene, which is what the scene's own `eo:cloud_cover` measures.

## Output grid

Images are resampled (nearest neighbour) onto square Web Mercator pixels about 10 m wide, so they sit exactly
on a Leaflet map with `L.imageOverlay`. `ndvi.tif` is in EPSG:3857, UInt16, value = (NDVI + 1) × 10000, 0 = no data.
