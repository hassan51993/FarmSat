"""Places each narration line at the time its caption appears in the cut video.

Usage: python3 narration_times.py demo-captions.json demo-waits.json narration.json out.json
demo-captions.json lists {"id", "t"} in recording seconds; demo-waits.json the waits that cut_demo.py removes.
Each narration line names the caption it belongs to by "id", and may give "hold": seconds after its caption
at which the picture is held while the line needs more time. The result has the "at" and "hold_at" that
voice_demo.py reads.
"""
import json
import sys

captions_file, waits_file, narration_file, out = sys.argv[1:5]
caption = {c["id"]: c["t"] for c in json.load(open(captions_file))}
cuts = [(a + 1.0, b - 0.5) for a, b in json.load(open(waits_file)) if b - a > 2.5]


def cut_time(t):
    return t - sum(min(b, t) - a for a, b in cuts if t > a)


lines = []
for x in json.load(open(narration_file)):
    at = round(cut_time(caption[x["id"]]), 2)
    line = {"at": at, "text": x["text"]}
    if "hold" in x:
        line["hold_at"] = round(at + x["hold"], 2)
    lines.append(line)
for p, q in zip(lines, lines[1:]):
    if q["at"] <= p["at"]:
        raise SystemExit(f"lines out of order at {q['at']}")
json.dump(lines, open(out, "w"), ensure_ascii=False, indent=1)
print(f"{len(lines)} lines, last at {lines[-1]['at']} s")
