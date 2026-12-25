# Quest Compass

Quest Compass lists available quests, ranks major unlocks first, and opens using `/qcompass`.

## Install in Dalamud

Once a build succeeds and a release is published, add this custom repository URL in `/xlsettings` → Experimental → Custom Plugin Repositories:

```
https://raw.githubusercontent.com/mjtaylor31666/QuestCompass/main/pluginmaster.json
```

Save, open `/xlplugins`, and search for Quest Compass. If the feed is empty, the plugin has not yet been successfully built and published. Do not use the individual source repository page as a Dalamud repository URL.

## Queue quests

Open `/qcompass`, click a quest's checkbox to add it to your saved queue, and select **Queue (N)** to see quests in the order you chose. **Queue all shown (N)** adds every quest currently displayed, highest priority first, with previously queued quests outside the filter retained at the end. Clear search and turn off Only unlocks to queue all available quests. Use **Up** and **Down** to reorder, and uncheck a quest to remove it. Completed and accepted quests stay visible even when they disappear from the available list. **Remove completed** clears completed quests; **Clear queue** removes everything after confirmation. The list is saved separately for each character in your local Dalamud configuration.

Map works without WigglyQuest. **Start next queued quest** is shown only when the first unfinished quest is currently available and the optional WigglyQuest/Questionable IPC is connected. Starting is always a manual click; the plugin does not automatically complete quests or advance the queue.

## Build and release

The **Build and publish QuestCompass** workflow compiles `QuestCompass/QuestCompass.csproj` against Dalamud API 15 using .NET 10, checks the SDK-generated plugin ZIP, uploads it to a GitHub release, and updates the repository manifest. It runs on pushes to the plugin source, release workflow or package validation script on main; it can also be run manually from Actions. For future releases, increment the four-part project Version before committing source changes. Existing published versions are not replaced with changed source.

Successful builds publish a versioned release containing `latest.zip`. An empty `pluginmaster.json` intentionally means no installable package has been published yet.

The source project still needs in-game testing. See [project notes](QuestCompass/README.md). The optional WigglyQuest IPC integration is unverified.

[Dalamud custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/)
