"""Puts the narration on the demo video, holding the picture where a line needs more time.

Usage: python3 voice_demo.py silent.mp4 narration.json voice_dir out.mp4
narration.json lists {"at": seconds, "text": ...}; voice_dir holds one clip per line, 00.mp3, 01.mp3, ...
Each line starts at its "at" time. When a line is longer than the video until the next line, the last frame
before the next line is held until the line ends, or the frame at "hold_at" seconds if the line gives one.
"""
import json
import os
import subprocess
import sys

video, narration, voice_dir, out = sys.argv[1:5]
GAP = 0.35  # silence after each line


def duration(path):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path],
                       capture_output=True, text=True, check=True)
    return float(r.stdout.strip())


lines = json.load(open(narration))
total = duration(video)
clips = [os.path.join(voice_dir, f"{i:02d}.mp3") for i in range(len(lines))]
starts = [x["at"] for x in lines] + [total]

parts, vf, delays, t_out, holds = [], [], [], 0.0, 0.0
for i, x in enumerate(lines):
    a, b = starts[i], starts[i + 1]
    need = duration(clips[i]) + GAP
    hold = max(0.0, need - (b - a))
    holds += hold
    h = x.get("hold_at", b)  # where the picture is held, by default just before the next line
    vf.append(f"[0:v]trim=start={a:.3f}:end={h:.3f},setpts=PTS-STARTPTS,"
              f"tpad=stop_mode=clone:stop_duration={hold:.3f}[v{i}h]")
    if h < b:
        vf.append(f"[0:v]trim=start={h:.3f}:end={b:.3f},setpts=PTS-STARTPTS[v{i}t];[v{i}h][v{i}t]concat=n=2:v=1:a=0[v{i}]")
    else:
        vf[-1] = vf[-1].replace(f"[v{i}h]", f"[v{i}]")
    delays.append(t_out)
    t_out += (b - a) + hold
    print(f"{i:02d} at {a:6.1f}s out {delays[-1]:6.1f}s line {need - GAP:4.1f}s hold {hold:4.1f}s")

# The part of the video before the first line, if any, comes first.
pre = starts[0]
final = pre + t_out
graph = []
if pre > 0.01:
    graph.append(f"[0:v]trim=end={pre:.3f},setpts=PTS-STARTPTS[vpre]")
    delays = [d + pre for d in delays]
graph += vf
names = (["[vpre]"] if pre > 0.01 else []) + [f"[v{i}]" for i in range(len(lines))]
graph.append(f"{''.join(names)}concat=n={len(names)}:v=1:a=0,format=yuv420p[v]")
for i, d in enumerate(delays):
    ms = int(d * 1000)
    graph.append(f"[{i + 1}:a]aresample=48000,adelay={ms}|{ms},apad=whole_dur={final:.3f}[a{i}]")
graph.append(f"{''.join(f'[a{i}]' for i in range(len(lines)))}amix=inputs={len(lines)}:normalize=0:duration=longest,"
             f"loudnorm=I=-16:TP=-1.5:LRA=11[a]")

cmd = ["ffmpeg", "-y", "-loglevel", "error", "-i", video]
for c in clips:
    cmd += ["-i", c]
cmd += ["-filter_complex", ";".join(graph), "-map", "[v]", "-map", "[a]",
        "-c:v", "libx264", "-profile:v", "high", "-level", "4.0", "-preset", "slow", "-crf", "24",
        "-c:a", "aac", "-b:a", "128k", "-ar", "48000", "-shortest", "-movflags", "+faststart", out]
subprocess.run(cmd, check=True)
print(f"held the picture for {holds:.1f} s in all; length {duration(out):.1f} s")
