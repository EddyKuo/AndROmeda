import sys
from pathlib import Path

# The fake controller is shared with the tests of the console.
sys.path.insert(0, str(Path(__file__).parents[2] / "ui"))
