# Quest Compass

Quest Compass lists available quests, ranks major unlocks first, and opens via `/qcompass`.

## Start here: publish your custom Dalamud plugin

This is a source project and publishing setup, **not an already compiled plugin**. GitHub Actions will attempt to compile and package it for you. The plugin's C# source has not been changed or tested in game.

### 1. Put these files in your GitHub repository (Windows)

1. Extract the downloaded ZIP using Windows **Extract All**.
2. Open [your QuestCompass repository](https://github.com/mjtaylor31666/QuestCompass).
3. If you use GitHub Desktop, clone that repository, then choose **Repository > Show in Explorer**.
4. Open the extracted folder. Copy **everything inside** it into the cloned repository folder (including the `.github` and `scripts` folders). Replace matching files. Do not delete unrelated files or the clone's `.git` folder.
5. Back in GitHub Desktop, confirm the new files appear in **Changes**, commit with a message such as `Set up Dalamud publishing`, then click **Push origin**.

If you use the GitHub website instead, upload the extracted files and folders at the repository root using **Add file > Upload files**. Confirm that `.github/workflows/release.yml` exists at that exact path on GitHub (not inside another QuestCompass folder). If drag-and-drop omits that folder, use **Add file > Create new file**, enter `.github/workflows/release.yml` as its name, and copy the entire content from the included file.

Make sure the repository is **public** and that the files are on the `main` branch. A private repository requires authentication, which Dalamud's custom repository loader does not support.

### 2. Build and publish using GitHub

1. Go to the **Actions** tab of your repository.
2. Select **Build and publish QuestCompass**.
3. Click **Run workflow**, select the `main` branch, and click **Run workflow** again.
4. Wait until the workflow finishes. A green check means the build and publishing steps succeeded. A red X means something failed: open the failed step and copy its error messages.
5. Once successful, open **Releases**. The first release should be `v0.1.0.0`, containing `latest.zip`.

GitHub Actions needs permission to publish releases and commit the generated feed. If a permission error occurs, check **Settings > Actions > General > Workflow permissions** and allow read/write permissions if your repository rules permit it.

### 3. Add Quest Compass in FFXIV

Only after the workflow succeeds, open the following URL in a browser. It should show a JSON list with a Quest Compass entry, not an empty list:

```
https://raw.githubusercontent.com/mjtaylor31666/QuestCompass/main/pluginmaster.json
```

Copy that exact URL and paste it into **/xlsettings > Experimental > Custom Plugin Repositories**. Use the add button and save your settings. Open **/xlplugins**, search for **Quest Compass**, and install it.

The regular GitHub repository URL is the source-code address, not a Dalamud plugin feed. No GitHub Pages setup is needed.

## What the included files do

- `pluginmaster.json`: Starts as an empty list so Dalamud never attempts to install a missing ZIP. GitHub Actions populates it after a successful release.
- `QuestCompass/QuestCompass.json`: Plugin metadata, including the source repository URL.
- `.github/workflows/release.yml`: Downloads required Dalamud references, attempts to build the source, validates the package, publishes the release, and updates the feed.
- `scripts/prepare_release.py`: Checks the compiled package and reads its manifest so the download URL, version and API level agree.
- `QuestCompass/`: Original C# project, targeting Dalamud API 15.

## Future updates

Increase the four-part `Version` in `QuestCompass/QuestCompass.csproj` (for example, from `0.1.0.0` to `0.1.1.0`), commit your changes, and run the workflow again. It will create the new version's release and update the feed. The repository URL in Dalamud stays the same. Do not overwrite a previously published version with changed source.

## Troubleshooting

- If the build fails with C# errors, the source requires corrections for the installed Dalamud/Lumina/FFXIVClientStructs version. Open the **Compile and package plugin** step and share the error messages; the workflow will not advertise a package that failed to build.
- If the current Dalamud API changes, the project and the validator's expected API level will need updating together.
- If the workflow completes but the plugin does not show, first check that the public raw JSON feed contains an entry and that the release download works in a logged-out browser.
- If the plugin installs but does not load or crashes in game, check Dalamud's logs. Successful compilation alone does not demonstrate runtime compatibility.

See [Dalamud's custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/) and [plugin project requirements](https://dalamud.dev/plugin-development/project-layout/).

## Original plugin limits

See [the source project's README](QuestCompass/README.md). WigglyQuest IPC names are assumed and have not been verified, so its optional integration may not work. Some quest prerequisites are not checked.
