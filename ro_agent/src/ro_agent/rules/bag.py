"""What the game says about the bag: how heavy it may get, how much goes in, and the wings in it."""

from __future__ import annotations

# From NO_REGEN_PCT of the weight limit on, HP and SP do not come back by themselves; from OVERWEIGHT_PCT on nobody can
# attack or cast. ro_server: BattleConfig natural_heal_weight_rate 70 and major_overweight_rate 90, as rAthena has them
# for renewal (its 50 is for pre-renewal) (263 §11).
NO_REGEN_PCT = 70
OVERWEIGHT_PCT = 90
# So we stay below: always, and when we mean to sit down and rest.
MAX_WEIGHT_PCT = OVERWEIGHT_PCT - 1
MAX_WEIGHT_WHEN_RESTING_PCT = NO_REGEN_PCT - 1
# It has this many places.
BAG_SLOTS = 100

FLY_WING, BUTTERFLY_WING = 601, 602
# What a novice is given: they do the same, no shop has them and no storage takes them. Used up first.
FREE_FLY_WING, FREE_BUTTERFLY_WING = 12323, 12324
# What a wing costs as long as no shop has told us.
WING_ZENY = {FLY_WING: 250, BUTTERFLY_WING: 1_000}
