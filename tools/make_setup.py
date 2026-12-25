"""Makes out/Whenever-Setup.exe out of out/Whenever.exe. Needs Inno Setup 6. Prints the version with --version."""

import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
version = re.search(r'AssemblyVersion\("(\d+\.\d+\.\d+)', (ROOT / "src" / "App.cs").read_text("utf-8")).group(1)
if "--version" in sys.argv:
    print(version)
    sys.exit()
compiler = shutil.which("iscc") or r"C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not Path(compiler).is_file():
    sys.exit("Inno Setup 6 isn't on this computer: https://jrsoftware.org/isinfo.php")
subprocess.run([compiler, "/Qp", f"/DVersion={version}", str(ROOT / "installer" / "whenever.iss")], check=True)
made = ROOT / "out" / "Whenever-Setup.exe"
print(f"Made {made} ({made.stat().st_size / 1024:.0f} KB)")
