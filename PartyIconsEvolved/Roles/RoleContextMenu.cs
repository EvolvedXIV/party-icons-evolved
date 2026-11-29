using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Game;

namespace PartyIconsEvolved.Roles;

/// <summary>
/// Adds a "Role Indicator" submenu to the right-click menu of party members, and opens the same choices as a menu
/// of their own for the party list indicators.
/// </summary>
internal sealed class RoleContextMenu : IDisposable
{
    private const string PartyListAddon = "_PartyList";

    /// <summary>How long a requested role menu waits for the game to open it, in milliseconds.</summary>
    private const long PendingTimeout = 500;

    private readonly PluginConfiguration config;
    private readonly PartyWatcher party;
    private readonly RoleManager roles;

    private PendingMenu? pending;

    private sealed record PendingMenu(PlayerKey Key, RoleCategory JobHint, long Expires);

    public RoleContextMenu(PluginConfiguration config, PartyWatcher party, RoleManager roles)
    {
        this.config = config;
        this.party = party;
        this.roles = roles;

        Service.ContextMenu.OnMenuOpened += OnMenuOpened;
    }

    public void Dispose()
    {
        Service.ContextMenu.OnMenuOpened -= OnMenuOpened;
    }

    /// <summary>
    /// Opens the game's own context menu at the mouse cursor with the role choices for a player: the same items as
    /// their "Role Indicator" submenu, so it looks and behaves exactly like it. The game opens an empty menu and
    /// Dalamud fills it from <see cref="OnMenuOpened"/>, which also handles the clicks and the submenus.
    /// </summary>
    public unsafe bool Open(PlayerKey key, RoleCategory jobHint, uint ownerAddonId)
    {
        if (!roles.HasMenu(key, jobHint)) {
            return false;
        }

        var agent = AgentContext.Instance();
        if (agent == null) {
            return false;
        }

        // A menu without native items and without a target, so the game adds nothing and other plugins (which
        // look at the target) have nothing to add either.
        agent->ClearMenu();
        agent->ContextMenuTitle.Clear();
        agent->CurrentContextMenuTarget = null;
        agent->TargetObjectId.Id = 0xE0000000;
        agent->TargetContentId = 0;
        agent->TargetAccountId = 0;
        agent->TargetName.Clear();
        agent->TargetHomeWorldId = -1;
        agent->OpenAtPosition = 0;

        pending = new PendingMenu(key, jobHint, Environment.TickCount64 + PendingTimeout);
        agent->OpenContextMenuForAddon(ownerAddonId, true);
        return true;
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (TakePending() is { } requested) {
            if (args.MenuType == ContextMenuType.Default && roles.BuildMenu(requested.Key, requested.JobHint) is { } own) {
                foreach (var item in BuildRoleItems(requested.Key, own)) {
                    args.AddMenuItem(item);
                }
            }

            return;
        }

        if (!config.Enabled || !config.ContextMenu) {
            return;
        }

        if (args is not { MenuType: ContextMenuType.Default, Target: MenuTargetDefault target }) {
            return;
        }

        if (!TryGetPlayer(target, out var key) || !IsEligible(args, key)) {
            return;
        }

        var jobHint = target.TargetCharacter is { } data
            ? JobData.GetCategory(data.ClassJob.RowId)
            : target.TargetObject is ICharacter character
                ? JobData.GetCategory(character.ClassJob.RowId)
                : RoleCategory.None;

        if (roles.BuildMenu(key, jobHint) is null) {
            return;
        }

        var current = roles.GetRole(key);
        args.AddMenuItem(new MenuItem
        {
            Name = current == RoleId.None ? "Role Indicator" : $"Role Indicator ({roles.Label(current)})",
            PrefixChar = 'R',
            PrefixColor = RoleCategory.Tank.DefaultUiColor(),
            IsSubmenu = true,
            OnClicked = clicked => {
                if (roles.BuildMenu(key, jobHint) is { } menu) {
                    clicked.OpenSubmenu(BuildRoleItems(key, menu));
                }
            },
        });
    }

    private PendingMenu? TakePending()
    {
        var requested = pending;
        pending = null;
        return requested != null && Environment.TickCount64 <= requested.Expires ? requested : null;
    }

    /// <summary>The player's own slots, "Automatic" when set by hand, and "Change Role" for the other roles.</summary>
    private List<MenuItem> BuildRoleItems(PlayerKey key, RoleMenu menu)
    {
        var items = SlotItems(key, menu.Own);

        if (menu.ShowAutomatic) {
            items.Add(new MenuItem
            {
                Name = "Automatic",
                Prefix = SeIconChar.BoxedLetterA,
                PrefixColor = RoleCategory.None.DefaultUiColor(),
                Priority = items.Count,
                OnClicked = _ => roles.Clear(key),
            });
        }

        if (menu.Others.Count > 0) {
            items.Add(new MenuItem
            {
                Name = "Change Role",
                Prefix = SeIconChar.BoxedLetterC,
                PrefixColor = RoleCategory.None.DefaultUiColor(),
                Priority = items.Count,
                IsSubmenu = true,
                OnClicked = clicked => clicked.OpenSubmenu(BuildGroupItems(key, menu)),
            });
        }

        return items;
    }

    private List<MenuItem> BuildGroupItems(PlayerKey key, RoleMenu menu)
    {
        var items = new List<MenuItem>(menu.Others.Count);
        foreach (var group in menu.Others) {
            items.Add(new MenuItem
            {
                Name = group.Name,
                PrefixChar = group.Name[0],
                PrefixColor = group.Group.MenuColor().DefaultUiColor(),
                Priority = items.Count,
                IsSubmenu = true,
                OnClicked = clicked => clicked.OpenSubmenu(SlotItems(key, group)),
            });
        }

        return items;
    }

    private List<MenuItem> SlotItems(PlayerKey key, RoleGroupChoices group)
    {
        var items = new List<MenuItem>(group.Choices.Count + 2);
        var color = group.Group.MenuColor().DefaultUiColor();
        foreach (var choice in group.Choices) {
            var role = choice.Role;
            items.Add(new MenuItem
            {
                Name = choice.IsCurrent ? $"{choice.Label} (current)" : choice.Label,
                PrefixChar = choice.Label[0],
                PrefixColor = color,
                Priority = items.Count,
                OnClicked = _ => roles.Assign(key, role),
            });
        }

        return items;
    }

    /// <summary>Role indicators only make sense for yourself and the people in your party.</summary>
    private bool IsEligible(IMenuOpenedArgs args, PlayerKey key)
    {
        if (args.AddonName == PartyListAddon) {
            return true;
        }

        if (party.TryGetMember(key, out _)) {
            return true;
        }

        return key.Name == Service.PlayerState.CharacterName && key.WorldId == Service.PlayerState.HomeWorld.RowId;
    }

    private static bool TryGetPlayer(MenuTargetDefault target, out PlayerKey key)
    {
        if (target.TargetCharacter is { Name: { } characterName, HomeWorld.RowId: var characterWorld }) {
            key = new PlayerKey(characterName, characterWorld);
        }
        else if (target.TargetObject is IPlayerCharacter { Name.TextValue: { } objectName, HomeWorld.RowId: var objectWorld }) {
            key = new PlayerKey(objectName, objectWorld);
        }
        else if (target.TargetContentId != 0 && !string.IsNullOrEmpty(target.TargetName)) {
            key = new PlayerKey(target.TargetName, target.TargetHomeWorld.RowId);
        }
        else {
            key = default;
        }

        return key.IsValid;
    }
}
