"""Builds the documentation into docs/site. Open docs/site/index.html to read it."""

import shutil
import subprocess
import sys
from pathlib import Path

import agents
import reference

DOCS = Path(__file__).resolve().parent

if __name__ == "__main__":
    shutil.rmtree(DOCS / "site", ignore_errors=True)
    reference.main()
    subprocess.run([sys.executable, "-m", "zensical", "build", "--clean", "--strict"], cwd=DOCS, check=True)
    agents.main()
