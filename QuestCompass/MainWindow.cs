using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace QuestCompass;

public sealed class MainWindow : Window
{
    private readonly QuestScanner scanner;
    private readonly WigglyBridge bridge;
    private readonly QueueConfiguration configuration;
    private readonly QuestRewardTooltip rewards = new();
    private readonly WigglyPathIndex pathIndex = new();
    private List<Entry> entries = new();
    private QuestQueue? activeQueue;
    private QuestSkipList? activeSkips;
    private uint? ownedRequest;
    private DateTime ownedRequestAt;
    private ulong activeCharacter;
    private DateTime nextScan = DateTime.MinValue;
    private string availableSearch = "";
    private string queueSearch = "";
    private bool unlocksOnly;
    private enum QuestView { Available, Queue, Skipped }
    private QuestView view;
    private bool scanSucceeded;
    private string notice = "";
    private DateTime nextQueueRefresh = DateTime.MinValue;
    private QueuedQuest[] queueRows = Array.Empty<QueuedQuest>();
    private bool confirmClear;
    private bool autoStart;
    private readonly AutoQueueAdvance advance = new();
    private DateTime nextMaintenance = DateTime.MinValue;
    private string autoStatus = "";

    private enum QueueState { Available, Accepted, Completed, DisabledAetherCurrent, DisabledCraftingGathering, DisabledBoth, UnsupportedPath, UnverifiedPath, LevelLocked, WrongJob, NotAvailable, Unknown, Missing }
    private sealed record QueuedQuest(uint RowId, string Name, QueueState State, bool HasMap);

    public MainWindow(QuestScanner scanner, WigglyBridge bridge, QueueConfiguration configuration) : base("Quest Compass")
    {
        this.scanner = scanner;
        this.bridge = bridge;
        this.configuration = configuration;
        Size = new Vector2(880, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen() => nextScan = DateTime.MinValue;

    private bool EnsureCharacter()
    {
        if (!Plugin.Client.IsLoggedIn)
        {
            if (activeCharacter != 0 || autoStart)
            {
                SetAutoStart(false);
                activeCharacter = 0;
                activeQueue = null;
                activeSkips = null;
                ownedRequest = null;
                queueRows = Array.Empty<QueuedQuest>();
                nextQueueRefresh = DateTime.MinValue;
                confirmClear = false;
                scanSucceeded = false;
                entries.Clear();
                scanner.ResetJobLevels();
            }
            return false;
        }

        // Player state can be unavailable briefly during a zone change.
        if (!Plugin.Player.IsLoaded || Plugin.Player.ContentId == 0) return false;

        ulong contentId = Plugin.Player.ContentId;
        if (activeCharacter != contentId || activeQueue == null)
        {
            SetAutoStart(false);
            activeCharacter = contentId;
            activeQueue = configuration.ForCharacter(contentId);
            activeSkips = configuration.SkipsForCharacter(contentId);
            ownedRequest = null;
            queueRows = Array.Empty<QueuedQuest>();
            nextQueueRefresh = DateTime.MinValue;
            confirmClear = false;
            nextScan = DateTime.MinValue;
            scanSucceeded = false;
            entries.Clear();
            scanner.ResetJobLevels();
            notice = "";
            PruneCompleted();
        }
        return true;
    }

    private void RefreshScan()
    {
        nextScan = DateTime.UtcNow.AddSeconds(60);
        nextQueueRefresh = DateTime.MinValue;
        try
        {
            entries = scanner.Scan();
            scanSucceeded = true;
        }
        catch (Exception e)
        {
            scanSucceeded = false;
            entries.Clear();
            Plugin.Log.Error(e, "Quest scan failed");
        }
    }

    private void SetAutoStart(bool enabled)
    {
        autoStart = enabled;
        advance.Reset();
        nextMaintenance = DateTime.MinValue;
        if (enabled)
        {
            nextScan = DateTime.MinValue;
            // Preserve an immediately preceding handoff when enabling auto-start.
            // A deliberate retry after an older, idle failure can start afresh.
            if (ownedRequest.HasValue && activeQueue?.Contains(ownedRequest.Value) == true &&
                !IsSkipped(ownedRequest.Value) &&
                (DateTime.UtcNow - ownedRequestAt < TimeSpan.FromSeconds(10) ||
                 (bridge.TryGetRunning(out var running) && running &&
                  bridge.TryGetCurrentQuestId(out var id) && ushort.TryParse(id, out var current) &&
                  current == (ushort)ownedRequest.Value)))
                advance.RecordStart(ownedRequest.Value, true, DateTime.UtcNow);
        }
        autoStatus = enabled ? "Checking queue..." : "";
    }

    private static bool GameReady() =>
        !Plugin.Conditions[ConditionFlag.InCombat] &&
        !Plugin.Conditions[ConditionFlag.BetweenAreas] &&
        !Plugin.Conditions[ConditionFlag.BetweenAreas51] &&
        !Plugin.Conditions[ConditionFlag.OccupiedInEvent] &&
        !Plugin.Conditions[ConditionFlag.OccupiedInCutSceneEvent] &&
        !Plugin.Conditions[ConditionFlag.WatchingCutscene] &&
        !Plugin.Conditions[ConditionFlag.WatchingCutscene78];

    private QuestKind DisabledKinds(uint rowId) => QuestFilter.DisabledKinds(scanner.GetQuestKinds(rowId),
        configuration.IncludeAetherCurrentQuests, configuration.IncludeCraftingGatheringQuests);

    private bool IsQuestEnabled(uint rowId) => DisabledKinds(rowId) == QuestKind.None &&
        QuestPathPolicy.PassesFilter(configuration.OnlyWigglySupportedQuests, pathIndex.Get(rowId));

    private void RefreshPathSupport(bool force = false)
    {
        if (!configuration.OnlyWigglySupportedQuests && !configuration.SmartQueueMode) return;
        pathIndex.Refresh(bridge.TryGetRunning(out _), DateTime.UtcNow, force);
    }

    private bool IsSkipped(uint rowId) => activeSkips?.Contains(rowId) == true;

    private bool CanDisplayQuest(uint rowId) => !IsSkipped(rowId) && IsQuestEnabled(rowId) &&
        (!configuration.SmartQueueMode || pathIndex.Get(rowId) != PathSupport.Unsupported) &&
        scanner.MeetsRequiredLevels(rowId, configuration.CurrentJobOnly);

    // WigglyQuest does not change the player's job on Quest Compass's behalf.
    private bool CanStartOnCurrentJob(uint rowId) => !IsSkipped(rowId) && IsQuestEnabled(rowId) &&
        scanner.MeetsRequiredLevels(rowId, currentOnly: true);

    private static bool IsCompleted(uint rowId) =>
        Plugin.Data.GetExcelSheet<Quest>().TryGetRow(rowId, out var quest) &&
        Plugin.Unlocks.IsQuestCompleted(quest);

    // Refresh both lists from the game's actual completion flags. Do not remove
    // accepted, blocked, unsupported, or missing quests until completion is confirmed.
    private void PruneCompleted()
    {
        if (activeQueue == null || !Plugin.Client.IsLoggedIn || !Plugin.Player.IsLoaded) return;
        bool queueChanged = activeQueue.RemoveWhere(IsCompleted);
        if (activeSkips != null) queueChanged |= activeSkips.Prune(id => !activeQueue.Contains(id) || IsCompleted(id));
        if (ownedRequest.HasValue && IsCompleted(ownedRequest.Value)) ownedRequest = null;
        bool availableChanged = entries.RemoveAll(e => IsCompleted(e.RowId)) > 0;
        if (queueChanged || availableChanged)
        {
            nextScan = DateTime.MinValue;
            nextQueueRefresh = DateTime.MinValue;
        }
        if (queueChanged) SaveQueue();
    }

    private bool SkipQuest(uint id, string reason, bool userRequested = false)
    {
        if (activeQueue == null || activeSkips == null || !activeQueue.Contains(id) ||
            IsCompleted(id) || !activeSkips.Mark(id, reason)) return false;
        bool stopSent = false;
        // Do not interrupt unrelated WigglyQuest work or issue a stop on an
        // automatic rejection. User-requested skips may stop our exact quest.
        if (userRequested && ownedRequest == id)
            stopSent = bridge.TryStopMatchingQuest((ushort)id);
        if (advance.ActiveRequest == id) advance.Reset();
        if (ownedRequest == id) ownedRequest = null;
        SaveQueue();
        if (userRequested) nextMaintenance = DateTime.MinValue;
        autoStatus = $"Skipped {QuestName(id)}: {reason}.";
        if (userRequested)
            notice = stopSent ? $"Skipped {QuestName(id)}; WigglyQuest stop requested."
                : $"Skipped {QuestName(id)}. If WigglyQuest is still running, stop it there to continue.";
        return true;
    }

    private uint? NextUnskipped(QuestQueue queue) =>
        AutoQueueAdvance.FirstUnfinished(queue.Items, IsCompleted, CanStartOnCurrentJob);

    // Maintenance and automatic handoffs run on the framework thread even with
    // the window closed. Cleanup is independent of the auto-start toggle.
    internal void OnFrameworkUpdate(IFramework framework)
    {
        var now = DateTime.UtcNow;
        if (now < nextMaintenance) return;
        nextMaintenance = now.AddSeconds(1);

        try
        {
            if (!EnsureCharacter()) return;
            if (Plugin.Conditions[ConditionFlag.BetweenAreas] ||
                Plugin.Conditions[ConditionFlag.BetweenAreas51]) return;
            // A level-up, newly unlocked job, or equipped-job change invalidates
            // both lists immediately rather than waiting for the periodic full scan.
            if (scanner.RefreshJobLevels())
            {
                nextScan = DateTime.MinValue;
                nextQueueRefresh = DateTime.MinValue;
            }
            PruneCompleted();
            RefreshPathSupport();
            if (!autoStart)
            {
                // Expire old ownership when an acknowledged manual request is idle.
                if (ownedRequest.HasValue && now - ownedRequestAt >= TimeSpan.FromSeconds(10) &&
                    bridge.TryGetRunning(out var manualRunning) && !manualRunning)
                    ownedRequest = null;
                return;
            }
            var queue = activeQueue!;
            var connected = bridge.TryGetRunning(out var running);
            var ready = GameReady();
            var active = advance.ActiveRequest;
            var activeStillQueued = active.HasValue && queue.Contains(active.Value) && !IsSkipped(active.Value);
            var activeCompleted = active.HasValue && IsCompleted(active.Value);
            var next = activeStillQueued && !activeCompleted ? active : NextUnskipped(queue);
            string nextName = next.HasValue ? QuestName(next.Value) : "";
            string activeName = active.HasValue ? QuestName(active.Value) : nextName;

            CandidateReadiness readiness = CandidateReadiness.CheckUnavailable;
            if (next.HasValue && connected && !running && ready &&
                (!activeStillQueued || activeCompleted))
            {
                // Re-scan after real game progress, not for each skipped entry.
                if (now >= nextScan) RefreshScan();
                var row = Describe(next.Value, entries.Any(e => e.RowId == next.Value));
                bool? gameAvailable = row.State switch
                {
                    QueueState.Available or QueueState.Accepted => true,
                    QueueState.Unknown => null,
                    _ => false,
                };
                readiness = SmartQueuePolicy.Check(configuration.SmartQueueMode, pathIndex.Get(next.Value),
                    gameAvailable, () => bridge.CheckStart((ushort)next.Value));
            }

            var decision = advance.Evaluate(now, next, connected, running, ready,
                readiness == CandidateReadiness.Ready, activeStillQueued, activeCompleted);

            // Skip only definitive per-quest blocks and only while the game
            // and WigglyQuest are ready. Communication failures wait and retry.
            if (decision == AutoQueueDecision.Blocked && next.HasValue &&
                SmartQueuePolicy.ShouldSkip(configuration.SmartQueueMode, readiness))
            {
                SkipQuest(next.Value, SmartQueuePolicy.Reason(readiness));
                return;
            }
            if (decision == AutoQueueDecision.RetryRequired && active.HasValue &&
                configuration.SmartQueueMode && connected && !running && ready)
            {
                SkipQuest(active.Value, "WigglyQuest did not start or stopped before completion");
                return;
            }

            autoStatus = decision switch
            {
                AutoQueueDecision.Empty => queue.Count == 0 ? "No unfinished quests in queue."
                    : activeSkips!.Count == queue.Count ? "All remaining quests are skipped. Retry them in Skipped quests."
                    : "No remaining quests match your current job, level and enabled filters.",
                AutoQueueDecision.Disconnected => "Waiting for WigglyQuest to connect.",
                AutoQueueDecision.Busy => "WigglyQuest is busy; next in queue: " + nextName,
                AutoQueueDecision.WaitingForGame => "Waiting for combat, loading or cutscene to finish.",
                AutoQueueDecision.Blocked => $"Waiting: {nextName}. {SmartQueuePolicy.Reason(readiness)}.",
                AutoQueueDecision.WaitingForQuest => $"Waiting for {activeName} to complete.",
                AutoQueueDecision.RetryRequired => $"Paused: {activeName} did not finish or start. Skip it or toggle Auto-start to retry.",
                _ => "Starting next queued quest...",
            };

            if (running && bridge.TryGetCurrentQuestId(out var engineId) && engineId != null)
            {
                string engineName = ushort.TryParse(engineId, out var id)
                    ? QuestName(0x10000u + id)
                    : $"Quest {engineId}";
                autoStatus += $" WigglyQuest: {engineName}.";
            }

            if (decision == AutoQueueDecision.Start && next.HasValue && CanStartOnCurrentJob(next.Value))
            {
                bool? accepted = bridge.RequestStart((ushort)next.Value);
                // An exception does not prove the request was not delivered.
                // Wait for completion or an idle grace period rather than
                // dispatching duplicates or overlapping starts.
                advance.RecordStart(next.Value, accepted != false, now);
                if (accepted == true)
                {
                    ownedRequest = next.Value;
                    ownedRequestAt = now;
                }
                if (accepted == false && configuration.SmartQueueMode)
                {
                    SkipQuest(next.Value, "WigglyQuest rejected the start request");
                    return;
                }
                autoStatus = accepted switch
                {
                    true => $"Handed off {nextName} to WigglyQuest; waiting for completion.",
                    false => $"Paused: could not start {nextName}. Skip it or toggle Auto-start to retry.",
                    null => $"Start response uncertain for {nextName}; waiting for WigglyQuest.",
                };
                nextQueueRefresh = DateTime.MinValue;
            }
        }
        catch (Exception e)
        {
            if (autoStart)
            {
                SetAutoStart(false);
                notice = "Auto-start turned off after an error. Check the Dalamud log.";
            }
            else notice = "Quest list maintenance failed. Check the Dalamud log.";
            nextMaintenance = now.AddSeconds(10);
            Plugin.Log.Error(e, "Quest queue maintenance failed");
        }
    }

    public override void Draw()
    {
        if (!EnsureCharacter())
        {
            ImGui.TextUnformatted("Log in to see your quests.");
            return;
        }
        var queue = activeQueue!;

        if (ImGui.Button("Refresh") || DateTime.UtcNow >= nextScan)
        {
            PruneCompleted();
            RefreshScan();
            RefreshPathSupport(force: true);
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Available quests", view == QuestView.Available)) view = QuestView.Available;
        ImGui.SameLine();
        if (ImGui.RadioButton($"Queue ({queue.Count - activeSkips!.Count})", view == QuestView.Queue)) view = QuestView.Queue;
        ImGui.SameLine();
        if (ImGui.RadioButton($"Skipped quests ({activeSkips.Count})", view == QuestView.Skipped)) view = QuestView.Skipped;
        ImGui.TextDisabled(bridge.Status);
        bool enabled = autoStart;
        if (ImGui.Checkbox("Auto-start queue", ref enabled)) SetAutoStart(enabled);
        ImGui.TextDisabled("Starts each queued quest through WigglyQuest in order. Off stops new starts.");
        if (autoStart) ImGui.TextWrapped(autoStatus);
        bool smart = configuration.SmartQueueMode;
        if (ImGui.Checkbox("Smart Queue (automatically skip blocked quests)", ref smart))
        {
            configuration.SmartQueueMode = smart;
            RefreshPathSupport(force: true);
            nextMaintenance = DateTime.MinValue;
            SaveQueue();
        }
        if (smart)
            ImGui.TextDisabled("Checks WigglyQuest before starting; keeps skipped quests for retry.");

        uint? skipTarget = advance.ActiveRequest.HasValue && queue.Contains(advance.ActiveRequest.Value) && !IsSkipped(advance.ActiveRequest.Value)
            ? advance.ActiveRequest
            : ownedRequest.HasValue && queue.Contains(ownedRequest.Value) && !IsSkipped(ownedRequest.Value)
                ? ownedRequest
                : NextUnskipped(queue) ?? AutoQueueAdvance.FirstUnfinished(queue.Items, IsCompleted, id => !IsSkipped(id));
        if (skipTarget.HasValue)
        {
            if (ImGui.Button("Skip current quest"))
                SkipQuest(skipTarget.Value, "Skipped manually", userRequested: true);
            ImGui.SameLine();
            ImGui.TextWrapped(QuestName(skipTarget.Value));
        }

        bool includeAether = configuration.IncludeAetherCurrentQuests;
        bool includeTrade = configuration.IncludeCraftingGatheringQuests;
        bool filtersChanged = ImGui.Checkbox("Include aether current quests", ref includeAether);
        ImGui.SameLine();
        filtersChanged |= ImGui.Checkbox("Include DoH/DoL quests", ref includeTrade);
        if (filtersChanged)
        {
            configuration.IncludeAetherCurrentQuests = includeAether;
            configuration.IncludeCraftingGatheringQuests = includeTrade;
            nextMaintenance = DateTime.MinValue;
            SaveQueue();
        }
        bool onlySupported = configuration.OnlyWigglySupportedQuests;
        if (ImGui.Checkbox("Only fully scripted WigglyQuest quests", ref onlySupported))
        {
            configuration.OnlyWigglySupportedQuests = onlySupported;
            RefreshPathSupport(force: true);
            nextMaintenance = DateTime.MinValue;
            SaveQueue();
        }
        if (configuration.OnlyWigglySupportedQuests)
            ImGui.TextWrapped(pathIndex.Status + " Strict filter hides unverified paths.");
        else if (configuration.SmartQueueMode && !bridge.Connected)
            ImGui.TextWrapped("Smart Queue is waiting for WigglyQuest.");
        else if (configuration.SmartQueueMode)
            ImGui.TextDisabled("Unverified paths can use WigglyQuest's live compatibility check.");
        bool currentOnly = configuration.CurrentJobOnly;
        if (ImGui.Checkbox("Current job only", ref currentOnly))
        {
            configuration.CurrentJobOnly = currentOnly;
            SaveQueue();
        }
        var currentJob = Plugin.Data.GetExcelSheet<ClassJob>().TryGetRow(Plugin.Player.ClassJob.RowId, out var currentClass)
            ? currentClass.Abbreviation.ExtractText() : "Current job";
        ImGui.TextDisabled($"{currentJob} Lv {Plugin.Player.Level} | Quest levels update automatically.");
        int paused = queue.Items.Count(id => !IsSkipped(id) && !CanStartOnCurrentJob(id));
        if (paused > 0)
            ImGui.TextDisabled($"{paused} saved quests paused by quest filters or current job/level.");
        if (!scanSucceeded) ImGui.TextUnformatted("Quest scan failed. Refresh to retry. Your saved queue is unchanged.");
        if (!string.IsNullOrEmpty(notice)) ImGui.TextUnformatted(notice);

        switch (view)
        {
            case QuestView.Queue: DrawQueue(queue); break;
            case QuestView.Skipped: DrawSkipped(queue); break;
            default: DrawAvailable(queue); break;
        }
    }

    private static void DrawSearchBar(string id, string hint, ref string query)
    {
        ImGui.PushID(id);
        try
        {
            ImGui.SetNextItemWidth(320);
            ImGui.InputTextWithHint("##query", hint, ref query, 128);
            ImGui.SameLine();
            ImGui.BeginDisabled(string.IsNullOrEmpty(query));
            if (ImGui.Button("Clear search")) query = "";
            ImGui.EndDisabled();
        }
        finally { ImGui.PopID(); }
    }

    private void DrawAvailable(QuestQueue queue)
    {
        DrawSearchBar("available-search", "Search available quests...", ref availableSearch);
        ImGui.Checkbox("Only unlocks", ref unlocksOnly);
        var filtered = entries.Where(e => CanDisplayQuest(e.RowId) &&
            (!unlocksOnly || e.Score > 0)).ToList();
        var shown = filtered.Where(e => QuestSearch.Matches(availableSearch, e.Name, e.Why, e.Job)).ToList();
        ImGui.SameLine();
        ImGui.TextDisabled($"Showing {shown.Count} of {filtered.Count} quests");
        if (shown.Count == 0 && !string.IsNullOrWhiteSpace(availableSearch))
            ImGui.TextUnformatted("No available quests match your search.");

        ImGui.BeginDisabled(shown.Count == 0);
        if (ImGui.Button($"Queue all shown ({shown.Count})") &&
            queue.QueueAll(shown.Select(e => e.RowId).Where(id => CanDisplayQuest(id) && !IsCompleted(id))))
            SaveQueue();
        ImGui.EndDisabled();
        ImGui.TextDisabled("Queue all adds the shown quests in priority order; other queued quests stay at the end.");
        ImGui.TextDisabled("Hover over a quest name for rewards. Completed quests are hidden automatically.");

        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                    ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("quests", 5, flags)) return;
        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Queue", ImGuiTableColumnFlags.WidthFixed, 55);
            ImGui.TableSetupColumn("Quest", ImGuiTableColumnFlags.WidthStretch, 2);
            ImGui.TableSetupColumn("Lv / Job", ImGuiTableColumnFlags.WidthFixed, 80);
            ImGui.TableSetupColumn("Why", ImGuiTableColumnFlags.WidthStretch, 2);
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 100);
            ImGui.TableHeadersRow();

            foreach (var e in shown)
            {
                ImGui.PushID(unchecked((int)e.RowId));
                try
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    bool selected = queue.Contains(e.RowId);
                    if (ImGui.Checkbox("##queued", ref selected) && (!selected || (CanDisplayQuest(e.RowId) && !IsCompleted(e.RowId))) &&
                        queue.SetQueued(e.RowId, selected)) SaveQueue();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(e.Name);
                    rewards.DrawIfHovered(e.RowId, e.Name);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{e.Level} {e.Job}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(e.Why);
                    ImGui.TableNextColumn();
                    if (ImGui.SmallButton("Map")) ShowOnMap(e.RowId);
                    if (!autoStart && bridge.Connected)
                    {
                        ImGui.SameLine();
                        ImGui.BeginDisabled(!CanStartOnCurrentJob(e.RowId));
                        if (ImGui.SmallButton("Start")) StartQuest(e.RowId);
                        ImGui.EndDisabled();
                    }
                }
                finally { ImGui.PopID(); }
            }
        }
        finally { ImGui.EndTable(); }
    }

    private void DrawQueue(QuestQueue queue)
    {
        DrawSearchBar("queue-search", "Search queued quests...", ref queueSearch);
        if (queue.Count == 0)
        {
            ImGui.TextUnformatted("Your queue is empty.");
            ImGui.TextDisabled("Select Available quests and check the quests you want to do.");
            return;
        }
        if (queue.Count == activeSkips!.Count)
            ImGui.TextUnformatted("All remaining quests are skipped. Open Skipped quests to retry them.");

        // Use the saved IDs, not the filtered available list. Accepted or temporarily
        // unavailable quests must stay queued, and must remain removable.
        if (DateTime.UtcNow >= nextQueueRefresh)
        {
            // A bulk queue can contain hundreds of entries. Avoid querying game
            // state for every quest on every drawn frame.
            nextQueueRefresh = DateTime.UtcNow.AddSeconds(2);
            var available = entries.Select(e => e.RowId).ToHashSet();
            queueRows = queue.Items.Where(id => !IsSkipped(id)).Select(id => Describe(id, available.Contains(id)))
                .Where(row => row.State != QueueState.Completed).ToArray();
        }
        var rows = queueRows;
        // Keep original positions and choose the next quest from the full queue.
        // Search is only a view filter, not a scheduler or queue-order filter.
        var visibleRows = rows.Select((row, index) => (Row: row, Index: index))
            .Where(item => QuestSearch.Matches(queueSearch, item.Row.Name, StatusText(item.Row.State)))
            .ToArray();
        var next = rows.FirstOrDefault(row => CanStartOnCurrentJob(row.RowId));
        ImGui.TextDisabled($"Showing {visibleRows.Length} of {rows.Length} queued quests");
        if (!string.IsNullOrWhiteSpace(queueSearch))
        {
            ImGui.TextDisabled("Search does not change queue order or auto-start.");
            if (visibleRows.Length == 0) ImGui.TextUnformatted("No queued quests match your search.");
        }

        if (confirmClear)
        {
            ImGui.TextUnformatted($"Remove all {queue.Count} saved quests, including skipped quests?");
            if (ImGui.Button("Confirm clear"))
            {
                if (queue.RemoveWhere(_ => true)) SaveQueue();
                return;
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) confirmClear = false;
        }
        else if (ImGui.Button("Clear queue")) confirmClear = true;
        ImGui.SameLine();

        if (!autoStart && next != null && (next.State is QueueState.Available or QueueState.Accepted) && bridge.Connected)
        {
            if (ImGui.Button("Start next queued quest")) StartQuest(next.RowId);
            ImGui.SameLine();
        }
        ImGui.Spacing();
        ImGui.TextDisabled("Hover a quest name for rewards. Completed quests are removed automatically.");
        if (next != null)
            ImGui.TextUnformatted($"Next: {next.Name} ({StatusText(next.State)})");
        else
            ImGui.TextUnformatted("No queued quests match your current job, level and enabled filters.");

        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                    ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("questqueue", 5, flags)) return;
        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Queue", ImGuiTableColumnFlags.WidthFixed, 55);
            ImGui.TableSetupColumn("Order", ImGuiTableColumnFlags.WidthFixed, 42);
            ImGui.TableSetupColumn("Quest", ImGuiTableColumnFlags.WidthStretch, 2);
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 230);
            ImGui.TableHeadersRow();

            foreach (var item in visibleRows)
            {
                int i = item.Index;
                var row = item.Row;
                ImGui.PushID(unchecked((int)row.RowId));
                try
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    bool selected = true;
                    if (ImGui.Checkbox("##queued", ref selected) && !selected && queue.SetQueued(row.RowId, false)) SaveQueue();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted((i + 1).ToString());
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(row.Name);
                    rewards.DrawIfHovered(row.RowId, row.Name);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(StatusText(row.State));
                    ImGui.TableNextColumn();
                    ImGui.BeginDisabled(i == 0);
                    if (ImGui.SmallButton("Up") && queue.Move(row.RowId, -1, id => !IsSkipped(id))) SaveQueue();
                    ImGui.EndDisabled();
                    ImGui.SameLine();
                    ImGui.BeginDisabled(i == rows.Length - 1);
                    if (ImGui.SmallButton("Down") && queue.Move(row.RowId, 1, id => !IsSkipped(id))) SaveQueue();
                    ImGui.EndDisabled();
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Skip")) SkipQuest(row.RowId, "Skipped manually", userRequested: true);
                    if (row.HasMap)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("Map")) ShowOnMap(row.RowId);
                    }
                    if (!autoStart && (row.State is QueueState.Available or QueueState.Accepted) && bridge.Connected)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("Start")) StartQuest(row.RowId);
                    }
                }
                finally { ImGui.PopID(); }
            }
        }
        finally { ImGui.EndTable(); }
    }

    private void DrawSkipped(QuestQueue queue)
    {
        var skips = activeSkips!;
        if (skips.Count == 0)
        {
            ImGui.TextUnformatted("No skipped quests.");
            return;
        }

        if (ImGui.Button("Retry all skipped quests") && skips.RetryAll())
        {
            SaveQueue();
            nextScan = DateTime.MinValue;
            nextMaintenance = DateTime.MinValue;
            return;
        }
        ImGui.TextWrapped("Retry restores a quest at its saved position. Auto-start will check whether it can be started.");
        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                    ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("skippedquests", 4, flags)) return;
        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Order", ImGuiTableColumnFlags.WidthFixed, 45);
            ImGui.TableSetupColumn("Quest", ImGuiTableColumnFlags.WidthStretch, 2);
            ImGui.TableSetupColumn("Reason", ImGuiTableColumnFlags.WidthStretch, 3);
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 125);
            ImGui.TableHeadersRow();
            var ids = queue.Items.ToArray();
            for (int i = 0; i < ids.Length; ++i)
            {
                uint id = ids[i];
                if (!skips.Contains(id)) continue;
                ImGui.PushID(unchecked((int)id));
                try
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted((i + 1).ToString());
                    ImGui.TableNextColumn();
                    string name = QuestName(id);
                    ImGui.TextUnformatted(name);
                    rewards.DrawIfHovered(id, name);
                    ImGui.TableNextColumn();
                    ImGui.TextWrapped(skips.Reason(id));
                    ImGui.TableNextColumn();
                    if (ImGui.SmallButton("Retry") && skips.Retry(id))
                    {
                        SaveQueue();
                        nextScan = DateTime.MinValue;
                        nextMaintenance = DateTime.MinValue;
                    }
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Remove") && queue.SetQueued(id, false))
                        SaveQueue();
                }
                finally { ImGui.PopID(); }
            }
        }
        finally { ImGui.EndTable(); }
    }

    private static string QuestName(uint rowId)
    {
        if (Plugin.Data.GetExcelSheet<Quest>().TryGetRow(rowId, out var quest))
        {
            string name = quest.Name.ExtractText();
            if (!string.IsNullOrEmpty(name)) return name;
        }
        return $"Quest #{rowId}";
    }

    private unsafe QueuedQuest Describe(uint rowId, bool available)
    {
        if (!Plugin.Data.GetExcelSheet<Quest>().TryGetRow(rowId, out var quest))
            return new QueuedQuest(rowId, $"Quest #{rowId}", QueueState.Missing, false);

        string name = quest.Name.ExtractText();
        if (string.IsNullOrEmpty(name)) name = $"Quest #{rowId}";
        var state = QueueState.Unknown;
        if (Plugin.Unlocks.IsQuestCompleted(quest)) state = QueueState.Completed;
        else if (DisabledKinds(rowId) != QuestKind.None)
        {
            state = DisabledKinds(rowId) switch
            {
                QuestKind.AetherCurrent => QueueState.DisabledAetherCurrent,
                QuestKind.CraftingGathering => QueueState.DisabledCraftingGathering,
                _ => QueueState.DisabledBoth,
            };
        }
        else if (configuration.OnlyWigglySupportedQuests && pathIndex.Get(rowId) != PathSupport.Supported)
            state = pathIndex.Get(rowId) == PathSupport.Unsupported ? QueueState.UnsupportedPath : QueueState.UnverifiedPath;
        else if (!scanner.MeetsRequiredLevels(rowId)) state = QueueState.LevelLocked;
        else if (!scanner.MeetsRequiredLevels(rowId, currentOnly: true)) state = QueueState.WrongJob;
        else
        {
            var manager = QuestManager.Instance();
            if (manager != null && manager->IsQuestAccepted((ushort)rowId)) state = QueueState.Accepted;
            else if (available) state = QueueState.Available;
            else if (scanSucceeded) state = QueueState.NotAvailable;
        }
        return new QueuedQuest(rowId, name, state, quest.IssuerLocation.RowId != 0);
    }

    private static string StatusText(QueueState state) => state switch
    {
        QueueState.Available => "Available",
        QueueState.Accepted => "Accepted",
        QueueState.Completed => "Completed",
        QueueState.DisabledAetherCurrent => "Aether current disabled",
        QueueState.DisabledCraftingGathering => "DoH/DoL disabled",
        QueueState.DisabledBoth => "Disabled by both filters",
        QueueState.UnsupportedPath => "Not fully scripted in WigglyQuest",
        QueueState.UnverifiedPath => "WigglyQuest support unverified",
        QueueState.LevelLocked => "Level/job requirement not met",
        QueueState.WrongJob => "Switch to eligible job",
        QueueState.NotAvailable => "Not available now",
        QueueState.Missing => "Quest not found",
        _ => "Unknown",
    };

    private void SaveQueue()
    {
        nextQueueRefresh = DateTime.MinValue;
        confirmClear = false;
        if (activeQueue != null)
        {
            activeSkips?.Prune(id => !activeQueue.Contains(id));
            if (ownedRequest.HasValue && !activeQueue.Contains(ownedRequest.Value))
                ownedRequest = null;
        }
        try
        {
            Plugin.Pi.SavePluginConfig(configuration);
            notice = "";
        }
        catch (Exception e)
        {
            notice = "Could not save Quest Compass settings to disk. Changes are available for this session.";
            Plugin.Log.Error(e, "Quest queue save failed");
        }
    }

    private void StartQuest(uint rowId)
    {
        if (autoStart || IsCompleted(rowId) || IsSkipped(rowId)) return;
        if (scanner.RefreshJobLevels())
        {
            nextScan = DateTime.MinValue;
            nextQueueRefresh = DateTime.MinValue;
        }
        RefreshPathSupport();
        if (!CanStartOnCurrentJob(rowId)) return;
        if (!bridge.TryGetRunning(out var running) || running || !GameReady())
        {
            notice = "Wait until WigglyQuest is connected and idle, and the game is ready.";
            return;
        }
        if (configuration.SmartQueueMode && pathIndex.Get(rowId) == PathSupport.Unsupported)
        {
            notice = "This known WigglyQuest path has incomplete or manual steps.";
            return;
        }
        if (bridge.CheckStart((ushort)rowId) != true)
        {
            notice = "WigglyQuest could not confirm the quest is ready. You can still use Map.";
            return;
        }
        bool? accepted = bridge.RequestStart((ushort)rowId);
        if (accepted != false)
        {
            if (accepted == true)
            {
                ownedRequest = rowId;
                ownedRequestAt = DateTime.UtcNow;
            }
            notice = accepted == true ? "Start requested from WigglyQuest."
                : "Start response uncertain. Check WigglyQuest before trying again.";
            nextScan = DateTime.MinValue;
        }
        else
        {
            notice = "WigglyQuest rejected the quest start. You can still use Map.";
            Plugin.Log.Warning("WigglyQuest could not start quest {Id}", rowId);
        }
    }

    private static void ShowOnMap(uint rowId)
    {
        try
        {
            if (!Plugin.Data.GetExcelSheet<Quest>().TryGetRow(rowId, out var quest) ||
                quest.IssuerLocation.RowId == 0) return;
            var level = quest.IssuerLocation.Value;
            if (level.Territory.RowId == 0 || level.Map.RowId == 0) return;
            Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(
                level.Territory.RowId, level.Map.RowId, (int)(level.X * 1000), (int)(level.Z * 1000)));
        }
        catch (Exception e) { Plugin.Log.Error(e, "Could not open map for quest {Id}", rowId); }
    }
}
