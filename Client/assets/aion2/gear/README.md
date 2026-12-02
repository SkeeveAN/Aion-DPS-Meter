# Gear calculator data

`gear_calc.json` — built by `Tools/aion2-dat/build_gear_calc.py` (check: `Tools/aion2-dat/test_gear_calc.py`).

- Item facts (level, origin, soul binding lines, the pool of every slot with the weight, minimum and maximum of each line, stone slots), the craft chains and the class passives come from the
  game's own data tables of the installed client; every name comes from the client's texts.
- The wishes per slot (required stats, order of the stats, the two best passives of a class) are the community guide's (wakayashi.gg/aion2, status in `meta.guideDate`); a snapshot of what was read
  lives in `Tools/aion2-dat/guide/`.
- A chance on the page is `weight / 100000` of the pool (the weights of a pool add up to 100000).
- `ids` maps the stat numbers of the data stream to the stat tokens; the numbers were derived from the client's own value ranges and the stat sheet, not from another project.
