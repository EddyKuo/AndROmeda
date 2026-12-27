"""Leaving the hunting ground and coming back: town service, spare grounds, breaks and quests (263 §10 to §12).

What is still to be done is worked out anew from each frame: how many are in the bag, what the storage holds, what is
damaged. So an answer that was lost, a pause or a new login never makes a step happen twice. What cannot be seen in a
frame, such as a purchase whose answer is missing, is kept in ``state`` and locks further trades.

``trip``     when to go, the round of the NPCs, and the way back; the entry points of the planner are here
``departure``  what other parts of the planner call: ``request`` to go to town, ``wrap_up`` to end there
``state``    what is remembered between frames
``places``   「地圖 X Y」 and the NPC that stands there
``travel``   wing, teleport, navigation, the free warper
``talk``     one conversation, page by page, with the options compared to their texts
``errands``  repair, storage, shop, quests: one step at a time
``goods``    how many of what to store, take, sell and buy
``ledger``   trades checked against what was really gained and lost
``areas``    the hunting ground in use, and the change to a spare one
``rest``     break_schedule
``goals``    goal and quest_goals
``warper``   the menus of the free warper; its maps are in ``warper_table``
"""
