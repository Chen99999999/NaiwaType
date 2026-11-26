"""Convert a local authorized copy of a Naiwa repository into a local skin."""
import argparse
import json
import shutil
import tempfile
from pathlib import Path

from PIL import Image


def convert(asset: Path, output: Path, *, eye_layer: bool = False) -> None:
    with Image.open(asset) as image:
        image = image.convert("RGBA")
        if eye_layer:
            image.thumbnail((128, 128), Image.Resampling.LANCZOS)
        elif image.size != (320, 305):
            raise ValueError(f"Unexpected canvas {image.size}: {asset}")
        image.save(output, format="PNG")


def prepare(source: Path, destination: Path) -> int:
    source, destination = source.resolve(), destination.resolve()
    if destination.exists() or destination.is_relative_to(source):
        raise ValueError("Destination must be a new directory outside the source repository.")
    assets = source / "assets"
    manifest = json.loads((assets / "manifest.json").read_text(encoding="utf-8"))
    clip = next(clip for clip in manifest["clips"] if clip["id"] == "laugh")
    names = clip["frameFiles"]
    if not 1 <= len(names) <= 600 or manifest["fps"] != 30:
        raise ValueError("Expected a 30 fps laugh clip with 1–600 frames.")
    for number, name in enumerate(names, 1):
        if name != f"f{number:04d}.webp":
            raise ValueError(f"Unexpected frame name: {name}")
    candidates = (assets / "laugh", assets / "frames")
    frames = next(folder for folder in candidates if (folder / names[0]).is_file())
    audio = next((file for file in [source / "media/laugh.wav", assets / "audio/laugh-synced.wav"]
                  if file.is_file()), None)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".naiwa-import-", dir=destination.parent) as temp:
        staging = Path(temp) / "skin"
        (staging / "laugh").mkdir(parents=True)
        convert(frames / names[manifest.get("idleFrame", 1) - 1], staging / "idle.png")
        for number, name in enumerate(names, 1):
            convert(frames / name, staging / "laugh" / f"{number:04d}.png")
        for layer in ("backing", "pupil"):
            convert(assets / "eyes" / f"{layer}.png", staging / f"eye-{layer}.png", eye_layer=True)
        if audio is not None:
            shutil.copyfile(audio, staging / "laugh.wav")
        (staging / "naiwa-original.layout").write_text("naiwa-320x305\n", encoding="utf-8")
        staging.rename(destination)
    return len(names)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    print(f"Converted {prepare(args.source, args.destination)} local frames.")
