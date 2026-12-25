"""Cuts the waits for satellite data out of the raw demo recording and encodes a phone-friendly MP4.

Usage: python3 cut_demo.py raw.webm demo-waits.json out.mp4
demo-waits.json is a list of [start, end] seconds noted by the recording script. Each wait keeps its first
second (the "loading" moment) and its last half second; the rest is cut.
"""
import json
import subprocess
import sys

raw, waits_file, out = sys.argv[1:4]
waits = json.load(open(waits_file))
cuts = [(a + 1.0, b - 0.5) for a, b in waits if b - a > 2.5]
keep = "+".join(f"between(t,{a:.2f},{b:.2f})" for a, b in cuts)
select = f"select='not({keep})',setpts=N/FRAME_RATE/TB," if cuts else ""
vf = f"fps=25,{select}scale=1280:720:flags=lanczos,format=yuv420p"
print(f"{len(cuts)} cuts, {sum(b - a for a, b in cuts):.0f} s removed")
subprocess.run([
    "ffmpeg", "-y", "-loglevel", "error", "-i", raw, "-an", "-vf", vf,
    "-c:v", "libx264", "-profile:v", "high", "-level", "4.0", "-preset", "slow", "-crf", "24",
    "-movflags", "+faststart", out,
], check=True)
dur = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", out],
                     capture_output=True, text=True, check=True).stdout.strip()
print(f"length {float(dur):.1f} s")
