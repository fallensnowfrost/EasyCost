"""Validate the Release icon resources with Python 3, no dependencies."""
from pathlib import Path
import struct
import xml.etree.ElementTree as XML

project = Path(__file__).resolve().parents[1] / "src/EasyCost.Desktop"
assets = project / "Assets"
exe = (project / "bin/Release/net10.0-windows/EasyCost.Desktop.exe").read_bytes()
ico = (assets / "EasyCost.ico").read_bytes()
sizes = (16, 24, 32, 48, 64, 128, 256)
assert struct.unpack_from("<HHH", ico) == (0, 1, len(sizes))
for i, n in enumerate(sizes):
    w,h,depth,length,offset = struct.unpack_from("<BB4xHII", ico, 6+i*16)
    assert (w or 256, h or 256, depth) == (n,n,32)
    frame = ico[offset:offset+length]
    assert frame.startswith(b"\x89PNG\r\n\x1a\n")
    assert struct.unpack_from(">II",frame,16)==(n,n)
    assert frame in exe, f"Missing {n}px in EXE"
assert struct.unpack_from(">II",(assets/"Logo/EasyCost-1024.png").read_bytes(),16)==(1024,1024)
paths = {node.attrib["{http://schemas.microsoft.com/winfx/2006/xaml}Key"]:node.text
         for node in XML.parse(assets/"Glyphs.xaml").getroot()}
sources = [f for folder in ("Navigation","Categories") for f in (assets/folder).glob("*.svg")]
assert len(paths)==len(sources)==37
for svg in sources:
    assert paths["icon."+svg.stem]==XML.parse(svg).getroot()[0].attrib["d"]
print("PASS 7 ICO frames embedded in EXE, 1024 PNG, 37 SVG/WPF pairs")
