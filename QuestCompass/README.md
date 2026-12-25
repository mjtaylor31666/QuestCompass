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
- Written for Dalamud API 15. It has not been compiled or run in game.
- WigglyQuest IPC names are assumed from Questionable. The line above the table shows whether they answered.
- Repeatable, seasonal and already-accepted quests are hidden. Some gates (mounts, society rank,
  starting city) are not checked, so an occasional quest may show before you can take it.
