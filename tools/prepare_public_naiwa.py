"""Build the bundled MIT skin from a local Codex Voice Input checkout."""
import argparse
import hashlib
import shutil
from pathlib import Path

from PIL import Image

FOOT_FRAME_SHA256 = "73027ac268b19c66ec805d3db44378599c2074c8a84f3dc3ba11484f564280f4"


def frame(path: Path) -> Image.Image:
    with Image.open(path) as image:
        if image.size != (180, 180):
            raise ValueError(f"Unexpected input size: {path.name}")
        return image.convert("RGBA")


def fit(image: Image.Image) -> Image.Image:
    return image.crop((1, 18, 172, 180)).resize((320, 305), Image.Resampling.LANCZOS)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Local checkout of the credited source")
    parser.add_argument("destination", type=Path, help="New local naiwa-assets directory")
    args = parser.parse_args()
    pet = args.source / "assets/pet"
    foot = pet / "listen/012.png"
    if hashlib.sha256(foot.read_bytes()).hexdigest() != FOOT_FRAME_SHA256:
        raise ValueError("Use the credited source commit for the calibrated foot frame.")

    ids = range(22)
    laugh = [fit(frame(pet / "listen" / f"{i:03d}.png")) for i in ids]
    idle = fit(frame(pet / "idle/000.png"))
    # Sample the right flank and foot from the author's animation frame.
    foot_atlas = frame(foot).transform((384, 640), Image.Transform.AFFINE,
                                     (.205, 0, 54, 0, .258, 6.6), Image.Resampling.BICUBIC)
    target = args.destination
    target.mkdir()
    (target / "laugh").mkdir()
    idle.save(target / "idle.png")
    foot_atlas.save(target / "foot-source.png")
    for i in range((len(laugh) * 30 + 7) // 8):
        laugh[i * 8 // 30].save(target / "laugh" / f"{i + 1:04d}.png")
    shutil.copyfile(pet / "sounds/laugh.wav", target / "laugh.wav")
    (target / "naiwa-original.layout").write_text("naiwa-320x305\n", encoding="utf-8")


if __name__ == "__main__":
    main()

