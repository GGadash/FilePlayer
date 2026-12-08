"""Build FilePlayer's geometric app icon; requires Pillow."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[1]
assets = root / "src/MFSP.App/Assets"
assets.mkdir(parents=True, exist_ok=True)
scale = 4
image = Image.new("RGBA", (256 * scale, 256 * scale))
draw = ImageDraw.Draw(image)
def box(values):
    return tuple(int(v * scale) for v in values)
draw.rounded_rectangle(box((4, 4, 252, 252)), radius=48 * scale, fill="#101827")
draw.rounded_rectangle(box((34, 28, 222, 164)), radius=18 * scale, fill="#29B8A3")
draw.rounded_rectangle(box((45, 39, 211, 153)), radius=10 * scale, fill="#183347")
draw.polygon([box((104, 64)), box((104, 130)), box((162, 97))], fill="#FFFFFF")
draw.rounded_rectangle(box((79, 172, 177, 179)), radius=3 * scale, fill="#F2C66D")
font = ImageFont.truetype("C:/Windows/Fonts/seguisb.ttf", 45 * scale)
draw.text(box((128, 210)), "FP", font=font, fill="#FFFFFF", anchor="mm")
image = image.resize((256, 256), Image.Resampling.LANCZOS)
image.save(assets / "FP.png")
image.save(assets / "FP.ico", sizes=[(n, n) for n in (16, 24, 32, 48, 64, 128, 256)])
(assets / "FP.svg").write_text('''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
<rect x="4" y="4" width="248" height="248" rx="48" fill="#101827"/>
<rect x="34" y="28" width="188" height="136" rx="18" fill="#29B8A3"/>
<rect x="45" y="39" width="166" height="114" rx="10" fill="#183347"/>
<path d="M104 64V130L162 97Z" fill="white"/>
<rect x="79" y="172" width="98" height="7" rx="3" fill="#F2C66D"/>
<text x="128" y="225" text-anchor="middle" font-family="Segoe UI, sans-serif" font-weight="600" font-size="45" fill="white">FP</text>
</svg>''', encoding="utf-8")
print(assets / "FP.ico")
