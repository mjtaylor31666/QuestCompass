using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;

namespace QuestCompass;

public sealed class MainWindow : Window
{
    private readonly QuestScanner scanner;
    private readonly WigglyBridge bridge;
    private List<Entry> entries = new();
    private DateTime nextScan = DateTime.MinValue;
    private string search = "";
    private bool unlocksOnly;

    public MainWindow(QuestScanner scanner, WigglyBridge bridge) : base("Quest Compass")
    {
        this.scanner = scanner;
        this.bridge = bridge;
        Size = new Vector2(760, 500);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen() => nextScan = DateTime.MinValue;

    public override void Draw()
    {
        if (!Plugin.Client.IsLoggedIn)
        {
            entries.Clear();
            ImGui.TextUnformatted("Log in to see your quests.");
            return;
        }

        if (ImGui.Button("Refresh") || DateTime.UtcNow >= nextScan)
        {
            nextScan = DateTime.UtcNow.AddSeconds(60);
            try { entries = scanner.Scan(); }
            catch (Exception e) { Plugin.Log.Error(e, "Quest scan failed"); }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Only unlocks", ref unlocksOnly);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220);
        ImGui.InputTextWithHint("##search", "Search name or reason", ref search, 64);
        ImGui.TextDisabled(bridge.Status);

        var shown = entries.Where(e =>
            (!unlocksOnly || e.Score > 0) &&
            (e.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             e.Why.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();

        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                    ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("quests", 4, flags)) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Quest", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Lv / Job", ImGuiTableColumnFlags.WidthFixed, 80);
        ImGui.TableSetupColumn("Why", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 100);
        ImGui.TableHeadersRow();

        foreach (var e in shown)
        {
            ImGui.PushID(e.Id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(e.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{e.Level} {e.Job}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(e.Why);
            ImGui.TableNextColumn();
            if (ImGui.SmallButton("Map")) ShowOnMap(e.RowId);
            if (bridge.Connected)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Start") && !bridge.Start(e.Id))
                    Plugin.Log.Warning("WigglyQuest could not start quest {Id}", e.Id);
            }
            ImGui.PopID();
        }

        ImGui.EndTable();
    }

    private static void ShowOnMap(uint rowId)
    {
        var level = Plugin.Data.GetExcelSheet<Quest>().GetRow(rowId).IssuerLocation.Value;
        if (level.Territory.RowId == 0) return;
        Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(
            level.Territory.RowId, level.Map.RowId, (int)(level.X * 1000), (int)(level.Z * 1000)));
    }
}
