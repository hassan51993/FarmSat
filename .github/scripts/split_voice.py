"""Splits one narration recording into one clip per line, using its sentence timings.

Usage: python3 split_voice.py narration.json all.mp3 all.srt out_dir
The sentences in all.srt are matched, in order, to the lines of narration.json.
"""
import json
import os
import re
import subprocess
import sys

narration, audio, srt, out = sys.argv[1:5]
lines = [x["text"] for x in json.load(open(narration))]


def ts(s):
    h, m, rest = s.split(":")
    sec, ms = rest.split(",")
    return int(h) * 3600 + int(m) * 60 + int(sec) + int(ms) / 1000


cues = []
for block in open(srt, encoding="utf-8").read().strip().split("\n\n"):
    parts = block.strip().split("\n")
    a, b = parts[1].split(" --> ")
    cues.append((ts(a), ts(b), " ".join(parts[2:])))

norm = lambda s: re.sub(r"\s+", "", s)
os.makedirs(out, exist_ok=True)
k = 0
for i, line in enumerate(lines):
    want, got, start = norm(line), "", None
    while k < len(cues) and len(norm(got)) < len(want):
        if start is None:
            start = cues[k][0]
        got += cues[k][2]
        end = cues[k][1]
        k += 1
    if norm(got) != want:
        raise SystemExit(f"line {i} does not match the sentences: {got!r}")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", audio, "-ss", f"{max(0, start - 0.05):.3f}",
                    "-to", f"{end + 0.05:.3f}", "-c:a", "libmp3lame", "-q:a", "3", f"{out}/{i:02d}.mp3"], check=True)
    print(f"{i:02d} {start:6.2f}-{end:6.2f}")
if k != len(cues):
    raise SystemExit("sentences left over")
