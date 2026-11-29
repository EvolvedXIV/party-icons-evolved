using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Game;
using PartyIconsEvolved.Roles;

namespace PartyIconsEvolved.PartyList;

/// <summary>
/// Draws each member's role indicator to the left of their row on the game's party list, and opens a role menu
/// when one is left-clicked.
/// <para>
/// The indicators are drawn on the plugin overlay, in a small transparent window per row. While such a window is
/// there, the game does not receive mouse clicks over it, so a click never targets anything behind the
/// indicator. In combat (if enabled) the windows are left out, which makes the indicators click-through.
/// </para>
/// </summary>
internal sealed unsafe class PartyListIndicators
{
    private const string PartyListAddon = "_PartyList";
    private const string PopupId = "##pieRoleMenu";
    private const int MaxRows = 8;

    /// <summary>Height of the indicator text at a party list scale of 1.</summary>
    private const float BaseFontSize = 18f;

    /// <summary>Space between the indicator and the party list row at a party list scale of 1.</summary>
    private const float Gap = 4f;

    private const ImGuiWindowFlags RowWindowFlags =
        ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove |
        ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBringToFrontOnFocus;

    private readonly PluginConfiguration config;
    private readonly PartyWatcher party;
    private readonly RoleManager roles;
    private readonly RoleColors colors;

    private PlayerKey menuPlayer;
    private RoleCategory menuJobHint;
    private bool loggedError;

    public PartyListIndicators(PluginConfiguration config, PartyWatcher party, RoleManager roles, RoleColors colors)
    {
        this.config = config;
        this.party = party;
        this.roles = roles;
        this.colors = colors;
    }

    /// <summary>Call once per frame from the UI builder's draw event.</summary>
    public void Draw()
    {
        if (!config.Enabled || !config.PartyListIndicators) {
            return;
        }

        try {
            DrawIndicators();
        }
        catch (Exception e) {
            if (!loggedError) {
                Service.Log.Error(e, "Could not draw the party list indicators");
                loggedError = true;
            }
        }
    }

    private void DrawIndicators()
    {
        if (Service.GameGui.GameUiHidden || Service.ClientState.IsPvP) {
            return;
        }

        var addon = Service.GameGui.GetAddonByName<AddonPartyList>(PartyListAddon);
        if (addon == null || !addon->AtkUnitBase.IsVisible || addon->AtkUnitBase.RootNode == null ||
            !addon->AtkUnitBase.RootNode->IsVisible()) {
            return;
        }

        var hud = AgentHUD.Instance();
        if (hud == null) {
            return;
        }

        var clickable = !(config.PartyListIgnoreClicksInCombat && Service.Condition[ConditionFlag.InCombat]);
        var origin = ImGuiHelpers.MainViewport.Pos;
        var drawList = ImGui.GetBackgroundDrawList();

        var rows = Math.Min(Math.Min(addon->MemberCount, MaxRows), Math.Min((int)hud->PartyMemberCount, MaxRows));
        for (var i = 0; i < rows; i++) {
            var component = addon->PartyMembers[i].PartyMemberComponent;
            if (component == null || component->OwnerNode == null) {
                continue;
            }

            var node = &component->OwnerNode->AtkResNode;
            if (!node->IsVisible()) {
                continue;
            }

            if (!TryGetPlayer(hud->PartyMembers[i], out var key, out var jobHint)) {
                continue;
            }

            var indicator = roles.GetIndicator(key);
            var hasMenu = roles.BuildMenu(key, jobHint) is not null;
            if (indicator.IsNone && !hasMenu) {
                continue;
            }

            var scale = addon->AtkUnitBase.Scale * node->ScaleX;
            var fontSize = BaseFontSize * scale;
            var label = indicator.IsNone ? "--" : indicator.Label;
            var size = MeasureIndicator(label, fontSize);

            var rowTop = origin.Y + node->ScreenY;
            var rowHeight = node->Height * scale;
            var right = origin.X + node->ScreenX + (config.PartyListOffsetX - Gap) * scale;
            var min = new Vector2(right - size.X, rowTop + (rowHeight - size.Y) / 2f);

            var color = indicator.IsNone ? new Vector4(0.6f, 0.6f, 0.6f, 0.6f) : colors.Get(indicator.Color);
            DrawIndicator(drawList, label, min, fontSize, color);

            if (clickable && hasMenu) {
                DrawHitWindow(i, key, jobHint, min, size);
            }
        }
    }

    /// <summary>
    /// Finds who is on a party list row. Party members are matched by content id; anyone else (e.g. in a
    /// cross-world party outside an instance) by the character the row points at, when they are nearby.
    /// </summary>
    private bool TryGetPlayer(in HudPartyMember hudMember, out PlayerKey key, out RoleCategory jobHint)
    {
        jobHint = RoleCategory.None;
        if (hudMember.Object != null) {
            jobHint = JobData.GetCategory(((Character*)hudMember.Object)->CharacterData.ClassJob);
        }

        if (hudMember.ContentId != 0) {
            foreach (var member in party.Members) {
                if (member.ContentId == hudMember.ContentId) {
                    key = member.Key;
                    return true;
                }
            }
        }

        if (hudMember.Object != null) {
            var character = (Character*)hudMember.Object;
            key = new PlayerKey(((GameObject*)hudMember.Object)->NameString, character->HomeWorld);
            return key.IsValid;
        }

        key = default;
        return false;
    }

    private Vector2 MeasureIndicator(string label, float fontSize)
    {
        if (config.RoleIndicatorStyle == RoleIndicatorStyle.Boxed) {
            var box = BoxSize(fontSize);
            return new Vector2(box * label.Length + (label.Length - 1) * BoxSpacing(fontSize), box);
        }

        return TextSize(ImGui.GetFont(), fontSize, label);
    }

    private static Vector2 TextSize(ImFontPtr font, float fontSize, string text) =>
        ImGui.CalcTextSizeA(font, fontSize, float.MaxValue, 0f, text, out _);

    private static float BoxSize(float fontSize) => MathF.Round(fontSize * 1.1f);

    private static float BoxSpacing(float fontSize) => MathF.Max(1f, MathF.Round(fontSize * 0.1f));

    /// <summary>Draws the label like the nameplate indicator: boxed letters or plain text, with a dark edge.</summary>
    private void DrawIndicator(ImDrawListPtr drawList, string label, Vector2 min, float fontSize, Vector4 color)
    {
        var font = ImGui.GetFont();
        var fill = ImGui.GetColorU32(color);
        var edge = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.85f * color.W));

        if (config.RoleIndicatorStyle != RoleIndicatorStyle.Boxed) {
            DrawEdgedText(drawList, font, fontSize, min, label, fill, edge);
            return;
        }

        var box = BoxSize(fontSize);
        var spacing = BoxSpacing(fontSize);
        var rounding = MathF.Round(box * 0.2f);
        var thickness = MathF.Max(1f, MathF.Round(fontSize / 12f));
        var position = min;

        foreach (var letter in label) {
            var boxMax = position + new Vector2(box);
            drawList.AddRectFilled(position, boxMax, edge, rounding);
            drawList.AddRect(position, boxMax, fill, rounding, ImDrawFlags.None, thickness);

            var glyph = letter.ToString();
            var glyphSize = TextSize(font, fontSize, glyph);
            var glyphPos = position + (new Vector2(box) - glyphSize) / 2f;
            drawList.AddText(font, fontSize, glyphPos, fill, glyph, 0f);

            position.X += box + spacing;
        }
    }

    private static void DrawEdgedText(
        ImDrawListPtr drawList, ImFontPtr font, float fontSize, Vector2 position, string label, uint fill, uint edge)
    {
        var offset = MathF.Max(1f, MathF.Round(fontSize / 14f));
        drawList.AddText(font, fontSize, position + new Vector2(-offset, 0f), edge, label, 0f);
        drawList.AddText(font, fontSize, position + new Vector2(offset, 0f), edge, label, 0f);
        drawList.AddText(font, fontSize, position + new Vector2(0f, -offset), edge, label, 0f);
        drawList.AddText(font, fontSize, position + new Vector2(0f, offset), edge, label, 0f);
        drawList.AddText(font, fontSize, position, fill, label, 0f);
    }

    /// <summary>
    /// An invisible window over one indicator. It keeps clicks there from reaching the game and opens the role
    /// menu on a left click.
    /// </summary>
    private void DrawHitWindow(int row, PlayerKey key, RoleCategory jobHint, Vector2 min, Vector2 size)
    {
        ImGui.SetNextWindowPos(min);
        ImGui.SetNextWindowSize(size);

        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        using var minSize = ImRaii.PushStyle(ImGuiStyleVar.WindowMinSize, Vector2.One);
        using var border = ImRaii.PushStyle(ImGuiStyleVar.WindowBorderSize, 0f);

        if (ImGui.Begin($"##pieRow{row}", RowWindowFlags)) {
            ImGui.InvisibleButton("##indicator", size);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) {
                menuPlayer = key;
                menuJobHint = jobHint;
                ImGui.OpenPopup(PopupId);
            }

            // The menu has its own padding; undo the zero padding of the hit window for it.
            using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, ImGui.GetStyle().WindowPadding)) {
                DrawMenu();
            }
        }

        ImGui.End();
    }

    private void DrawMenu()
    {
        using var popup = ImRaii.Popup(PopupId);
        if (!popup) {
            return;
        }

        if (roles.BuildMenu(menuPlayer, menuJobHint) is not { } menu) {
            ImGui.CloseCurrentPopup();
            return;
        }

        ImGui.TextDisabled(menuPlayer.Name);
        ImGui.Separator();

        DrawChoices(menu.Own);

        if (menu.ShowAutomatic && ImGui.MenuItem("Automatic")) {
            roles.Clear(menuPlayer);
        }

        if (menu.Others.Count > 0 && ImGui.BeginMenu("Change Role")) {
            foreach (var group in menu.Others) {
                bool open;
                using (ImRaii.PushColor(ImGuiCol.Text, colors.Get(group.Group.MenuColor()))) {
                    open = ImGui.BeginMenu(group.Name);
                }

                if (open) {
                    DrawChoices(group);
                    ImGui.EndMenu();
                }
            }

            ImGui.EndMenu();
        }
    }

    private void DrawChoices(RoleGroupChoices group)
    {
        using var color = ImRaii.PushColor(ImGuiCol.Text, colors.Get(group.Group.MenuColor()));
        foreach (var choice in group.Choices) {
            if (ImGui.MenuItem(choice.Label, choice.IsCurrent, true)) {
                roles.Assign(menuPlayer, choice.Role);
            }
        }
    }
}
