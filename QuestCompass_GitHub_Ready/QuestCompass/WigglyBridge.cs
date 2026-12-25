using System;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace QuestCompass;

/// <summary>
/// Talks to WigglyQuest over Dalamud IPC. The gate names follow the original Questionable
/// plugin, and both prefixes are tried. If neither answers, the game's own quest flags are used.
/// </summary>
public sealed class WigglyBridge
{
    private static readonly string[] Prefixes = ["WigglyQuest", "Questionable"];
    private string? prefix;

    public bool Connected => prefix != null;
    public string Status => Connected
        ? $"Completion data: WigglyQuest ({prefix}.* IPC)"
        : "WigglyQuest not answering. Completion data: game quest log";

    public void Probe()
    {
        prefix = null;
        foreach (var p in Prefixes)
        {
            try
            {
                Plugin.Pi.GetIpcSubscriber<string, bool>($"{p}.IsQuestComplete").InvokeFunc("1");
                prefix = p;
                return;
            }
            catch (Exception e)
            {
                Plugin.Log.Debug(e, "No IPC under prefix {Prefix}", p);
            }
        }
    }

    private bool? Call(string gate, ushort id)
    {
        if (prefix == null) return null;
        try
        {
            return Plugin.Pi.GetIpcSubscriber<string, bool>($"{prefix}.{gate}").InvokeFunc(id.ToString());
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "IPC {Gate} failed", gate);
            return null;
        }
    }

    public bool IsComplete(ushort id) => Call("IsQuestComplete", id) ?? QuestManager.IsQuestComplete(id);
    public bool IsUnobtainable(ushort id) => Call("IsQuestUnobtainable", id) ?? false;
    public bool Start(ushort id) => Call("StartSingleQuest", id) ?? false;
}
