"""
Monta el vídeo final: diapositivas con la voz en off + demo (con su sonido original) + cierre.

Las grabaciones se ordenan por su número en el nombre ("Grabación" = 1, "Grabación (2)" = 2, ...) y se
asignan en ese orden a las diapositivas de --map (por defecto 1-9; una décima grabación iría al cierre).
A cada grabación se le recortan los silencios del principio y del final, se limpia el ruido y se
normaliza el volumen. Cada diapositiva dura lo que su audio; las que no tienen voz duran SILENT_DUR.

Uso:
    python montar_video.py --slides CARPETA_PNG --audio CARPETA_GRABACIONES --demo DEMO.mp4 --out VIDEO.mp4
           [--map 1,2,3,4,5,6,7,8,9,11] [--only N]   (--only N: prueba con las N primeras diapositivas)
"""

import argparse
import glob
import os
import re
import subprocess
import tempfile
import wave

import imageio_ffmpeg

FF = imageio_ffmpeg.get_ffmpeg_exe()
FPS = 30
SIZE = "1920:1080"
XFADE = 0.4            # fundido entre segmentos (s)
FADE_ENDS = 0.8        # fundido desde/hacia negro al principio y al final (s)
LEAD, TAIL = 0.5, 0.7  # silencio antes y después de cada frase en su diapositiva (s)
DEMO_SLIDE = 10        # la diapositiva «Demo» va justo antes del vídeo de la demo
SILENT_DUR = {10: 3.0, 11: 7.0}  # duración de las diapositivas sin voz (s)
TRIM = "silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.15"
VOICE = (f"highpass=f=80,afftdn=nf=-25,{TRIM},areverse,{TRIM},areverse,"
         "loudnorm=I=-16:TP=-1.5:LRA=11")
DEMO_AUDIO = "loudnorm=I=-18:TP=-1.5:LRA=11"   # la demo está grabada muy baja (-32 LUFS)
VENC = ["-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p", "-r", str(FPS)]
AENC = ["-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2"]


def run(args):
    subprocess.run([FF, "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def wav_seconds(path):
    with wave.open(path) as w:
        return w.getnframes() / w.getframerate()


def rec_number(path):
    m = re.search(r"\((\d+)\)\s*\.\w+$", os.path.basename(path))
    return int(m.group(1)) if m else 1


def clean_voice(src, dst):
    run(["-i", src, "-af", VOICE, "-ar", "48000", "-ac", "2", dst])
    return wav_seconds(dst)


def still_segment(png, voice, dur, dst):
    vf = f"scale={SIZE},setsar=1,format=yuv420p"
    if voice:
        audio_in = ["-i", voice]
        af = f"[1:a]adelay={int(LEAD * 1000)}:all=1,apad[a]"
    else:
        audio_in = ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]
        af = "[1:a]anull[a]"
    run(["-loop", "1", "-framerate", str(FPS), "-i", png, *audio_in,
         "-filter_complex", f"[0:v]{vf}[v];{af}", "-map", "[v]", "-map", "[a]", "-t", f"{dur:.3f}",
         *VENC, *AENC, dst])


def demo_segment(demo, dst):
    run(["-i", demo, "-filter_complex",
         f"[0:v]scale={SIZE},setsar=1,fps={FPS},format=yuv420p[v];[0:a]{DEMO_AUDIO},aresample=48000[a]",
         "-map", "[v]", "-map", "[a]", *VENC, *AENC, dst])


def probe_seconds(path):
    out = subprocess.run([FF, "-hide_banner", "-i", path], capture_output=True, text=True).stderr
    h, m, s = out.split("Duration: ")[1].split(",")[0].split(":")
    return int(h) * 3600 + int(m) * 60 + float(s)


def join(segments, durations, dst):
    """Une los segmentos con un fundido cruzado de XFADE s y funde a negro al principio y al final."""
    args = []
    for s in segments:
        args += ["-i", s]
    parts, v, a, t = [], "[0:v]", "[0:a]", durations[0]
    for k in range(1, len(segments)):
        off = t - XFADE
        parts.append(f"{v}[{k}:v]xfade=transition=fade:duration={XFADE}:offset={off:.3f}[v{k}]")
        parts.append(f"{a}[{k}:a]acrossfade=d={XFADE}[a{k}]")
        v, a = f"[v{k}]", f"[a{k}]"
        t = off + durations[k]
    out_start = t - FADE_ENDS
    parts.append(f"{v}fade=t=in:d={FADE_ENDS},fade=t=out:st={out_start:.3f}:d={FADE_ENDS}[vo]")
    parts.append(f"{a}afade=t=in:d={FADE_ENDS},afade=t=out:st={out_start:.3f}:d={FADE_ENDS}[ao]")
    run([*args, "-filter_complex", ";".join(parts), "-map", "[vo]", "-map", "[ao]",
         *VENC, "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-movflags", "+faststart", dst])
    return t


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slides", required=True)
    ap.add_argument("--audio", required=True)
    ap.add_argument("--demo", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--map", default="1,2,3,4,5,6,7,8,9,11")
    ap.add_argument("--only", type=int, default=0)
    a = ap.parse_args()

    slides = sorted(glob.glob(os.path.join(a.slides, "*.png")))
    recs = sorted((p for p in glob.glob(os.path.join(a.audio, "Grabaci*"))
                   if p.lower().endswith((".m4a", ".wav", ".mp3"))), key=rec_number)
    targets = [int(x) for x in a.map.split(",")]
    voice_of = dict(zip(targets, recs))
    n = a.only or len(slides)
    for i in range(1, n + 1):
        src = os.path.basename(voice_of[i]) if i in voice_of else "(sin voz)"
        print(f"Diapositiva {i:02d} {os.path.basename(slides[i - 1])} <- {src}")

    tmp = tempfile.mkdtemp(prefix="wildwing_video_")
    segments, durations = [], []
    for i in range(1, n + 1):
        voice = None
        if i in voice_of:
            voice = os.path.join(tmp, f"voz_{i:02d}.wav")
            secs = clean_voice(voice_of[i], voice)
            dur = LEAD + secs + TAIL
            print(f"  voz {i:02d}: {secs:.1f} s tras recortar (original {probe_seconds(voice_of[i]):.1f} s)")
        else:
            dur = SILENT_DUR.get(i, 4.0)
        seg = os.path.join(tmp, f"seg_{i:02d}.mkv")
        still_segment(slides[i - 1], voice, dur, seg)
        segments.append(seg)
        durations.append(dur)
        if i == DEMO_SLIDE:
            seg = os.path.join(tmp, "seg_demo.mkv")
            demo_segment(a.demo, seg)
            segments.append(seg)
            durations.append(probe_seconds(seg))
    total = join(segments, durations, a.out)
    print(f"Vídeo: {a.out} ({total:.1f} s, {len(segments)} segmentos)")


if __name__ == "__main__":
    main()
