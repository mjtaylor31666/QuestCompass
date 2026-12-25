# Quest Compass

Quest Compass lists available quests, ranks major unlocks first, and opens using `/qcompass`.

## Install in Dalamud

Once a build succeeds and a release is published, add this custom repository URL in `/xlsettings` → Experimental → Custom Plugin Repositories:

```
https://raw.githubusercontent.com/mjtaylor31666/QuestCompass/main/pluginmaster.json
```

Save, open `/xlplugins`, and search for Quest Compass. If the feed is empty, the plugin has not yet been successfully built and published. Do not use the individual source repository page as a Dalamud repository URL.

## Build and release

The **Build and publish QuestCompass** workflow compiles `QuestCompass/QuestCompass.csproj` against Dalamud API 15 using .NET 10, checks the SDK-generated plugin ZIP, uploads it to a GitHub release, and updates the repository manifest. It runs on pushes to the plugin source, release workflow or package validation script on main; it can also be run manually from Actions. For future releases, increment the four-part project Version before committing source changes. Existing published versions are not replaced with changed source.

The first successful build should create a `v0.1.0.0` release with `latest.zip`. An empty `pluginmaster.json` intentionally means no installable package has been published yet.

The source project still needs in-game testing. See [project notes](QuestCompass/README.md). The optional WigglyQuest IPC integration is unverified.

[Dalamud custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/)
