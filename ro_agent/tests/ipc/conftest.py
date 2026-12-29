"""These tests also use the builders of the engine tests, and look into the statistics."""

import sys
from pathlib import Path

for folder in ("engine", "replay"):
    sys.path.insert(0, str(Path(__file__).parents[1] / "unit" / folder))
