"""Compile extracted production image lifecycle methods. Run from the prepared checkout."""
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory

probe=Path(__file__).resolve().parent
source=Path(sys.argv[1]).read_text()
field=re.search(r"^        private readonly string atlasPrefix = .*?;$",source,re.M)
is_downloader="DownloadImagesThenShow" in source
names = ("ShowNoticeDialog","DestroyNoticeTextures","DownloadImagesThenShow") if is_downloader else ("PlaceImage","ReleaseImages","ShutDownProcess")
methods=[]
for name in names:
    # Match exact signature before crossing line breaks.
    method=re.search(r"^        (?:private|public) [^\n]+? "+name+r"\([^{};]*?\)\n.*?^        }",source,re.M|re.S)
    if method: methods.append(method[0])
body=(probe/("DownloadProbe.cs" if is_downloader else "AtlasProbe.cs")).read_text().replace("// FIELD",field[0] if field else "").replace("// METHODS","\n".join(methods))
with TemporaryDirectory() as directory:
    cs=Path(directory)/"AtlasProbe.cs"
    cs.write_text(body)
    exe=cs.with_suffix(".exe")
    subprocess.run(["sh","tools/rain-meadow/csc.sh","-langversion:latest","-nowarn:0649",f"-out:{exe}",str(cs)],check=True)
    sys.exit(subprocess.run(["mono",str(exe)]).returncode)
