# Quest Compass

Lists the quests you can pick up now, biggest unlocks first. Open with `/qcompass`.

## Build and load
1. Install XIVLauncher (launch the game with Dalamud once) and the .NET 10 SDK.
2. In this folder run `dotnet build -c Release`.
3. In game: `/xlsettings` > Experimental > Dev Plugin Locations, add the full path to the built
   `QuestCompass.dll` (under `bin`), then enable it in `/xlplugins` under Dev Tools.

## Ranking
Main story, then job unlocks, duty unlocks, aether currents and blue quests.
Scores add up, and long chains of further story/blue quests push a quest higher.

## Limits
- Written for Dalamud API 15. CI builds and tests the source, but in-game behavior still needs testing.
- Only WigglyQuest is supported for automation. Legacy-named IPC is allowed only for a loaded WigglyQuest installation, with the separate Questionable plugin absent.
- The strict support filter verifies shipped path structure when accessible, rejects manual and duty steps, and hides unknown paths. It cannot certify custom overrides or dependent plugins. Live WigglyQuest lock checks still apply.
- Repeatable, seasonal and already-accepted quests are hidden in Available quests. Some gates (mounts, society rank, starting city) are not checked, so an occasional quest may show before you can take it.

See the [repository README](../README.md) for installation, queue and filter usage.
