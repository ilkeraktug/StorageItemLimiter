# Steam Workshop page

- `description.bbcode` - paste into the Workshop item's description (Steam's limit is 8000 characters).
- `img/` - pictures used in the description. The description loads them from
  `raw.githubusercontent.com/ilkeraktug/ThingLimiter/main/Steam/img/`, so push them to `main` first.
- `About/Preview.png` - the Workshop thumbnail (960x540).

Gallery screenshots (upload in this order with "Add/edit images"), from `Tests/Profile/SILTests/shots/`:

1. `1_overlay.png` - Limits overlay on the map
2. `5_set_limits.png` - Set limits window
3. `3_tab_grouped.png` - Limits tab, red over-limit mark, Haul extra out
4. `4_tab_linked.png` - Linked shelves share limits
5. `6_not_allowed.png` - Allow the items you limit
6. `2_badges.png` - Copy limits / Paste limits buttons

Regenerate them with the demo test (`Tests/open-demo.bat`).
