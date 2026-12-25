using QuestCompass;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static void Order(QuestQueue queue, params uint[] expected)
    => Check(queue.Items.SequenceEqual(expected), $"Expected {string.Join(",", expected)}; got {string.Join(",", queue.Items)}");

var saved = new List<uint> { 100, 0, 200, 100 };
var queue = new QuestQueue(saved);
Order(queue, 100, 200);
Check(queue.SetQueued(300, true), "New checkbox should add a quest");
Check(!queue.SetQueued(300, true), "Repeated checkbox must not duplicate");
Check(!queue.SetQueued(0, true), "Zero row ID is invalid");
Order(queue, 100, 200, 300);
Check(!queue.Move(100, -1), "Cannot move first above start");
Check(!queue.Move(300, 1), "Cannot move last below end");
Check(!queue.Move(999, 1), "Cannot move missing quest");
Check(queue.Move(300, -1), "Move up");
Order(queue, 100, 300, 200);
Check(queue.Move(100, 1), "Move down");
Order(queue, 300, 100, 200);
Check(queue.SetQueued(100, false), "Uncheck removes quest");
Check(!queue.SetQueued(100, false), "Uncheck missing is no-op");
Order(queue, 300, 200);
Check(queue.RemoveWhere(id => id == 300), "Remove completed");
Check(!queue.RemoveWhere(id => id == 999), "No completed entries is no-op");
Order(queue, 200);
Check(saved.SequenceEqual(new uint[] { 200 }), "Changes must write through to saved list");
var reloaded = new QuestQueue(saved);
Order(reloaded, 200);
var anotherCharacter = new QuestQueue(new List<uint>());
anotherCharacter.SetQueued(900, true);
Order(anotherCharacter, 900);
Order(reloaded, 200);
// Bulk queue must match the displayed priority order even if some quests were
// queued manually in a different order. Entries outside the filter stay at the end.
var bulk = new QuestQueue(new List<uint> { 30, 99, 10 });
Check(bulk.QueueAll(new uint[] { 10, 20, 30, 20, 0 }), "Bulk queue updates selection and order");
Order(bulk, 10, 20, 30, 99);
Check(!bulk.QueueAll(new uint[] { 10, 20, 30 }), "Identical bulk queue is a no-op");
Order(bulk, 10, 20, 30, 99);
Check(!bulk.QueueAll(Array.Empty<uint>()), "An empty filter must not alter queue");
Check(!bulk.QueueAll(new uint[] { 0 }), "Invalid-only filter must not alter queue");
Order(bulk, 10, 20, 30, 99);
Check(bulk.QueueAll(new uint[] { 30, 20 }), "Filtered bulk queue puts shown entries first");
Order(bulk, 30, 20, 10, 99);
Check(bulk.Contains(30) && !bulk.Contains(0), "Bulk selection updates checkbox membership");
Check(bulk.RemoveWhere(id => id == 20), "Remove completed updates bulk membership");
Check(!bulk.Contains(20), "Removed quest must be unchecked");
Check(bulk.SetQueued(20, true), "A removed quest can be queued again");
Order(bulk, 30, 10, 99, 20);
Check(bulk.RemoveWhere(_ => true), "Clear all");
Order(bulk);
Check(!bulk.Contains(30) && !bulk.Contains(20), "Clear all resets membership");
Console.WriteLine("Quest queue checks passed.");

var auto = new AutoQueueAdvance();
var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
var ordered = new uint[] { 30, 10, 20 };
Check(AutoQueueAdvance.FirstUnfinished(ordered, _ => false) == 30, "Use saved order, not numeric ID");
Check(AutoQueueAdvance.FirstUnfinished(ordered, id => id == 30) == 10, "Skip completed quests only");
Check(AutoQueueAdvance.FirstUnfinished(ordered, _ => true) == null, "All completed means no next quest");
AutoQueueDecision Decide(uint? id = 30, bool connected = true, bool running = false,
    bool ready = true, bool eligible = true, bool queued = true, bool done = false, int seconds = 0)
    => auto.Evaluate(now.AddSeconds(seconds), id, connected, running, ready, eligible, queued, done);
Check(Decide(id: null) == AutoQueueDecision.Empty, "An empty or completed queue never starts");
Check(Decide(connected: false) == AutoQueueDecision.Disconnected, "Missing WigglyQuest cannot start");
Check(Decide(running: true) == AutoQueueDecision.Busy, "Do not interrupt existing WigglyQuest work");
Check(Decide(ready: false) == AutoQueueDecision.WaitingForGame, "Wait for the game");
Check(Decide(eligible: false) == AutoQueueDecision.Blocked, "Do not bypass the first unfinished quest");
Check(Decide() == AutoQueueDecision.Start, "Start first eligible unfinished quest");
auto.RecordStart(30, true, now);
Check(Decide(seconds: 1) == AutoQueueDecision.WaitingForQuest, "Acknowledgement is not completion; no duplicate");
Check(Decide(running: true, seconds: 12) == AutoQueueDecision.WaitingForQuest, "Wait while running");
Check(Decide(ready: false, seconds: 20) == AutoQueueDecision.WaitingForQuest, "Loading does not count as a stopped quest");
Check(Decide(seconds: 25) == AutoQueueDecision.WaitingForQuest, "Allow quest completion grace");
Check(Decide(seconds: 36) == AutoQueueDecision.RetryRequired, "Stopped unfinished quest pauses instead of restarting");
Check(Decide(seconds: 99) == AutoQueueDecision.RetryRequired, "Do not repeatedly retry");
Check(Decide(id: 10, done: true, running: true) == AutoQueueDecision.Busy, "Completion does not interrupt engine");
Check(Decide(id: 10) == AutoQueueDecision.Start, "Advance only after actual completion and idle engine");
auto.RecordStart(10, false, now);
Check(Decide(id: 10) == AutoQueueDecision.RetryRequired, "Failed start pauses");
Check(Decide(id: 20, queued: false, running: true) == AutoQueueDecision.Busy, "Unchecked pending quest does not interrupt running work");
Check(Decide(id: 20) == AutoQueueDecision.Start, "Continue in order after removing blocked quest");
auto.RecordStart(20, false, now);
auto.Reset();
Check(Decide(id: 20) == AutoQueueDecision.Start, "Toggling resets explicit retry state");
Console.WriteLine("Automatic quest queue checks passed.");

 // Simulate many sequential handoffs, with a separately completed future quest.
var realSaved = new List<uint> { 300, 100, 400, 200 };
var continuous = new QuestQueue(realSaved);
var finished = new HashSet<uint> { 400 };
var scheduler = new AutoQueueAdvance();
Check(continuous.RemoveWhere(finished.Contains), "Remove already completed quests before scheduling");
Order(continuous, 300, 100, 200);
foreach (uint expected in new uint[] { 300, 100, 200 })
{
    var candidate = AutoQueueAdvance.FirstUnfinished(continuous.Items, finished.Contains);
    Check(candidate == expected, "Preserve queue order after pruning");
    Check(scheduler.Evaluate(now, candidate, true, false, true, true, false, false)
        == AutoQueueDecision.Start, "Request next ID");
    scheduler.RecordStart(expected, true, now);
    Check(scheduler.Evaluate(now.AddSeconds(1), candidate, true, true, true, false, true, false)
        == AutoQueueDecision.WaitingForQuest, "Wait for WigglyQuest; never start a duplicate");
    finished.Add(expected);
    Check(continuous.RemoveWhere(finished.Contains), "Automatically prune newly completed quest");
    var after = AutoQueueAdvance.FirstUnfinished(continuous.Items, finished.Contains);
    var wait = scheduler.Evaluate(now.AddSeconds(2), after, true, true, true, true, false, true);
    Check(wait == (after.HasValue ? AutoQueueDecision.Busy : AutoQueueDecision.Empty),
        "Do not interrupt the engine during completion cleanup");
}
Check(realSaved.Count == 0 && continuous.Count == 0, "Persist completed-quest cleanup");
Check(scheduler.Evaluate(now, null, true, false, true, true, false, true)
    == AutoQueueDecision.Empty, "Stop issuing starts when the queue is exhausted");
Console.WriteLine("Continuous handoff and completed-quest cleanup checks passed.");

var filterQueue = new QuestQueue(new List<uint> { 501, 10, 502, 20 });
var aetherIds = new HashSet<uint> { 501, 502 };
var includeAether = false;
bool Included(uint id) => includeAether || !aetherIds.Contains(id);
Check(AutoQueueAdvance.FirstUnfinished(filterQueue.Items, _ => false, Included) == 10,
    "Disabled aether-current quest at the head cannot stall the next enabled quest");
Check(AutoQueueAdvance.FirstUnfinished(filterQueue.Items, id => id == 10, Included) == 20,
    "Skip disabled aether-current quests between enabled quests");
Check(AutoQueueAdvance.FirstUnfinished(filterQueue.Items, id => id is 10 or 20, Included) == null,
    "No automatic start if only disabled aether-current quests remain");
Order(filterQueue, 501, 10, 502, 20);
includeAether = true;
Check(AutoQueueAdvance.FirstUnfinished(filterQueue.Items, _ => false, Included) == 501,
    "Re-enabling restores original queue order");
var filterAdvance = new AutoQueueAdvance();
filterAdvance.RecordStart(501, true, now);
includeAether = false;
Check(filterAdvance.Evaluate(now, 10, true, true, true, true, Included(501), false)
    == AutoQueueDecision.Busy, "Disabling an already-running aether quest must not interrupt WigglyQuest");
Check(filterAdvance.Evaluate(now, 10, true, false, true, true, Included(501), false)
    == AutoQueueDecision.Start, "After engine stops, advance to the next enabled quest");
Console.WriteLine("Aether-current filtering checks passed.");

Check(QuestFilter.IsTradeOnlyCategory(true, false), "Crafting/gathering-only job category");
Check(!QuestFilter.IsTradeOnlyCategory(true, true), "Mixed or all-class category remains available");
Check(!QuestFilter.IsTradeOnlyCategory(false, true), "Combat-only category is not DoH/DoL");
Check(!QuestFilter.IsTradeOnlyCategory(false, false), "Empty category is not DoH/DoL");
var categoryQueue = new QuestQueue(new List<uint> { 1, 2, 3, 4 });
var kindsById = new Dictionary<uint, QuestKind>
{
    [1] = QuestKind.CraftingGathering,
    [2] = QuestKind.AetherCurrent,
    [3] = QuestKind.CraftingGathering | QuestKind.AetherCurrent,
    [4] = QuestKind.None,
};
bool showTrade = false, showAether = true;
bool Enabled(uint id) => QuestFilter.DisabledKinds(kindsById[id], showAether, showTrade) == QuestKind.None;
Check(AutoQueueAdvance.FirstUnfinished(categoryQueue.Items, _ => false, Enabled) == 2,
    "DoH/DoL off skips only crafting/gathering quests");
showAether = false;
Check(AutoQueueAdvance.FirstUnfinished(categoryQueue.Items, _ => false, Enabled) == 4,
    "Both filters off skip every excluded type");
Check(QuestFilter.DisabledKinds(kindsById[3], false, false) ==
    (QuestKind.AetherCurrent | QuestKind.CraftingGathering), "Overlapping quest reports both filters");
showTrade = true;
Check(AutoQueueAdvance.FirstUnfinished(categoryQueue.Items, _ => false, Enabled) == 1,
    "Turning on DoH/DoL restores quests independently of aether setting");
showAether = true;
Check(QuestFilter.DisabledKinds(kindsById[3], true, true) == QuestKind.None,
    "Both filters on restores all quest types");
Order(categoryQueue, 1, 2, 3, 4);
Console.WriteLine("DoH/DoL and independent filter checks passed.");

var levels = new JobLevel[]
{
    new(1, "PLD", 59, true),
    new(2, "BTN", 100, true),
    new(3, "WAR", 100, false), // Shared EXP is not evidence the job is unlocked.
};
var battle = new QuestLevelRequirement(new JobRequirement(60, new HashSet<uint> {1, 3}), null);
Check(battle.BestEligible(levels) == null, "Ignore higher level in a different category and locked jobs");
var beforeLevelUp = new JobLevelSnapshot(1, levels.ToArray());
levels[0] = levels[0] with { Level = 60 };
Check(battle.BestEligible(levels)?.JobId == 1, "Reveal at the exact required level");
Check(!beforeLevelUp.SameAs(new JobLevelSnapshot(1, levels)), "Detect level-up and refresh");
Check(battle.BestEligible(levels, 2) == null, "Current job only excludes other eligible jobs");
Check(battle.BestEligible(levels, 1)?.JobId == 1, "Correct equipped job can start");
var crafting = new QuestLevelRequirement(new JobRequirement(80, new HashSet<uint> {2}), null);
Check(crafting.BestEligible(levels)?.JobId == 2, "All-job view shows unlocked alternate job");
Check(crafting.BestEligible(levels, 1) == null, "Do not start gathering quest on combat job");
var extra = new QuestLevelRequirement(new JobRequirement(60, new HashSet<uint> {1}),
    new JobRequirement(100, new HashSet<uint> {2}));
Check(extra.BestEligible(levels)?.JobId == 1, "Satisfy a separate secondary level requirement");
Check(extra.BestEligible(levels, 1) == null, "Single-job start must meet both declared requirements");
var missingSecondary = new QuestLevelRequirement(new JobRequirement(60, new HashSet<uint> {1}),
    new JobRequirement(101, new HashSet<uint> {2}));
Check(missingSecondary.BestEligible(levels) == null, "Do not reveal a quest with an unmet secondary level");
var specific = new QuestLevelRequirement(new JobRequirement(1, null, RequiredJob: 3), null);
Check(specific.BestEligible(levels) == null, "Explicit required job must be unlocked");
var priorUnlock = new JobLevelSnapshot(1, levels.ToArray());
levels[2] = levels[2] with { Unlocked = true };
Check(!priorUnlock.SameAs(new JobLevelSnapshot(1, levels)), "Detect job unlock even if level did not change");
Check(specific.BestEligible(levels)?.JobId == 3, "Reveal after job unlock");
var afterUnlock = new JobLevelSnapshot(1, levels.ToArray());
Check(!afterUnlock.SameAs(new JobLevelSnapshot(2, levels)), "Detect equipped job changes");
Check(afterUnlock.SameAs(new JobLevelSnapshot(1, levels.ToArray())), "No rescan when roster unchanged");
var levelQueue = new QuestQueue(new List<uint> { 1001, 1002 });
var reqs = new Dictionary<uint, QuestLevelRequirement> { [1001] = crafting, [1002] = battle };
Check(AutoQueueAdvance.FirstUnfinished(levelQueue.Items, _ => false,
    id => reqs[id].BestEligible(levels, 1).HasValue) == 1002,
    "Queue skips wrong-job quest without deleting it");
Check(AutoQueueAdvance.FirstUnfinished(levelQueue.Items, _ => false,
    id => reqs[id].BestEligible(levels, 2).HasValue) == 1001,
    "Queue restores eligible quest when changing jobs");
Order(levelQueue, 1001, 1002);
Console.WriteLine("Live quest level and job eligibility checks passed.");

QuestPathSequence Seq(int number, params string[] actions) =>
    new(number, actions.Select(a => new QuestPathStep(a)).ToArray());
var accept = Seq(0, "WalkTo", "AcceptQuest");
var finish = Seq(255, "CompleteQuest");
Check(QuestPathPolicy.Classify(false, new[] {accept, Seq(1, "Interact"), finish}, false) == PathSupport.Supported,
    "A complete automated quest path is supported");
Check(QuestPathPolicy.Classify(false, new[] {accept}, true) == PathSupport.Supported, "Instant quest accepts once");
Check(QuestPathPolicy.Classify(false, new[] {accept}, false) == PathSupport.Unsupported, "Missing turn-in");
Check(QuestPathPolicy.Classify(false, new[] {accept, Seq(2, "Interact"), finish}, false) == PathSupport.Unsupported, "Missing sequence");
Check(QuestPathPolicy.Classify(true, new[] {accept, finish}, false) == PathSupport.Unsupported, "Disabled path");
foreach (var manual in new[] {"Instruction", "WaitForManualProgress", "Duty", "SinglePlayerDuty"})
    Check(QuestPathPolicy.Classify(false, new[] {accept, Seq(1, manual), finish}, false) == PathSupport.Unsupported,
        $"Exclude unverified/manual step {manual}");
Check(QuestPathPolicy.Classify(false, new[] {accept, new QuestPathSequence(1, new[] {new QuestPathStep("WalkTo", true)}), finish}, false)
    == PathSupport.Unsupported, "Disabled step");
Check(QuestPathPolicy.Classify(false, new[] {accept, Seq(1, "FutureInteraction"), finish}, false) == PathSupport.Unknown,
    "Unknown interaction is not presumed fully scripted");
var scriptQueue = new QuestQueue(new List<uint> { 1, 2, 3 });
var scriptStatus = new Dictionary<uint, PathSupport> { [1] = PathSupport.Unsupported, [2] = PathSupport.Unknown, [3] = PathSupport.Supported };
Check(AutoQueueAdvance.FirstUnfinished(scriptQueue.Items, _ => false,
    id => QuestPathPolicy.PassesFilter(true, scriptStatus[id])) == 3, "Strict filter skips missing/unsupported paths");
Check(AutoQueueAdvance.FirstUnfinished(scriptQueue.Items, _ => false,
    id => QuestPathPolicy.PassesFilter(false, scriptStatus[id])) == 1, "Filter off restores saved order");
Order(scriptQueue, 1, 2, 3);
Console.WriteLine("WigglyQuest strict support and queue preservation checks passed.");


// Smart mode uses live compatibility evidence for unverified paths. A failed
// IPC request is never equivalent to a definitive unsupported/locked response.
int checks = 0;
Check(SmartQueuePolicy.Check(true, PathSupport.Unknown, true, () => { checks++; return true; })
    == CandidateReadiness.Ready, "Unverified path may start when WigglyQuest allows it");
Check(checks == 1, "Use exactly one live check");
Check(SmartQueuePolicy.Check(true, PathSupport.Unsupported, true, () => throw new Exception("Do not call IPC"))
    == CandidateReadiness.UnsupportedPath, "Known unsupported path is blocked");
Check(SmartQueuePolicy.Check(false, PathSupport.Unsupported, true, () => true)
    == CandidateReadiness.Ready, "Smart mode off permits normal live start");
Check(SmartQueuePolicy.Check(true, PathSupport.Unknown, false, () => throw new Exception("Not available"))
    == CandidateReadiness.NotAvailable, "Unavailable quest skips with a reason");
Check(SmartQueuePolicy.Check(true, PathSupport.Unknown, null, () => throw new Exception("Scan failed"))
    == CandidateReadiness.CheckUnavailable, "Failed scan does not mark quests unsupported");
Check(SmartQueuePolicy.Check(true, PathSupport.Unknown, true, () => false)
    == CandidateReadiness.WigglyRejected, "Definitive WigglyQuest lock or missing registry entry");
Check(SmartQueuePolicy.Check(true, PathSupport.Unknown, true, () => null)
    == CandidateReadiness.CheckUnavailable, "IPC unavailable is not a rejection");
foreach (var reason in new[] {CandidateReadiness.UnsupportedPath, CandidateReadiness.NotAvailable, CandidateReadiness.WigglyRejected})
{
    Check(SmartQueuePolicy.ShouldSkip(true, reason), "Smart mode skips definitive per-quest blocks");
    Check(!SmartQueuePolicy.ShouldSkip(false, reason), "Smart mode off waits");
}
Check(!SmartQueuePolicy.ShouldSkip(true, CandidateReadiness.CheckUnavailable), "Do not skip on IPC/scan failure");

var smartQueue = new QuestQueue(new List<uint> { 100, 200, 300, 400 });
var storedSkips = new Dictionary<uint, string>();
var skipList = new QuestSkipList(storedSkips);
uint? NextSmart() => AutoQueueAdvance.FirstUnfinished(smartQueue.Items, _ => false, id => !skipList.Contains(id));
Check(NextSmart() == 100, "Start at the first saved priority");
Check(skipList.Mark(100, "Locked or not registered") && !skipList.Mark(100, "Other"),
    "Mark once, preserve the skip reason");
Check(skipList.Reason(100) == "Locked or not registered", "Skipped quest stores its reason");
Check(NextSmart() == 200, "Blocked first quest no longer stalls queue");
Check(skipList.Mark(300, "Skipped manually"), "Manual skip");
Check(new QuestSkipList(storedSkips).Count == 2, "Skip markers survive reloading saved config");
Order(smartQueue, 100, 200, 300, 400);
Check(smartQueue.Move(400, -1, id => !skipList.Contains(id)), "Move active rows over hidden skipped entries");
Order(smartQueue, 100, 400, 300, 200);
Check(skipList.Retry(100) && NextSmart() == 100, "Retry restores position instead of appending");
Check(smartQueue.RemoveWhere(id => id == 300) && skipList.Prune(id => !smartQueue.Contains(id)),
    "Completed skipped quest removed from both lists");
Check(!skipList.Contains(300), "Completion clears skip marker");
Check(skipList.Mark(400, "Failed start") && skipList.RetryAll() && skipList.Count == 0, "Retry all");
Order(smartQueue, 100, 400, 200);

var smartAdvance = new AutoQueueAdvance();
smartAdvance.RecordStart(100, false, now);
Check(smartAdvance.Evaluate(now, 100, true, true, true, false, true, false) == AutoQueueDecision.WaitingForQuest,
    "Do not skip an uncertain/failed request while engine is busy");
Check(smartAdvance.Evaluate(now, 100, true, false, false, false, true, false) == AutoQueueDecision.WaitingForQuest,
    "Do not skip while game is busy");
Check(smartAdvance.Evaluate(now, 100, true, false, true, false, true, false) == AutoQueueDecision.RetryRequired,
    "Idle failed start can be skipped");
skipList.Mark(100, "Failed start");
Check(smartAdvance.Evaluate(now, NextSmart(), true, true, true, true, false, false) == AutoQueueDecision.Busy,
    "Skipping an active quest cannot start another until WigglyQuest is idle");
Check(smartAdvance.Evaluate(now, NextSmart(), true, false, true, true, false, false) == AutoQueueDecision.Start,
    "Once idle, immediately advance to the next saved eligible quest");
Console.WriteLine("Smart Queue live compatibility, skips, retry, and safe handoff checks passed.");


Check(QuestSearch.Matches("", "First quest"), "Empty search shows all quests");
Check(QuestSearch.Matches("  ", "First quest"), "Whitespace search shows all quests");
Check(QuestSearch.Matches("  fIrSt ", "First quest"), "Search ignores case and surrounding spaces");
Check(QuestSearch.Matches("aether", "First quest", "Aether current"), "Available search finds unlock reasons");
Check(QuestSearch.Matches("btn", "First quest", "Class unlock", "BTN"), "Available search finds jobs");
Check(QuestSearch.Matches("accepted", "First quest", "Accepted"), "Queue search finds status");
Check(!QuestSearch.Matches("missing", "First quest", "Accepted"), "Non-matching search hides quest");
var searchQueue = new QuestQueue(new List<uint> { 101, 102, 103 });
var searchNames = new Dictionary<uint, string> { [101] = "First quest", [102] = "Second quest", [103] = "Third quest" };
var searched = searchQueue.Items.Select((id, index) => (Id: id, Position: index + 1))
    .Where(item => QuestSearch.Matches("second", searchNames[item.Id])).ToArray();
Check(searched.Length == 1 && searched[0].Position == 2, "Search preserves original displayed position");
Order(searchQueue, 101, 102, 103);
Check(AutoQueueAdvance.FirstUnfinished(searchQueue.Items, _ => false) == 101,
    "Search does not change the next scheduled quest");
Console.WriteLine("Quest search and unchanged queue-order checks passed.");
