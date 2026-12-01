"""Deterministic scheduling fixture, not an engine/HUD performance measurement."""
import json
from collections import Counter

def run(players, staggered=False, delayed=False, seconds=4):
    due = [None] * players
    opened = [False] * players
    renders = Counter()
    schedules = 0
    # 64 changed-XP events/s per viewer; one pending 250ms timer per viewer.
    for tick in range(seconds * 64 + 1):
        for viewer in range(players):
            open_tick = (viewer % 64 if staggered else 0) + (64 if delayed else 0)
            if tick < open_tick: continue
            if not opened[viewer]:
                opened[viewer] = True
                renders[tick] += 1 # cold open paints once immediately
            if due[viewer] == tick:
                renders[tick] += 1
                due[viewer] = None
            if due[viewer] is None:
                due[viewer] = tick + 16
                schedules += 1
    return dict(players=players,staggered=staggered,delayed=delayed,
                seconds=seconds,total_paints=sum(renders.values()),
                max_paints_same_tick=max(renders.values(),default=0),
                pending_timers=sum(x is not None for x in due),timers_created=schedules,
                steady_upper_paints_per_second=players*4)

results=[run(n,stagger,delay) for n in (0,1,24,48)
         for stagger,delay in ((False,False),(True,False),(False,True))]
assert all(x['pending_timers'] <= x['players'] for x in results)
assert run(48)['max_paints_same_tick'] == 48
assert run(48)['steady_upper_paints_per_second'] == 192
print(json.dumps({'kind':'scheduling_fixture_no_native_calls','results':results},indent=2))
