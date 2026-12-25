# Quest Compass

Quest Compass lists available quests, ranks major unlocks first, and opens using `/qcompass`.

## Install in Dalamud

Once a build succeeds and a release is published, add this custom repository URL in `/xlsettings` → Experimental → Custom Plugin Repositories:

```
https://raw.githubusercontent.com/mjtaylor31666/QuestCompass/main/pluginmaster.json
```

Save, open `/xlplugins`, and search for Quest Compass. If the feed is empty, the plugin has not yet been successfully built and published. Do not use the individual source repository page as a Dalamud repository URL.

## Queue quests

Use the independent search bars in **Available quests** and **Queue** to find quests by name (or unlock reason/job in Available, and status in Queue). Clear search restores the full filtered list. Queue search is view-only: original order numbers, Up/Down actions, and auto-start order refer to the full non-skipped queue. **Queue all shown** still only adds the visible results in priority order.

Open `/qcompass`, click a quest's checkbox to add it to your saved queue, and select **Queue (N)** to see quests in the order you chose. **Queue all shown (N)** adds every quest currently displayed, highest priority first, with previously queued quests outside the filter retained at the end. Clear search and turn off Only unlocks to queue all available quests. Use **Up** and **Down** to reorder, and uncheck a quest to remove it. Accepted and temporarily unavailable quests stay queued. Completed quests are automatically hidden from Available quests and removed from the saved queue, even when auto-start is off. **Clear queue** removes everything after confirmation. The list is saved separately for each character in your local Dalamud configuration.

Uncheck **Include aether current quests** to hide all quests identified by the game's AetherCurrent reward sheet. Queue All only adds enabled quests; previously queued aether current quests stay saved with an "Aether current disabled" status and are skipped when choosing the next manual or automatic quest. Re-enable the checkbox to restore them in the saved order. The filter is saved in the local plugin configuration and does not cancel a quest already running through WigglyQuest. Because it excludes every quest that grants an aether current, it can also exclude main-story quests that grant one.

Uncheck **Include DoH/DoL quests** to hide crafting- and gathering-specific quests, including class unlocks and dedicated class-supply/custom-delivery quests identified by game sheets. Mixed/all-class quests without a trade-specific requirement remain visible. Saved DoH/DoL quests are marked disabled and skipped in manual/automatic advancement; re-enabling restores them. This setting is persistent and independent of the aether-current filter. Quests whose crafting/gathering requirements are only in scripts may not be classified.

Quest Compass checks actual unlocked class/job levels through Dalamud's player and unlock services approximately once per second. Available quests must meet the game-sheet level and job requirements; newly eligible quests appear automatically after a level-up or job unlock. By default the list considers all unlocked jobs, so a quest may still require changing jobs. Enable the saved **Current job only** option to restrict the list and Queue All to the equipped job. The queue retains temporarily level-locked or wrong-job quests and skips them until eligible on the equipped job. Auto-start never switches jobs for you and does not start a quest whose declared job/level requirements are unmet. Scripted quest requirements may not be represented in game sheets.

**Smart Queue (automatically skip blocked quests)** is enabled by default. When WigglyQuest's shipped scripts can be inspected, known incomplete, disabled or manual/duty paths are excluded from Available quests. Missing or unverified scripts can still be queued: the live WigglyQuest registry/lock check decides whether a quest may start. The engine reporting a quest unlocked does not guarantee every step is automated. A failed IPC call waits instead of marking every quest unsupported.

**Only fully scripted WigglyQuest quests** is a separate, stricter optional filter. It hides incomplete, disabled, manual/duty and unverified paths, including when the installed path catalog cannot be read. Queue All and manual/automatic starts respect it. Existing filtered queue entries stay saved and are paused, not discarded. On the first upgrade from v0.8, Smart Queue is enabled and strict support is turned off to resolve the unverified-path blockage. You can re-enable strict support at any time. Script inspection is conservative and cannot certify custom overrides or runtime dependencies.

Quest Compass connects only to the loaded WigglyQuest plugin. Some WigglyQuest builds expose IPC using their historical gate names; these are only used when WigglyQuest is loaded and the separate Questionable plugin is not loaded. There is no standalone Questionable fallback.

Hover a quest name in either list to see gil, estimated base EXP, item and choice rewards, and known unlocks from the installed game data. Some scripted or conditional rewards are not represented in the reward sheets.

Map works without WigglyQuest. With auto-start off, **Start next queued quest** is available when the first unfinished quest is available or accepted and WigglyQuest is connected.

### Auto-start queue

Enable **Auto-start queue** in the Quest Compass window to start the first unfinished checked quest through WigglyQuest. Each start uses the documented WigglyQuest single-quest IPC. When the game confirms completion, the finished entry is removed and saved; once WigglyQuest is idle, the next checked quest starts in the saved order. The status displays the current WigglyQuest quest when its IPC supplies the ID. Queue all shown follows the displayed priority order. The queue keeps running with the Quest Compass window closed. Auto-start defaults to off and must be enabled each session or after changing characters.

Completed quests are removed automatically from both the queue and Skipped quests. Quest-type filters, job/level gates and the optional strict filter pause their corresponding saved quests without deleting them. With Smart Queue enabled, an unavailable quest, a known unsupported path, an explicit WigglyQuest lock/registry rejection, a rejected start, or a stopped unfinished quest is moved to **Skipped quests** with a reason. The next eligible quest starts once WigglyQuest and the game are ready. The scheduler never skips merely because the plugin is disconnected, an IPC check failed, or the game is busy. It waits for WigglyQuest's idle/completion grace period and does not impose an elapsed-time limit on running quests.

Use **Skip current quest** or the **Skip** button on a queue row to skip manually, even with Smart Queue disabled. If Quest Compass can confirm WigglyQuest is running the exact quest it previously started, a manual skip requests WigglyQuest's documented stop command. Otherwise, the queue waits for the engine to become idle; stop WigglyQuest manually if needed. No unrelated WigglyQuest work is interrupted. A skip never abandons the in-game quest.

Open **Skipped quests** to see reasons, restore a quest at its saved position with **Retry**, restore all with **Retry all skipped quests**, or remove one permanently. Skips are saved per character. Queue All does not silently retry skipped quests. Turning Smart Queue off restores the original wait-on-block behavior; it doesn't retry previously skipped entries. Turning Auto-start off stops new requests; it does not cancel a quest already running.


## Build and release

The **Build and publish QuestCompass** workflow compiles `QuestCompass/QuestCompass.csproj` against Dalamud API 15 using .NET 10, checks the SDK-generated plugin ZIP, uploads it to a GitHub release, and updates the repository manifest. It runs on pushes to the plugin source, release workflow or package validation script on main; it can also be run manually from Actions. For future releases, increment the four-part project Version before committing source changes. Existing published versions are not replaced with changed source.

Successful builds publish a versioned release containing `latest.zip`. An empty `pluginmaster.json` intentionally means no installable package has been published yet.

The source project still needs in-game testing. See [project notes](QuestCompass/README.md). The optional WigglyQuest IPC integration is unverified.

[Dalamud custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/)
