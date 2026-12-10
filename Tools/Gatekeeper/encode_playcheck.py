"""Encode the latest MountainPass play capture with its Unity audio and encounter telemetry."""
from pathlib import Path
import subprocess

import imageio_ffmpeg
import numpy as np
from PIL import Image, ImageDraw, ImageFont

frames = Path("Temp/IgrisFrames")
out = Path("Verification/Igris")
font = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 15)
title_font = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 17)
labels = {"Guards": "왕좌실 근위병", "Awakening": "왕좌에서 일어선 이그리트",
          "Phase1": "핏빛의 기사 이그리트   ·   1페이즈", "Phase2": "핏빛의 기사 이그리트   ·   2페이즈",
          "Phase3": "핏빛의 기사 이그리트   ·   3페이즈", "Victory": "이그리트의 최후"}
ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
for stage, title in labels.items():
    directory = frames / stage
    rows = [line.split("\t", 6) for line in (directory / "frames.tsv").read_text(encoding="utf-8-sig").splitlines()]
    audio = directory / "audio.f32"
    cmd = [ffmpeg, "-y", "-hide_banner", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24",
           "-s", "854x536", "-framerate", "12", "-i", "pipe:0", "-f", "f32le", "-ar", "48000", "-ac", "2",
           "-i", str(audio), "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p",
           "-c:a", "aac", "-b:a", "144k", "-shortest", "-movflags", "+faststart", str(out / (stage + ".mp4"))]
    with subprocess.Popen(cmd, stdin=subprocess.PIPE) as encoder:
        for index, act, phase, hp, west, east, prompt in rows:
            with Image.open(directory / f"{int(index):05d}.jpg") as frame:
                card = Image.new("RGB", (854, 536), (17, 17, 23))
                card.paste(frame, (0, 0))
            draw = ImageDraw.Draw(card)
            draw.text((18, 487), title, fill=(237, 218, 188), font=title_font)
            if stage == "Guards":
                state = f"서쪽 {west} / 350     동쪽 {east} / 350"
            elif stage == "Awakening":
                state = "성문 봉쇄" if act == "Seal" else "왕좌에서 계단으로"
            elif stage == "Victory":
                state = "처치 완료" if act == "Cleared" else "무릎을 꿇는 기사"
            else:
                state = prompt + f"     ·     {hp} / 3600"
                draw.rectangle((18, 526, 836, 529), fill=(55, 39, 48))
                if int(hp):
                    draw.rectangle((18, 526, 18 + round(818*int(hp)/3600), 529), fill=(181, 63, 62))
            draw.text((834, 490), state, anchor="ra", fill=(199, 199, 209), font=font)
            encoder.stdin.write(card.tobytes())
        encoder.stdin.close()
        if encoder.wait():
            raise RuntimeError(f"Failed to encode {stage}")
    subprocess.run([ffmpeg, "-v", "error", "-i", str(out / (stage + ".mp4")), "-f", "null", "-"], check=True)
    pcm = np.memmap(audio, dtype="<f4", mode="r")
    print(f"{stage}: {len(rows)} frames, {len(rows)/12:.2f}s, stereo {len(pcm)/96000:.2f}s, peak {np.max(np.abs(pcm)):.3f}", flush=True)

