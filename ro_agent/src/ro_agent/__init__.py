"""ro_client 的外部自動遊玩外掛。設計見 docs/2-dev/26-agent/267-python-agent-implementation.md。"""

__version__ = "1.0.0"
# What the game knows us by, and the name of our folder among its plugins. packaging/release.py runs without us and has
# its own; tests/release compares the two.
PLUGIN_ID = "ro-agent"
