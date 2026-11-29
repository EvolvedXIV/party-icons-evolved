namespace PartyIconsEvolved.Roles;

/// <summary>
/// Which jobs are preferred for the first slots of their group when roles are filled in automatically. A lower
/// tier goes first; players in the same tier keep party list order. This reflects the current meta and is
/// meant to be edited when it changes.
/// </summary>
internal static class JobPriority
{
    // ClassJob row ids. Base classes count as their job.
    private const uint Marauder = 3;
    private const uint Archer = 5;
    private const uint Conjurer = 6;
    private const uint Warrior = 21;
    private const uint Bard = 23;
    private const uint WhiteMage = 24;
    private const uint Machinist = 31;
    private const uint Astrologian = 33;
    private const uint Dancer = 38;

    public static int Tier(RoleGroup group, RoleCategory category, uint jobId) => group switch
    {
        // Warrior is the usual main tank next to any other tank.
        RoleGroup.Tank => jobId is Warrior or Marauder ? 0 : 1,

        // Regen healers take H1, shield healers (Scholar, Sage) H2.
        RoleGroup.Healer => jobId is WhiteMage or Astrologian or Conjurer ? 0 : 1,

        // Physical ranged before magic ranged.
        RoleGroup.Ranged => IsPhysicalRanged(jobId) ? 0 : 1,

        // Eastern labels number melee first, then physical ranged, then magic ranged.
        RoleGroup.Dps => category switch
        {
            RoleCategory.Melee => 0,
            RoleCategory.Ranged when IsPhysicalRanged(jobId) => 1,
            _ => 2,
        },

        _ => 0,
    };

    private static bool IsPhysicalRanged(uint jobId) => jobId is Bard or Machinist or Dancer or Archer;
}
