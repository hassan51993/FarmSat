"""Checks whether Sentinel-1 GRD on Microsoft Planetary Computer can be read with no account and no key.

Run by hand in CI (the s1-probe workflow). Prints what it finds; it never prints the token itself.
The field is the public sample pivot on the Cairo-Alexandria desert road.
"""
import json, struct, sys, urllib.request, urllib.error, datetime as dt

STAC = "https://planetarycomputer.microsoft.com/api/stac/v1"
TOKEN = "https://planetarycomputer.microsoft.com/api/sas/v1/token/sentinel-1-grd"
LON, LAT = 30.3908, 30.4071

def get(url, data=None, headers=None, rng=None):
    h = {"User-Agent": "FarmSat-probe", **(headers or {})}
    if rng: h["Range"] = rng
    req = urllib.request.Request(url, data=data, headers=h)
    with urllib.request.urlopen(req, timeout=60) as r:
        return r.status, dict(r.headers), r.read()

today = dt.date.today()
body = json.dumps({
    "collections": ["sentinel-1-grd"],
    "intersects": {"type": "Point", "coordinates": [LON, LAT]},
    "datetime": f"{today - dt.timedelta(days=40)}/{today}",
    "limit": 20,
}).encode()
status, _, raw = get(f"{STAC}/search", body, {"Content-Type": "application/json"})
items = json.loads(raw)["features"]
print(f"search: HTTP {status}, {len(items)} items in 40 days")
if not items: sys.exit("no items")
for it in items[:5]:
    p = it["properties"]
    print(" ", it["id"], p.get("datetime"), p.get("sat:orbit_state"), p.get("sar:instrument_mode"), sorted(it["assets"].keys()))

try:
    status, _, raw = get(TOKEN)
except urllib.error.HTTPError as e:
    sys.exit(f"token: HTTP {e.code} {e.read()[:300]!r}  -> needs an account or key")
tok = json.loads(raw)
print(f"token: HTTP {status}, length {len(tok.get('token',''))}, expires {tok.get('msft:expiry')}")

it = items[0]
href = it["assets"]["vv"]["href"]
print("vv asset:", href.split("?")[0])
status, hdr, head = get(f"{href}?{tok['token']}", rng="bytes=0-65535")
print(f"range read: HTTP {status}, {len(head)} bytes, magic {head[:4]!r}, content-range {hdr.get('Content-Range')}")

# Walk the first IFD: size, sample format and which geo tags the file carries.
le = head[:2] == b"II"
e = "<" if le else ">"
big = struct.unpack(e + "H", head[2:4])[0] == 43
if big:
    off = struct.unpack(e + "Q", head[8:16])[0]; n = struct.unpack(e + "Q", head[off:off+8])[0]; p = off + 8; size = 20
else:
    off = struct.unpack(e + "I", head[4:8])[0]; n = struct.unpack(e + "H", head[off:off+2])[0]; p = off + 2; size = 12
names = {256: "width", 257: "height", 258: "bits", 259: "compression", 322: "tile_w", 323: "tile_h", 339: "sample_format",
         33550: "ModelPixelScale", 33922: "ModelTiepoint", 34264: "ModelTransformation", 34735: "GeoKeyDirectory"}
for i in range(n):
    ent = head[p + i * size: p + (i + 1) * size]
    tag, typ = struct.unpack(e + "HH", ent[:4])
    cnt = struct.unpack(e + ("Q" if big else "I"), ent[4:12] if big else ent[4:8])[0]
    val = struct.unpack(e + ("Q" if big else "I"), ent[12:20] if big else ent[8:12])[0]
    if tag in names:
        print(f"  tag {names[tag]}: count {cnt}" + (f", value {val}" if cnt == 1 else ""))
print("big tiff:", big)

for key in ("schema-calibration-vv", "schema-product-vv"):
    if key in it["assets"]:
        status, _, raw = get(f"{it['assets'][key]['href']}?{tok['token']}", rng="bytes=0-1023")
        print(f"{key}: HTTP {status}, starts {raw[:60]!r}")
print("OK: read with no account and no key")
