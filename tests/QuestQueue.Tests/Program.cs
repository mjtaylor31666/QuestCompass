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
