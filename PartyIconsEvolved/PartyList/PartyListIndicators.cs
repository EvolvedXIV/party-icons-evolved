using System;
using System.Collections.Generic;
using Dalamud.Game.Addon.Events;
using Dalamud.Game.Addon.Events.EventDataTypes;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Game;
using PartyIconsEvolved.Nameplates;
using PartyIconsEvolved.Roles;
using LuminaSeStringBuilder = Lumina.Text.SeStringBuilder;

namespace PartyIconsEvolved.PartyList;

/// <summary>
/// Shows each member's role indicator to the left of their row on the game's party list, and opens the role menu
/// when one is clicked.
/// <para>
/// The indicators are native text nodes added to the party list itself. They are drawn by the game as part of it,
/// so any window in front of the party list is also in front of them, and they show the same text (boxed glyphs,
/// colours, outline) as the nameplates. Clicks on them are handled by the game's UI, so they never reach anything
/// behind; in combat (if enabled) they lose their collision, which makes them click-through.
/// </para>
/// </summary>
internal sealed unsafe class PartyListIndicators : IDisposable
{
    private const string AddonName = "_PartyList";
    private const int MaxRows = 8;

    /// <summary>Node ids of our text nodes: "PIE@" + row.</summary>
    private const uint NodeIdBase = 0x50494540;

    /// <summary>Text size of the indicators, the same as on the nameplates.</summary>
    private const byte FontSize = 18;

    /// <summary>Space added to the measured text width, so the outline is never clipped.</summary>
    private const ushort Padding = 2;

    /// <summary>Approximate width of one regular letter at <see cref="FontSize"/>, until the text is measured.</summary>
    private const float PlainLetterWidth = 10f;

    /// <summary>
    /// Where the right edge of an indicator is at a distance of 0, from the left edge of the row: covering the job
    /// icon. Each step of the distance setting moves it one unit further left.
    /// </summary>
    private const float ZeroDistanceRight = 61f;

    private const NodeFlags BaseFlags =
        NodeFlags.AnchorTop | NodeFlags.AnchorLeft | NodeFlags.Enabled | NodeFlags.EmitsEvents;

    private const NodeFlags ClickFlags = NodeFlags.RespondToMouse | NodeFlags.HasCollision;

    private enum Stage
    {
        WaitingForDraw,
        WaitingForNodes,
        Ready,
        Failed,
    }

    private sealed class Row
    {
        public AtkTextNode* Node;
        public RoleIndicator Shown;
        public bool HasText;
        public int TextVersion = -1;
        public ushort TextWidth;
        public bool Measured;
        public PlayerKey Key;
        public RoleCategory JobHint;
        public bool Clickable;
    }

    private static readonly byte[] PlaceholderText = BuildPlaceholder();

    private readonly PluginConfiguration config;
    private readonly PartyWatcher party;
    private readonly RoleManager roles;
    private readonly NameplateText text;
    private readonly RoleContextMenu menu;
    private readonly Func<bool> preview;

    private readonly Row[] rows = new Row[MaxRows];
    private readonly List<IAddonEventHandle> eventHandles = [];
    private Stage stage = Stage.WaitingForDraw;
    private bool cursorChanged;

    /// <param name="preview">Whether settings are being previewed, which shows the indicators outside a party.</param>
    public PartyListIndicators(
        PluginConfiguration config, PartyWatcher party, RoleManager roles, NameplateText text, RoleContextMenu menu,
        Func<bool> preview)
    {
        this.config = config;
        this.party = party;
        this.roles = roles;
        this.text = text;
        this.menu = menu;
        this.preview = preview;

        for (var i = 0; i < MaxRows; i++) {
            rows[i] = new Row();
        }

        Service.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, AddonName, OnPreDraw);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, AddonName, OnPreFinalize);
    }

    public void Dispose()
    {
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, AddonName, OnPreDraw);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, AddonName, OnPreFinalize);

        try {
            Teardown((AtkUnitBase*)Service.GameGui.GetAddonByName(AddonName).Address);
        }
        catch (Exception e) {
            Service.Log.Error(e, "Could not remove the party list indicators");
        }
    }

    private void OnPreFinalize(AddonEvent type, AddonArgs args)
    {
        try {
            Teardown((AtkUnitBase*)args.Addon.Address);
        }
        catch (Exception e) {
            Service.Log.Error(e, "Could not remove the party list indicators");
        }

        stage = Stage.WaitingForDraw;
    }

    private void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        var addon = (AddonPartyList*)args.Addon.Address;

        switch (stage) {
            case Stage.WaitingForDraw:
                // The party list may still be setting itself up during its first draw.
                stage = Stage.WaitingForNodes;
                return;

            case Stage.Failed:
                return;
        }

        try {
            if (stage == Stage.WaitingForNodes) {
                // Nothing is added to the party list until the feature is actually used.
                if (!config.Enabled || !config.PartyListIndicators || !CreateNodes(&addon->AtkUnitBase)) {
                    return;
                }

                stage = Stage.Ready;
            }

            Update(addon);
        }
        catch (Exception e) {
            Service.Log.Error(e, "Party list indicators failed; they are turned off until the plugin is reloaded");
            try {
                Teardown(&addon->AtkUnitBase);
            }
            catch (Exception inner) {
                Service.Log.Error(inner, "Could not remove the party list indicators");
            }

            stage = Stage.Failed;
        }
    }

    private bool CreateNodes(AtkUnitBase* addon)
    {
        var root = addon->RootNode;
        if (root == null || root->ChildNode == null || addon->UldManager.LoadedState != AtkLoadState.Loaded) {
            return false;
        }

        var template = ((AddonPartyList*)addon)->PartyMembers[0].Name;
        if (template == null) {
            return false;
        }

        for (var i = 0; i < MaxRows; i++) {
            var row = rows[i];
            var id = NodeIdBase + (uint)i;

            // Left behind by an earlier load that could not clean up.
            var node = (AtkTextNode*)NativeNodes.Find(&addon->UldManager, id, NodeType.Text);
            if (node == null) {
                node = NativeNodes.CreateText(id, template);
                if (node == null) {
                    Teardown(addon);
                    return false;
                }

                if (!NativeNodes.Link(&node->AtkResNode, root, &addon->UldManager)) {
                    NativeNodes.FreeText(node);
                    Teardown(addon);
                    return false;
                }

                root->ChildCount++;
            }

            node->NodeFlags = BaseFlags;
            node->DrawFlags = 12;
            node->FontSize = FontSize;
            node->AlignmentType = AlignmentType.Right;
            node->SetScale(1f, 1f);

            row.Node = node;
            row.HasText = false;
            row.TextVersion = -1;
            row.Clickable = false;
            row.Key = default;

            AddEvent(addon, node, AddonEventType.MouseClick);
            AddEvent(addon, node, AddonEventType.MouseOver);
            AddEvent(addon, node, AddonEventType.MouseOut);
        }

        addon->UpdateCollisionNodeList(false);
        return true;
    }

    private void AddEvent(AtkUnitBase* addon, AtkTextNode* node, AddonEventType eventType)
    {
        if (Service.AddonEventManager.AddEvent((nint)addon, (nint)node, eventType, OnNodeEvent) is { } handle) {
            eventHandles.Add(handle);
        }
    }

    /// <summary>Removes and frees our nodes, leaving the party list as the game built it.</summary>
    private void Teardown(AtkUnitBase* addon)
    {
        foreach (var handle in eventHandles) {
            Service.AddonEventManager.RemoveEvent(handle);
        }

        eventHandles.Clear();

        if (cursorChanged) {
            Service.AddonEventManager.ResetCursor();
            cursorChanged = false;
        }

        if (addon == null || addon->RootNode == null) {
            foreach (var row in rows) {
                row.Node = null;
            }

            return;
        }

        var root = addon->RootNode;
        var removed = false;
        for (var i = 0; i < MaxRows; i++) {
            var row = rows[i];
            var node = row.Node != null
                ? row.Node
                : (AtkTextNode*)NativeNodes.Find(&addon->UldManager, NodeIdBase + (uint)i, NodeType.Text);
            row.Node = null;

            if (node == null) {
                continue;
            }

            NativeNodes.Unlink(&node->AtkResNode, &addon->UldManager);
            if (root->ChildCount > 0) {
                root->ChildCount--;
            }

            NativeNodes.FreeText(node);
            removed = true;
        }

        if (removed) {
            addon->UpdateCollisionNodeList(false);
        }
    }

    private void Update(AddonPartyList* addon)
    {
        var hud = AgentHUD.Instance();
        var root = addon->AtkUnitBase.RootNode;

        var previewing = preview();
        var show = config.Enabled && config.PartyListIndicators && hud != null && root != null &&
                   !Service.ClientState.IsPvP && (previewing || IsInParty(hud));

        var clickable = !(config.PartyListIgnoreClicksInCombat && Service.Condition[ConditionFlag.InCombat]);
        var count = show ? Math.Min(Math.Min(addon->MemberCount, (int)hud->PartyMemberCount), MaxRows) : 0;
        var rootScale = root != null && root->ScaleX > 0f ? root->ScaleX : 1f;
        var collisionChanged = false;

        for (var i = 0; i < MaxRows; i++) {
            var row = rows[i];
            if (row.Node == null) {
                continue;
            }

            if (i >= count || !TryPlaceRow(addon, hud, root, rootScale, i, row, previewing, out var hasMenu)) {
                collisionChanged |= SetState(row, visible: false, clickable: false);
                continue;
            }

            collisionChanged |= SetState(row, visible: true, clickable && hasMenu);
        }

        if (collisionChanged) {
            addon->AtkUnitBase.UpdateCollisionNodeList(false);
        }
    }

    /// <summary>
    /// Nobody has a role when playing solo. A cross-world party outside an instance is not in the group manager,
    /// only on the party list.
    /// </summary>
    private bool IsInParty(AgentHUD* hud)
    {
        if (hud->PartyMemberCount <= 1) {
            return false;
        }

        return party.InParty || Service.Condition[ConditionFlag.ParticipatingInCrossWorldPartyOrAlliance];
    }

    /// <summary>Updates one row's text and position. Returns false if the row shows no indicator.</summary>
    private bool TryPlaceRow(
        AddonPartyList* addon, AgentHUD* hud, AtkResNode* root, float rootScale, int index, Row row, bool previewing,
        out bool hasMenu)
    {
        hasMenu = false;

        var component = addon->PartyMembers[index].PartyMemberComponent;
        if (component == null || component->OwnerNode == null) {
            return false;
        }

        var owner = &component->OwnerNode->AtkResNode;
        if (!owner->IsVisible()) {
            return false;
        }

        if (!TryGetPlayer(hud->PartyMembers[index], out var key, out var jobHint)) {
            return false;
        }

        var indicator = roles.GetIndicator(key);
        if (indicator.IsNone && previewing && !party.TryGetMember(key, out _)) {
            // Not in the party (e.g. Trusts) and so without a role; show a plausible one, as the nameplates do.
            var slots = jobHint.GroupFor(config.RoleNaming).Slots();
            indicator = slots.Length > 0 ? roles.IndicatorFor(slots[0], jobHint) : RoleIndicator.None;
        }

        hasMenu = roles.HasMenu(key, jobHint);
        if (indicator.IsNone && !hasMenu) {
            return false;
        }

        row.Key = key;
        row.JobHint = jobHint;

        var node = row.Node;
        if (!row.HasText || row.Shown != indicator || row.TextVersion != text.Version) {
            fixed (byte* textPtr = TextFor(indicator)) {
                node->SetText(textPtr);
            }

            row.Shown = indicator;
            row.TextVersion = text.Version;
            row.TextWidth = EstimateWidth(indicator);
            row.Measured = false;
            row.HasText = true;
        }

        // A new node only measures its text once the game has drawn it, so the estimate is used until then.
        if (!row.Measured) {
            ushort width = 0, height = 0;
            fixed (byte* textPtr = TextFor(indicator)) {
                node->GetTextDrawSize(&width, &height, textPtr);
            }

            if (width > 0) {
                row.TextWidth = (ushort)(width + Padding);
                row.Measured = true;
            }
        }

        // Everything in the party list's own units, relative to its root node.
        var rowScale = owner->ScaleX > 0f ? owner->ScaleX : 1f;
        var rowLeft = (owner->ScreenX - root->ScreenX) / rootScale;
        var rowTop = (owner->ScreenY - root->ScreenY) / rootScale;
        var right = rowLeft + (ZeroDistanceRight - config.PartyListDistance) * rowScale;

        node->SetWidth(row.TextWidth);
        node->SetHeight(owner->Height);
        node->SetScale(rowScale, rowScale);
        node->SetPositionFloat(right - row.TextWidth * rowScale, rowTop);
        return true;
    }

    private byte[] TextFor(RoleIndicator indicator) =>
        indicator.IsNone ? PlaceholderText : text.GetFloatingIndicator(indicator);

    /// <summary>The width of an indicator's text from its letters, for before it can be measured.</summary>
    private ushort EstimateWidth(RoleIndicator indicator)
    {
        var letters = indicator.IsNone ? 2 : indicator.Label.Length;
        var letterWidth = !indicator.IsNone && config.RoleIndicatorStyle == RoleIndicatorStyle.Boxed
            ? NameplateText.CellWidth
            : PlainLetterWidth;
        return (ushort)(letters * letterWidth + Padding);
    }

    /// <summary>Shows or hides a node and gives it collision or not. Returns true if its collision changed.</summary>
    private static bool SetState(Row row, bool visible, bool clickable)
    {
        var node = &row.Node->AtkResNode;
        node->ToggleVisibility(visible);

        var wanted = visible && clickable;
        if (row.Clickable == wanted) {
            return false;
        }

        row.Clickable = wanted;
        if (wanted) {
            node->NodeFlags |= ClickFlags;
        }
        else {
            node->NodeFlags &= ~ClickFlags;
        }

        return true;
    }

    private void OnNodeEvent(AddonEventType type, AddonEventData data)
    {
        try {
            var row = FindRow(data.NodeTargetPointer);
            switch (type) {
                case AddonEventType.MouseOver when row is { Clickable: true }:
                    Service.AddonEventManager.SetCursor(AddonCursorType.Clickable);
                    cursorChanged = true;
                    break;

                case AddonEventType.MouseOut when cursorChanged:
                    Service.AddonEventManager.ResetCursor();
                    cursorChanged = false;
                    break;

                // Left or right click.
                case AddonEventType.MouseClick when row is { Clickable: true, Key.IsValid: true }:
                    menu.Open(row.Key, row.JobHint, ((AtkUnitBase*)data.AddonPointer)->Id);
                    break;
            }
        }
        catch (Exception e) {
            Service.Log.Error(e, "Could not handle a click on a party list indicator");
        }
    }

    private Row? FindRow(nint node)
    {
        foreach (var row in rows) {
            if (row.Node != null && (nint)row.Node == node) {
                return row;
            }
        }

        return null;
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

    /// <summary>A grey "--" for members who have no role yet but can be given one.</summary>
    private static byte[] BuildPlaceholder()
    {
        var builder = new LuminaSeStringBuilder();
        builder.PushColorRgba(160, 160, 160, 255);
        builder.Append("--");
        builder.PopColor();

        var bytes = builder.ToArray();
        var terminated = new byte[bytes.Length + 1];
        bytes.CopyTo(terminated, 0);
        return terminated;
    }
}
