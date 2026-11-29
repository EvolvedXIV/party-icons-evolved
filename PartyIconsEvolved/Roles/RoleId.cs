using System;
using PartyIconsEvolved.Configuration;

namespace PartyIconsEvolved.Roles;

/// <summary>A raid-plan position (slot).</summary>
public enum RoleId
{
    None = 0,

    // Tanks: shown as MT/OT, or T1-T6 once a third tank slot is in use.
    MT,
    OT,
    T3,
    T4,
    T5,
    T6,

    H1,
    H2,
    H3,
    H4,
    H5,
    H6,

    // Western labels: melee and ranged have slots of their own.
    M1,
    M2,
    M3,
    M4,
    M5,
    M6,
    R1,
    R2,
    R3,
    R4,
    R5,
    R6,

    // Eastern labels: all DPS share one set of slots.
    D1,
    D2,
    D3,
    D4,
    D5,
    D6,
    D7,
}

/// <summary>The role of a job, which is also what decides the colour of an indicator.</summary>
public enum RoleCategory
{
    None = 0,
    Tank,
    Healer,
    Melee,
    Ranged,
}

/// <summary>A set of slots that players of one role are placed in.</summary>
public enum RoleGroup
{
    None = 0,
    Tank,
    Healer,
    Melee,
    Ranged,

    /// <summary>Melee and ranged together, used with Eastern labels.</summary>
    Dps,
}

/// <summary>
/// The indicator as it is shown: a label such as "MT" or "D3", and the role whose colour it is drawn in.
/// </summary>
public readonly record struct RoleIndicator(string Label, RoleCategory Color)
{
    public static readonly RoleIndicator None = new(string.Empty, RoleCategory.None);

    public bool IsNone => string.IsNullOrEmpty(Label);
}

public static class RoleExtensions
{
    public static readonly RoleCategory[] AllCategories =
        [RoleCategory.Tank, RoleCategory.Healer, RoleCategory.Melee, RoleCategory.Ranged];

    private static readonly RoleId[] TankSlots = [RoleId.MT, RoleId.OT, RoleId.T3, RoleId.T4, RoleId.T5, RoleId.T6];
    private static readonly RoleId[] HealerSlots = [RoleId.H1, RoleId.H2, RoleId.H3, RoleId.H4, RoleId.H5, RoleId.H6];
    private static readonly RoleId[] MeleeSlots = [RoleId.M1, RoleId.M2, RoleId.M3, RoleId.M4, RoleId.M5, RoleId.M6];
    private static readonly RoleId[] RangedSlots = [RoleId.R1, RoleId.R2, RoleId.R3, RoleId.R4, RoleId.R5, RoleId.R6];

    private static readonly RoleId[] DpsSlots =
        [RoleId.D1, RoleId.D2, RoleId.D3, RoleId.D4, RoleId.D5, RoleId.D6, RoleId.D7];

    private static readonly RoleGroup[] WesternGroups =
        [RoleGroup.Tank, RoleGroup.Healer, RoleGroup.Melee, RoleGroup.Ranged];

    private static readonly RoleGroup[] EasternGroups = [RoleGroup.Tank, RoleGroup.Healer, RoleGroup.Dps];

    public static RoleGroup Group(this RoleId role) => role switch
    {
        >= RoleId.MT and <= RoleId.T6 => RoleGroup.Tank,
        >= RoleId.H1 and <= RoleId.H6 => RoleGroup.Healer,
        >= RoleId.M1 and <= RoleId.M6 => RoleGroup.Melee,
        >= RoleId.R1 and <= RoleId.R6 => RoleGroup.Ranged,
        >= RoleId.D1 and <= RoleId.D7 => RoleGroup.Dps,
        _ => RoleGroup.None,
    };

    /// <summary>The position of a slot within its group, starting at 1.</summary>
    public static int SlotNumber(this RoleId role)
    {
        var group = role.Group();
        return group == RoleGroup.None ? 0 : role - group.Slots()[0] + 1;
    }

    /// <summary>The slots of a group, in order.</summary>
    public static ReadOnlySpan<RoleId> Slots(this RoleGroup group) => group switch
    {
        RoleGroup.Tank => TankSlots,
        RoleGroup.Healer => HealerSlots,
        RoleGroup.Melee => MeleeSlots,
        RoleGroup.Ranged => RangedSlots,
        RoleGroup.Dps => DpsSlots,
        _ => [],
    };

    /// <summary>The groups in use with a naming scheme, in raid-plan order.</summary>
    public static ReadOnlySpan<RoleGroup> Groups(RoleNaming naming) =>
        naming == RoleNaming.Eastern ? EasternGroups : WesternGroups;

    public static bool IsAvailable(this RoleGroup group, RoleNaming naming) => group switch
    {
        RoleGroup.Tank or RoleGroup.Healer => true,
        RoleGroup.Melee or RoleGroup.Ranged => naming == RoleNaming.Western,
        RoleGroup.Dps => naming == RoleNaming.Eastern,
        _ => false,
    };

    /// <summary>The group a job of this role is placed in.</summary>
    public static RoleGroup GroupFor(this RoleCategory category, RoleNaming naming) => category switch
    {
        RoleCategory.Tank => RoleGroup.Tank,
        RoleCategory.Healer => RoleGroup.Healer,
        RoleCategory.Melee => naming == RoleNaming.Eastern ? RoleGroup.Dps : RoleGroup.Melee,
        RoleCategory.Ranged => naming == RoleNaming.Eastern ? RoleGroup.Dps : RoleGroup.Ranged,
        _ => RoleGroup.None,
    };

    public static string DisplayName(this RoleGroup group) => group switch
    {
        RoleGroup.Tank => "Tank",
        RoleGroup.Healer => "Healer",
        RoleGroup.Melee => "Melee",
        RoleGroup.Ranged => "Ranged",
        RoleGroup.Dps => "DPS",
        _ => "None",
    };

    /// <summary>
    /// The text shown for a slot. Tanks read MT/OT (MT/ST with Eastern labels) unless
    /// <paramref name="numberedTanks"/> is set, which is the case once a third tank slot is in use; they then read
    /// T1 to T6.
    /// </summary>
    public static string Label(this RoleId role, RoleNaming naming, bool numberedTanks)
    {
        switch (role) {
            case RoleId.None:
                return string.Empty;
            case RoleId.MT:
                return numberedTanks ? "T1" : "MT";
            case RoleId.OT:
                return numberedTanks ? "T2" : naming == RoleNaming.Eastern ? "ST" : "OT";
            default:
                return role.ToString();
        }
    }

    /// <summary>
    /// The role whose colour an indicator for this slot is drawn in. DPS slots, shared by melee and ranged, take
    /// the colour of the player's job.
    /// </summary>
    public static RoleCategory ColorCategory(this RoleId role, RoleCategory jobCategory) => role.Group() switch
    {
        RoleGroup.Tank => RoleCategory.Tank,
        RoleGroup.Healer => RoleCategory.Healer,
        RoleGroup.Melee => RoleCategory.Melee,
        RoleGroup.Ranged => RoleCategory.Ranged,
        RoleGroup.Dps => jobCategory == RoleCategory.Ranged ? RoleCategory.Ranged : RoleCategory.Melee,
        _ => RoleCategory.None,
    };

    /// <summary>The colour a group is shown in on menus; DPS slots, shared by melee and ranged, use melee's.</summary>
    public static RoleCategory MenuColor(this RoleGroup group) => group switch
    {
        RoleGroup.Tank => RoleCategory.Tank,
        RoleGroup.Healer => RoleCategory.Healer,
        RoleGroup.Ranged => RoleCategory.Ranged,
        RoleGroup.None => RoleCategory.None,
        _ => RoleCategory.Melee,
    };

    /// <summary>The game UI colour (UIColor row) used by default, identical to xivPartyIcons.</summary>
    public static ushort DefaultUiColor(this RoleCategory category) => category switch
    {
        RoleCategory.Tank => 37,
        RoleCategory.Healer => 42,
        RoleCategory.Melee => 524,
        RoleCategory.Ranged => 32,
        _ => 2,
    };

    public static string DisplayName(this RoleCategory category) => category switch
    {
        RoleCategory.Tank => "Tank",
        RoleCategory.Healer => "Healer",
        RoleCategory.Melee => "Melee",
        RoleCategory.Ranged => "Ranged",
        _ => "None",
    };

    /// <summary>
    /// Parses a chat message that consists of nothing but a slot, e.g. "M1" or " ot ". Tanks are accepted as MT,
    /// OT, ST and T1-T6 with either naming scheme; DPS as M1-M6 and R1-R6 with Western labels and D1-D7 with
    /// Eastern ones.
    /// </summary>
    public static bool TryParseRole(ReadOnlySpan<char> text, RoleNaming naming, out RoleId role)
    {
        role = RoleId.None;
        text = text.Trim();
        if (text.Length != 2) {
            return false;
        }

        var letter = char.ToUpperInvariant(text[0]);
        var second = char.ToUpperInvariant(text[1]);

        if (letter == 'M' && second == 'T') {
            role = RoleId.MT;
        }
        else if ((letter == 'O' || letter == 'S') && second == 'T') {
            role = RoleId.OT;
        }
        else if (second is >= '1' and <= '9') {
            var number = second - '0';
            var group = letter switch
            {
                'T' => RoleGroup.Tank,
                'H' => RoleGroup.Healer,
                'M' => RoleGroup.Melee,
                'R' => RoleGroup.Ranged,
                'D' => RoleGroup.Dps,
                _ => RoleGroup.None,
            };

            if (group.IsAvailable(naming)) {
                var slots = group.Slots();
                if (number <= slots.Length) {
                    role = slots[number - 1];
                }
            }
        }

        return role != RoleId.None;
    }
}
