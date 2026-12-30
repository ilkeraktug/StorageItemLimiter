# Steam Workshop page

## Updating the Workshop item

1. Push to `main` first: the description loads its pictures from GitHub.
2. `bash Steam/prepare-upload.sh` puts the full mod (1.5, 1.6, 1.7) into the game's Mods folder.
   Test runs leave only one version there, so do this right before uploading.
3. Start RimWorld, Mods, select the local (not Workshop) Storage Item Limiter, press "Upload".
   This updates the files, `About/Preview.png`, the version tags, and resets the description to `About.xml`'s.
4. On the Workshop page: Edit title & description, paste `description.bbcode`, save.
5. "Add/edit images": remove the old gallery images, add `gallery/` in file-name order.
6. Add a change note (Change Notes tab), e.g. the "November 2026 update" list.

## Files

- `description.bbcode` - paste into the Workshop item's description (Steam's limit is 8000 characters).
- `img/` - pictures used in the description. The description loads them from
  `raw.githubusercontent.com/ilkeraktug/StorageItemLimiter/main/Steam/img/`, so push them to `main` first.
- `About/Preview.png` - the Workshop thumbnail (960x540).

Gallery screenshots: `gallery/`, upload in file-name order with "Add/edit images":

1. `1_overlay.png` - the whole base with the limits overlay on
2. `2_set_limits.png` - Set limits on the kitchen stockpile, in stacks
3. `3_limits_tab.png` - Limits tab of the workshop shelf, steel over its limit
4. `4_buttons.png` - red "!" and the Limits / Copy / Paste / Haul extra out buttons
5. `5_linked_shelves.png` - the two linked dining shelves share one limit
6. `6_not_allowed.png` - limiting items the stockpile doesn't take
7. `7_limit_in_stacks.png` - the small limit window, 2 stacks of rice

Regenerate them with `Tests/run-tests.sh demo.screenshots` (builds the small colony from `demo.colony`,
1280x720, saves to `Tests/Profile/SILTests/shots/`), copy them into `gallery/` under the names above, and crop
the three description pictures into `img/` (overlay, set_limits, limits_tab).
