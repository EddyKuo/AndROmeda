import os
import sys

# A Windows console is asked by Rich before Textual has set it up, says that it can do little, and gets 256 colours:
# the dark blue of the head turns navy. All that can run this program have them all (Windows 10, 2017).
if sys.platform == "win32" and sys.getwindowsversion().build >= 15063:
    os.environ.setdefault("TEXTUAL_COLOR_SYSTEM", "truecolor")
