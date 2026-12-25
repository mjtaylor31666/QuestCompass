using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Lumina.Excel.Sheets;

namespace QuestCompass;

/// <summary>Best-effort read of public, shipped WigglyQuest path definitions only.</summary>
internal sealed class WigglyPathIndex
{
    private readonly Dictionary<uint, PathSupport> paths = new();
    private DateTime nextRefresh = DateTime.MinValue;
    private bool available;
    private int loaderIdentity;
    public string Status { get; private set; } = "WigglyQuest paths not verified yet.";
    public PathSupport Get(uint rowId) => paths.TryGetValue(rowId, out var support)
        ? support : available ? PathSupport.Unsupported : PathSupport.Unknown;

    // No retained assembly/type references: allow Dalamud to unload WigglyQuest.
    // Probe ownership on refresh, not once per quest or once per rendered frame.
    public void Refresh(bool connected, DateTime now, bool force = false)
    {
        if (!connected)
        {
            Clear("Waiting for WigglyQuest. Unverified quests are hidden.");
            nextRefresh = DateTime.MinValue;
            return;
        }
        if (!force && now < nextRefresh) return;
        nextRefresh = now.AddSeconds(30);
        try
        {
            var loaders = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic)
                .Select(a => a.GetType("WigglyQuest.QuestPaths.AssemblyQuestLoader", false) ??
                             a.GetType("Questionable.QuestPaths.AssemblyQuestLoader", false))
                .Where(t => t != null && WigglyBridge.IsWiggly(Plugin.Pi.GetPlugin(t.Assembly)))
                .ToArray();
            if (loaders.Length != 1)
            {
                Clear("WigglyQuest path data could not be verified; unverified quests are hidden.");
                return;
            }
            int identity = RuntimeHelpers.GetHashCode(loaders[0]!.Assembly);
            if (!force && available && identity == loaderIdentity) return;
            Clear("WigglyQuest path data could not be verified; unverified quests are hidden.");
            loaderIdentity = identity;
            var method = loaders[0]!.GetMethod("GetQuests", BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            if (method?.Invoke(null, null) is not IEnumerable catalog) return;
            var sheet = Plugin.Data.GetExcelSheet<Quest>();
            foreach (var entry in catalog)
            {
                if (entry == null || !ushort.TryParse(Property(entry, "Key")?.ToString(),
                    NumberStyles.None, CultureInfo.InvariantCulture, out var id)) continue;
                uint rowId = 0x10000u + id;
                if (!sheet.TryGetRow(rowId, out var quest)) continue;
                try
                {
                    bool instant = quest.TodoParams[0].ToDoCompleteSeq == 0;
                    paths[rowId] = Classify(Property(entry, "Value"), instant);
                }
                catch { paths[rowId] = PathSupport.Unknown; }
            }

            // An empty dictionary may indicate a changed or debug path loader.
            if (paths.Count == 0) return;
            available = true;
            Status = $"{paths.Values.Count(s => s == PathSupport.Supported)} WigglyQuest paths pass strict script checks.";
        }
        catch (Exception e)
        {
            Clear("WigglyQuest path data could not be verified; unverified quests are hidden.");
            Plugin.Log.Debug(e, "Could not inspect WigglyQuest path catalog");
        }
    }

    private void Clear(string status)
    {
        paths.Clear();
        available = false;
        loaderIdentity = 0;
        Status = status;
    }

    private static object? Property(object instance, string name) =>
        instance.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);

    private static PathSupport Classify(object? root, bool instant)
    {
        if (root == null || Property(root, "Disabled") is not bool disabled ||
            Property(root, "QuestSequence") is not IEnumerable rawSequences) return PathSupport.Unknown;
        if (disabled) return PathSupport.Unsupported;
        var sequences = new List<QuestPathSequence>();
        foreach (var sequence in rawSequences)
        {
            if (sequence == null || Property(sequence, "Sequence") is not byte number ||
                Property(sequence, "Steps") is not IEnumerable rawSteps) return PathSupport.Unknown;
            var steps = new List<QuestPathStep>();
            foreach (var step in rawSteps)
            {
                if (step == null || Property(step, "Disabled") is not bool stepDisabled ||
                    Property(step, "InteractionType") is not Enum interaction) return PathSupport.Unknown;
                steps.Add(new QuestPathStep(interaction.ToString(), stepDisabled));
            }
            sequences.Add(new QuestPathSequence(number, steps));
        }
        return QuestPathPolicy.Classify(disabled, sequences, instant);
    }
}
