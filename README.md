# Quest Compass

Quest Compass lists available quests, ranks major unlocks first, and opens using `/qcompass`.

## Install in Dalamud

Once a build succeeds and a release is published, add this custom repository URL in `/xlsettings` → Experimental → Custom Plugin Repositories:

```
https://raw.githubusercontent.com/mjtaylor31666/QuestCompass/main/pluginmaster.json
```

Save, open `/xlplugins`, and search for Quest Compass. If the feed is empty, the plugin has not yet been successfully built and published. Do not use the individual source repository page as a Dalamud repository URL.

## Queue quests

Open `/qcompass`, click a quest's checkbox to add it to your saved queue, and select **Queue (N)** to see quests in the order you chose. **Queue all shown (N)** adds every quest currently displayed, highest priority first, with previously queued quests outside the filter retained at the end. Clear search and turn off Only unlocks to queue all available quests. Use **Up** and **Down** to reorder, and uncheck a quest to remove it. Accepted and temporarily unavailable quests stay queued. Completed quests are automatically hidden from Available quests and removed from the saved queue, even when auto-start is off. **Clear queue** removes everything after confirmation. The list is saved separately for each character in your local Dalamud configuration.

Uncheck **Include aether current quests** to hide all quests identified by the game's AetherCurrent reward sheet. Queue All only adds enabled quests; previously queued aether current quests stay saved with an "Aether current disabled" status and are skipped when choosing the next manual or automatic quest. Re-enable the checkbox to restore them in the saved order. The filter is saved in the local plugin configuration and does not cancel a quest already running through WigglyQuest. Because it excludes every quest that grants an aether current, it can also exclude main-story quests that grant one.

Uncheck **Include DoH/DoL quests** to hide crafting- and gathering-specific quests, including class unlocks and dedicated class-supply/custom-delivery quests identified by game sheets. Mixed/all-class quests without a trade-specific requirement remain visible. Saved DoH/DoL quests are marked disabled and skipped in manual/automatic advancement; re-enabling restores them. This setting is persistent and independent of the aether-current filter. Quests whose crafting/gathering requirements are only in scripts may not be classified.

Quest Compass checks actual unlocked class/job levels through Dalamud's player and unlock services approximately once per second. Available quests must meet the game-sheet level and job requirements; newly eligible quests appear automatically after a level-up or job unlock. By default the list considers all unlocked jobs, so a quest may still require changing jobs. Enable the saved **Current job only** option to restrict the list and Queue All to the equipped job. The queue retains temporarily level-locked or wrong-job quests and skips them until eligible on the equipped job. Auto-start never switches jobs for you and does not start a quest whose declared job/level requirements are unmet. Scripted quest requirements may not be represented in game sheets.

Enable **Only fully scripted WigglyQuest quests** to hide quests without a verified shipped WigglyQuest path, including incomplete, disabled, manual-progress and duty/solo-duty paths. This saved filter applies to Available quests, Queue All, manual starts and automatic quest selection. Existing filtered queue entries remain saved and are skipped until the filter is turned off. If WigglyQuest is disconnected or its path schema cannot be inspected, the filter fails closed and hides unverified quests. Script checks are conservative, not a guarantee of runtime success: custom overrides, combat/navigation dependencies and changed game conditions can still affect execution. WigglyQuest's live lock check remains required before starting.

Quest Compass connects only to the loaded WigglyQuest plugin. Some WigglyQuest builds expose IPC using their historical gate names; these are only used when WigglyQuest is loaded and the separate Questionable plugin is not loaded. There is no standalone Questionable fallback.

Hover a quest name in either list to see gil, estimated base EXP, item and choice rewards, and known unlocks from the installed game data. Some scripted or conditional rewards are not represented in the reward sheets.

Map works without WigglyQuest. With auto-start off, **Start next queued quest** is available when the first unfinished quest is available or accepted and WigglyQuest is connected.

### Auto-start queue

Enable **Auto-start queue** in the Quest Compass window to start the first unfinished checked quest through WigglyQuest. Each start uses the documented WigglyQuest single-quest IPC. When the game confirms completion, the finished entry is removed and saved; once WigglyQuest is idle, the next checked quest starts in the saved order. The status displays the current WigglyQuest quest when its IPC supplies the ID. Queue all shown follows the displayed priority order. The queue keeps running with the Quest Compass window closed. Auto-start defaults to off and must be enabled each session or after changing characters.

Completed quests are removed automatically and disabled aether-current or DoH/DoL quests, quests excluded by the strict WigglyQuest filter, and quests that do not meet the equipped job/level requirements are skipped, but the first enabled, level-eligible unfinished quest is not bypassed if it is unavailable, unsupported or locked. The scheduler waits for combat, loading and cutscenes to end and does not interrupt existing WigglyQuest activity. If a requested quest stops unfinished or fails to start, it pauses rather than repeatedly restarting it. Turn auto-start off and on to retry, or uncheck the blocked quest. Turning the option off stops new requests; it does not cancel a quest already running in WigglyQuest.

## Build and release

The **Build and publish QuestCompass** workflow compiles `QuestCompass/QuestCompass.csproj` against Dalamud API 15 using .NET 10, checks the SDK-generated plugin ZIP, uploads it to a GitHub release, and updates the repository manifest. It runs on pushes to the plugin source, release workflow or package validation script on main; it can also be run manually from Actions. For future releases, increment the four-part project Version before committing source changes. Existing published versions are not replaced with changed source.

Successful builds publish a versioned release containing `latest.zip`. An empty `pluginmaster.json` intentionally means no installable package has been published yet.

The source project still needs in-game testing. See [project notes](QuestCompass/README.md). The optional WigglyQuest IPC integration is unverified.

[Dalamud custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/)
