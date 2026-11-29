"""Export the immutable workbench's card portraits, relic icons and energy orbs."""
import argparse
import base64
import io
import json
from pathlib import Path
import re
import struct
import sys

from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "telemetry"))
from build_native_assets import texture_image
from pck_reader import pck_index, pck_read


def export(game):
    data = json.loads((HERE / "native-game.json").read_text(encoding="utf-8"))["data"]
    source = data["meta"]["nativeSource"]
    release = json.loads((game / "release_info.json").read_text(encoding="utf-8-sig"))
    if (release["version"], release["commit"]) != (source["gameVersion"], source["commit"]):
        raise ValueError("Game build differs from native-game.json")
    pck = game / "SlayTheSpire2.pck"
    index = pck_index(pck)
    assets = {}

    def add(key, remap, size):
        mapping = pck_read(pck, index[remap]).decode()
        path = re.search(r'path(?:\.(?:bptc|s3tc))?="res://([^"]+)"', mapping)[1]
        raw = pck_read(pck, index[path])
        if path.endswith((".bptc.ctex", ".s3tc.ctex")):
            width, height = struct.unpack_from("<HH", raw, 40)
            formats = {17: (1, "BC1"), 18: (2, "BC2"), 19: (3, "BC3"), 22: (7, "BC7")}
            fmt = struct.unpack_from("<I", raw, 48)[0]
            if raw[:4] != b"GST2" or fmt not in formats:
                raise ValueError("Unexpected Godot texture format: " + path)
            image = Image.frombytes("RGBA", (width, height), raw[52:], "bcn", formats[fmt])
        else:
            image = texture_image(raw)
        image.thumbnail(size, Image.Resampling.LANCZOS)
        buffer = io.BytesIO()
        image.save(buffer, "WEBP", quality=80)
        assets[key] = "data:image/webp;base64," + base64.b64encode(buffer.getvalue()).decode()

    portraits = {}
    for path in index:
        if path.startswith("images/packed/card_portraits/") and path.endswith(".png.import"):
            portraits.setdefault(Path(path).name.split(".")[0], []).append(path)
    for card in data["cards"]:
        name = card["id"].lower()
        if name == "mad_science":
            name = "mad_science_" + {"攻击": "attack", "技能": "skill", "能力": "power"}[card["type"]]
        owner_path = "/" + card["ownerId"] + "/"
        portrait = min(portraits[name], key=lambda path: (owner_path not in path, "/beta/" in path, path))
        add(card["uid"], portrait, (360, 460 if card["rarity"] == "先古" else 280))
    for relic in data["meta"]["relics"]:
        name = relic["id"].lower()
        if name == "yummy_cookie":
            name = "yummy_cookie_ironclad"
        icon = "images/relics/" + name + ".png.import"
        if icon not in index:
            icon = "images/relics/beta/" + name + ".png.import"
        add(relic["uid"], icon, (96, 96))
    for path in sorted(index):
        if re.fullmatch(r"images/packed/common_ui/card/energy_\w+\.png\.import", path):
            add(Path(path).name.split(".")[0].replace("_", "-"), path, (96, 96))
    (HERE / "native-art.json").write_text(json.dumps(assets, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    export(parser.parse_args().game)
