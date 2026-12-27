from __future__ import annotations

import sys
from pathlib import Path

# At the end: this folder has the name of an installed package, which must keep coming first.
sys.path.append(str(Path(__file__).parents[2] / "packaging"))
