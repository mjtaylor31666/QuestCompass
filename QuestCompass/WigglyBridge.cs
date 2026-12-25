using System;
using System.Globalization;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace QuestCompass;

/// <summary>Optional WigglyQuest/Questionable IPC; completed quests use the game quest log.</summary>
public sealed class WigglyBridge
{
    private static readonly string[] Prefixes = ["Questionable", "WigglyQuest"];
    private string? prefix;

    public bool Connected => prefix != null;
    public string Status => Connected
        ? $"WigglyQuest/Questionable connected ({prefix}.* IPC)"
        : "WigglyQuest/Questionable not connected. Map and queue still work.";

    public void Probe() => TryGetRunning(out _);

    public bool TryGetRunning(out bool running)
    {
        if (prefix != null && TryRunning(prefix, out running)) return true;
        prefix = null;
        foreach (var candidate in Prefixes)
        {
            if (!TryRunning(candidate, out running)) continue;
            prefix = candidate;
            return true;
        }
        running = false;
        return false;
    }

    private static bool TryRunning(string candidate, out bool running)
    {
        try
        {
            running = Plugin.Pi.GetIpcSubscriber<bool>($"{candidate}.IsRunning").InvokeFunc();
            return true;
        }
        catch
        {
            running = false;
            return false;
        }
    }

    // Optional status IPC: absence does not prevent scheduling.
    public bool TryGetCurrentQuestId(out string? id)
    {
        id = null;
        if (prefix == null) return false;
        try
        {
            id = Plugin.Pi.GetIpcSubscriber<string?>($"{prefix}.GetCurrentQuestId").InvokeFunc();
            return true;
        }
        catch { return false; }
    }

    private bool? Call(string gate, ushort id)
    {
        if (prefix == null) return null;
        try
        {
            return Plugin.Pi.GetIpcSubscriber<string, bool>($"{prefix}.{gate}")
                .InvokeFunc(id.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e)
        {
            if (gate == "StartSingleQuest") Plugin.Log.Debug(e, "IPC {Gate} failed", gate);
            return null;
        }
    }

    public bool IsComplete(ushort id) => QuestManager.IsQuestComplete(id);
    public bool CanStart(ushort id) => Call("IsQuestLocked", id) == false;
    public bool Start(ushort id) => Call("StartSingleQuest", id) == true;
}
