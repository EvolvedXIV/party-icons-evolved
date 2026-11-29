using System.Collections.Generic;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Game;

namespace PartyIconsEvolved.Roles;

/// <summary>A party member as role assignment sees them, in party list order.</summary>
internal readonly record struct PartyEntry(PlayerKey Key, RoleCategory Category, uint JobId = 0);

/// <summary>Settings that change how roles are resolved.</summary>
internal sealed record ResolveOptions(
    bool AutoAssign = true,
    bool UseJobPriority = true,
    RoleNaming Naming = RoleNaming.Western);

/// <summary>One slot a player can be given from a menu.</summary>
internal readonly record struct RoleChoice(RoleId Role, string Label, bool IsCurrent);

/// <summary>The slots of one group, as offered in a menu.</summary>
internal sealed record RoleGroupChoices(RoleGroup Group, IReadOnlyList<RoleChoice> Choices)
{
    public string Name => Group.DisplayName();
}

/// <summary>
/// What a role menu offers for one player: the slots of their current role, "Automatic" when their role was set
/// by hand, and the slots of every other role under "Change Role".
/// </summary>
internal sealed record RoleMenu(RoleGroupChoices Own, bool ShowAutomatic, IReadOnlyList<RoleGroupChoices> Others);

/// <summary>
/// The role bookkeeping itself, free of any game access: explicit ("manual") assignments made by chat, the
/// right-click menu, the party list or the settings window, and the resolved view in which the rest of the party
/// is filled in from their jobs.
/// </summary>
internal sealed class RoleAssignments
{
    private readonly Dictionary<PlayerKey, RoleId> manual = new();
    private readonly Dictionary<PlayerKey, RoleId> resolved = new();
    private readonly Dictionary<PlayerKey, RoleCategory> jobCategories = new();

    /// <summary>Who holds each slot among the members passed to the last <see cref="Resolve"/>.</summary>
    private readonly Dictionary<RoleId, PlayerKey> holders = new();

    public bool HasManual => manual.Count != 0;

    /// <summary>The naming scheme of the last <see cref="Resolve"/>.</summary>
    public RoleNaming Naming { get; private set; }

    /// <summary>
    /// Whether tanks are labelled T1-T6 rather than MT/OT, which is the case once someone in the party holds a
    /// tank slot beyond the second.
    /// </summary>
    public bool NumberedTanks { get; private set; }

    public bool TryGetRole(PlayerKey key, out RoleId role) => resolved.TryGetValue(key, out role);

    public RoleId GetRole(PlayerKey key) => resolved.GetValueOrDefault(key);

    public bool IsManual(PlayerKey key) => manual.ContainsKey(key);

    /// <summary>The role of the player's job, from the last <see cref="Resolve"/>.</summary>
    public RoleCategory GetJobCategory(PlayerKey key) => jobCategories.GetValueOrDefault(key);

    /// <summary>
    /// The group the player currently belongs to: the group of a role set by hand, otherwise the one of their job.
    /// Party chat may only pick slots of this group.
    /// </summary>
    public RoleGroup GetCurrentGroup(PlayerKey key) =>
        manual.TryGetValue(key, out var role) ? role.Group() : GetJobCategory(key).GroupFor(Naming);

    /// <summary>The label a slot currently shows.</summary>
    public string Label(RoleId role) => role.Label(Naming, NumberedTanks);

    /// <summary>The indicator to show for a player, or <see cref="RoleIndicator.None"/>.</summary>
    public RoleIndicator GetIndicator(PlayerKey key) =>
        resolved.TryGetValue(key, out var role) ? IndicatorFor(role, GetJobCategory(key)) : RoleIndicator.None;

    public RoleIndicator IndicatorFor(RoleId role, RoleCategory jobCategory) =>
        role == RoleId.None ? RoleIndicator.None : new RoleIndicator(Label(role), role.ColorCategory(jobCategory));

    /// <summary>
    /// Explicitly gives <paramref name="role"/> to a player. If someone else was explicitly holding it, they take
    /// over whatever role this player had when it is of the same group, so two people can trade places with a
    /// single action; otherwise they go back to automatic. Call <see cref="Resolve"/> afterwards.
    /// </summary>
    public void SetManual(PlayerKey key, RoleId role)
    {
        var previous = resolved.GetValueOrDefault(key);

        PlayerKey? displaced = null;
        foreach (var (other, otherRole) in manual) {
            if (otherRole == role && other != key) {
                displaced = other;
                break;
            }
        }

        if (displaced is { } displacedKey) {
            if (previous != RoleId.None && previous != role && previous.Group() == role.Group()) {
                manual[displacedKey] = previous;
            }
            else {
                manual.Remove(displacedKey);
            }
        }

        manual[key] = role;
    }

    /// <summary>Removes an explicit assignment. Returns false if there was none.</summary>
    public bool ClearManual(PlayerKey key) => manual.Remove(key);

    public void ClearAllManual() => manual.Clear();

    /// <summary>
    /// Rebuilds the resolved roles. Explicit assignments always apply. With auto-assignment, the remaining members
    /// get the first free slot of their job's group, ordered by job priority (if enabled) and then by party list
    /// order, the order of <paramref name="members"/>.
    /// </summary>
    public void Resolve(IEnumerable<PartyEntry> members, ResolveOptions options)
    {
        Naming = options.Naming;
        resolved.Clear();
        jobCategories.Clear();
        holders.Clear();

        // Slots of the other naming scheme (after switching it) no longer exist.
        List<PlayerKey>? stale = null;
        foreach (var (key, role) in manual) {
            if (!role.Group().IsAvailable(Naming)) {
                (stale ??= []).Add(key);
            }
        }

        if (stale != null) {
            foreach (var key in stale) {
                manual.Remove(key);
            }
        }

        foreach (var (key, role) in manual) {
            resolved[key] = role;
        }

        var present = new List<PartyEntry>();
        foreach (var member in members) {
            if (member.Key.IsValid && !jobCategories.ContainsKey(member.Key)) {
                jobCategories[member.Key] = member.Category;
                present.Add(member);
            }
        }

        // Only explicit assignments of people who are actually here block a slot.
        foreach (var member in present) {
            if (manual.TryGetValue(member.Key, out var role)) {
                holders[role] = member.Key;
            }
        }

        if (options.AutoAssign) {
            AutoAssign(present, options.UseJobPriority);
        }

        NumberedTanks = false;
        foreach (var role in holders.Keys) {
            if (role is >= RoleId.T3 and <= RoleId.T6) {
                NumberedTanks = true;
                break;
            }
        }
    }

    private void AutoAssign(List<PartyEntry> present, bool useJobPriority)
    {
        var pending = new List<(PartyEntry Member, RoleGroup Group, int Tier, int Order)>();
        for (var i = 0; i < present.Count; i++) {
            var member = present[i];
            if (manual.ContainsKey(member.Key)) {
                continue;
            }

            var group = member.Category.GroupFor(Naming);
            if (group == RoleGroup.None) {
                continue;
            }

            var tier = useJobPriority ? JobPriority.Tier(group, member.Category, member.JobId) : 0;
            pending.Add((member, group, tier, i));
        }

        // Stable: priority first, then party list order.
        pending.Sort(static (a, b) => a.Tier != b.Tier ? a.Tier.CompareTo(b.Tier) : a.Order.CompareTo(b.Order));

        foreach (var (member, group, _, _) in pending) {
            foreach (var slot in group.Slots()) {
                if (holders.TryAdd(slot, member.Key)) {
                    resolved[member.Key] = slot;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// What a role menu should offer for a player, or null for someone without a combat role. Labels are the ones
    /// the slots would show after picking them, so with two tanks a third tank slot reads "T3" and picking it
    /// turns MT/OT into T1/T2. <paramref name="jobHint"/> is the role of the player's job as seen elsewhere, for
    /// players whose job is not known here (e.g. in a cross-world party outside an instance).
    /// </summary>
    public RoleMenu? BuildMenu(PlayerKey key, RoleCategory jobHint = RoleCategory.None)
    {
        var own = MenuGroup(key, jobHint);
        if (own == RoleGroup.None) {
            return null;
        }

        var current = GetRole(key);
        var others = new List<RoleGroupChoices>();
        foreach (var group in RoleExtensions.Groups(Naming)) {
            if (group != own) {
                others.Add(BuildChoices(key, group, current));
            }
        }

        return new RoleMenu(BuildChoices(key, own, current), IsManual(key), others);
    }

    /// <summary>Whether <see cref="BuildMenu"/> offers a menu for the player, without building it.</summary>
    public bool HasMenu(PlayerKey key, RoleCategory jobHint = RoleCategory.None) =>
        MenuGroup(key, jobHint) != RoleGroup.None;

    private RoleGroup MenuGroup(PlayerKey key, RoleCategory jobHint)
    {
        var own = GetCurrentGroup(key);
        return own != RoleGroup.None ? own : jobHint.GroupFor(Naming);
    }

    private RoleGroupChoices BuildChoices(PlayerKey key, RoleGroup group, RoleId current)
    {
        var otherNumberedTank = false;
        if (group == RoleGroup.Tank) {
            foreach (var (role, holder) in holders) {
                if (role is >= RoleId.T3 and <= RoleId.T6 && holder != key) {
                    otherNumberedTank = true;
                    break;
                }
            }
        }

        var slots = group.Slots();
        var choices = new List<RoleChoice>(slots.Length);
        foreach (var slot in slots) {
            var numbered = otherNumberedTank || slot is >= RoleId.T3 and <= RoleId.T6;
            choices.Add(new RoleChoice(slot, slot.Label(Naming, numbered), slot == current));
        }

        return new RoleGroupChoices(group, choices);
    }
}
