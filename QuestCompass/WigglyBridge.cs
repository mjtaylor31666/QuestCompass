using System;
using System.Globalization;
using System.Linq;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace QuestCompass;

/// <summary>WigglyQuest only; never select the separately installed Questionable plugin.</summary>
public sealed class WigglyBridge
{
    private const string NativePrefix = "WigglyQuest";
    // WigglyQuest's public source still exports IPC with this historical name.
    // It is permitted only when the actual WigglyQuest plugin is loaded and
    // the separately installed Questionable plugin is NOT loaded.
    private const string LegacyPrefix = "Questionable";
    private string? prefix;

    internal static bool IsWiggly(IExposedPlugin? plugin) => plugin is { IsLoaded: true } &&
        (string.Equals(plugin.InternalName, "WigglyQuest", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(plugin.Name, "WigglyQuest", StringComparison.OrdinalIgnoreCase));

    public bool Connected => prefix != null;
    public string Status => Connected
        ? "WigglyQuest connected."
        : "WigglyQuest not connected. Map and queue still work.";

    public void Probe() => TryGetRunning(out _);

    public bool TryGetRunning(out bool running)
    {
        prefix = null;
        running = false;
        try
        {
            var loaded = Plugin.Pi.InstalledPlugins.Where(p => p.IsLoaded).ToArray();
            if (!loaded.Any(IsWiggly)) return false;

            if (TryRunning(NativePrefix, out running))
            {
                prefix = NativePrefix;
                return true;
            }

            // Do not call legacy gates if another loaded plugin may own them.
            if (loaded.Any(p => !IsWiggly(p) &&
                (string.Equals(p.InternalName, LegacyPrefix, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p.Name, LegacyPrefix, StringComparison.OrdinalIgnoreCase))))
                return false;
            if (TryRunning(LegacyPrefix, out running))
            {
                prefix = LegacyPrefix;
                return true;
            }
        }
        catch (Exception e) { Plugin.Log.Debug(e, "WigglyQuest connection check failed"); }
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
    // null means communication failed, not that a quest is unsupported.
    public bool? CheckStart(ushort id) => Call("IsQuestLocked", id) switch
    {
        false => true,
        true => false,
        null => null,
    };
    public bool CanStart(ushort id) => CheckStart(id) == true;
    public bool? RequestStart(ushort id) => Call("StartSingleQuest", id);

    // WigglyQuest documents /qst stop. Only dispatch it on a user skip of
    // a quest we started, with the provider reporting the same active ID,
    // and no separate plugin that could own the historical command.
    public bool TryStopMatchingQuest(ushort id)
    {
        if (!TryGetRunning(out var running) || !running ||
            !TryGetCurrentQuestId(out var current) ||
            !ushort.TryParse(current, NumberStyles.None, CultureInfo.InvariantCulture, out var currentId) ||
            currentId != id) return false;
        if (Plugin.Pi.InstalledPlugins.Any(p => p.IsLoaded && !IsWiggly(p) &&
            (string.Equals(p.InternalName, LegacyPrefix, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(p.Name, LegacyPrefix, StringComparison.OrdinalIgnoreCase)))) return false;
        try { return Plugin.Commands.ProcessCommand("/qst stop"); }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "WigglyQuest stop command failed");
            return false;
        }
    }
}
