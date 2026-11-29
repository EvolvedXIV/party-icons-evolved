using System.Linq;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Game;
using PartyIconsEvolved.Roles;
using Xunit;

namespace PartyIconsEvolved.Tests;

public class RoleAssignmentsTests
{
    // ClassJob row ids.
    private const uint PLD = 19, WAR = 21, DRK = 32, GNB = 37;
    private const uint WHM = 24, SCH = 28, AST = 33, SGE = 40;
    private const uint MNK = 20, DRG = 22, NIN = 30, SAM = 34, RPR = 39, VPR = 41;
    private const uint BRD = 23, MCH = 31, DNC = 38, BLM = 25, SMN = 27, RDM = 35, PCT = 42;

    private static readonly ResolveOptions Auto = new();
    private static readonly ResolveOptions Eastern = new(Naming: RoleNaming.Eastern);

    private static PlayerKey Player(string name) => new(name, 1);

    private static PartyEntry[] Party(params (string Name, RoleCategory Category)[] members) =>
        members.Select(m => new PartyEntry(Player(m.Name), m.Category)).ToArray();

    private static PartyEntry[] Jobs(params (string Name, uint Job)[] members) =>
        members.Select(m => new PartyEntry(Player(m.Name), CategoryOf(m.Job), m.Job)).ToArray();

    private static RoleCategory CategoryOf(uint job) => job switch
    {
        PLD or WAR or DRK or GNB => RoleCategory.Tank,
        WHM or SCH or AST or SGE => RoleCategory.Healer,
        MNK or DRG or NIN or SAM or RPR or VPR => RoleCategory.Melee,
        _ => RoleCategory.Ranged,
    };

    private static readonly PartyEntry[] StandardParty = Party(
        ("Tank A", RoleCategory.Tank),
        ("Healer A", RoleCategory.Healer),
        ("Melee A", RoleCategory.Melee),
        ("Ranged A", RoleCategory.Ranged),
        ("Tank B", RoleCategory.Tank),
        ("Healer B", RoleCategory.Healer),
        ("Melee B", RoleCategory.Melee),
        ("Ranged B", RoleCategory.Ranged));

    private static RoleAssignments Resolved(PartyEntry[] party, ResolveOptions options)
    {
        var roles = new RoleAssignments();
        roles.Resolve(party, options);
        return roles;
    }

    private static string LabelOf(RoleAssignments roles, string name) => roles.GetIndicator(Player(name)).Label;

    [Fact]
    public void AutoAssignsByJobInPartyOrder()
    {
        var roles = Resolved(StandardParty, Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Tank A")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Tank B")));
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Healer A")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("Healer B")));
        Assert.Equal(RoleId.M1, roles.GetRole(Player("Melee A")));
        Assert.Equal(RoleId.M2, roles.GetRole(Player("Melee B")));
        Assert.Equal(RoleId.R1, roles.GetRole(Player("Ranged A")));
        Assert.Equal(RoleId.R2, roles.GetRole(Player("Ranged B")));
        Assert.False(roles.IsManual(Player("Tank A")));
        Assert.Equal("MT", LabelOf(roles, "Tank A"));
        Assert.Equal("OT", LabelOf(roles, "Tank B"));
    }

    [Fact]
    public void NothingIsAssignedWithoutAutoAssign()
    {
        var roles = Resolved(StandardParty, new ResolveOptions(AutoAssign: false));

        Assert.All(StandardParty, member => Assert.False(roles.TryGetRole(member.Key, out _)));
    }

    [Fact]
    public void MeleeAndRangedNoLongerSpillIntoEachOther()
    {
        var roles = Resolved(
            Party(
                ("Melee A", RoleCategory.Melee),
                ("Melee B", RoleCategory.Melee),
                ("Melee C", RoleCategory.Melee),
                ("Ranged A", RoleCategory.Ranged)),
            Auto);

        Assert.Equal(RoleId.M1, roles.GetRole(Player("Melee A")));
        Assert.Equal(RoleId.M2, roles.GetRole(Player("Melee B")));
        Assert.Equal(RoleId.M3, roles.GetRole(Player("Melee C")));
        Assert.Equal(RoleId.R1, roles.GetRole(Player("Ranged A")));
    }

    [Fact]
    public void EachRoleHasSixSlots()
    {
        var party = Enumerable.Range(1, 8).Select(i => ($"Melee {i}", RoleCategory.Melee)).ToArray();
        var roles = Resolved(Party(party), Auto);

        for (var i = 1; i <= 6; i++) {
            Assert.Equal(RoleId.M1 + (i - 1), roles.GetRole(Player($"Melee {i}")));
        }

        Assert.False(roles.TryGetRole(Player("Melee 7"), out _));
        Assert.False(roles.TryGetRole(Player("Melee 8"), out _));
    }

    [Fact]
    public void MembersWithoutACombatJobGetNoRole()
    {
        var roles = Resolved(Party(("Crafter", RoleCategory.None), ("Tank A", RoleCategory.Tank)), Auto);

        Assert.False(roles.TryGetRole(Player("Crafter"), out _));
        Assert.Equal(RoleId.MT, roles.GetRole(Player("Tank A")));
        Assert.Null(roles.BuildMenu(Player("Crafter")));
        Assert.False(roles.HasMenu(Player("Crafter")));
        Assert.True(roles.HasMenu(Player("Tank A")));
    }

    [Fact]
    public void JobHintOffersAMenuToSomeoneNotInTheParty()
    {
        var roles = Resolved(Party(("Tank A", RoleCategory.Tank)), Auto);

        Assert.False(roles.HasMenu(Player("Stranger")));
        Assert.True(roles.HasMenu(Player("Stranger"), RoleCategory.Healer));
        Assert.Equal(RoleGroup.Healer, roles.BuildMenu(Player("Stranger"), RoleCategory.Healer)!.Own.Group);
    }

    [Fact]
    public void WarriorIsMainTankWhereverTheyAreListed()
    {
        var roles = Resolved(Jobs(("Paladin", PLD), ("Warrior", WAR)), Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Warrior")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Paladin")));
    }

    [Fact]
    public void OtherTanksKeepPartyListOrder()
    {
        var roles = Resolved(Jobs(("Gunbreaker", GNB), ("Paladin", PLD)), Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Gunbreaker")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Paladin")));
    }

    [Fact]
    public void RegenHealerIsH1()
    {
        var roles = Resolved(Jobs(("Sage", SGE), ("White Mage", WHM)), Auto);

        Assert.Equal(RoleId.H1, roles.GetRole(Player("White Mage")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("Sage")));

        roles = Resolved(Jobs(("Scholar", SCH), ("Astrologian", AST)), Auto);
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Astrologian")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("Scholar")));
    }

    [Fact]
    public void TwoHealersOfTheSameKindKeepPartyListOrder()
    {
        var roles = Resolved(Jobs(("Scholar", SCH), ("Sage", SGE)), Auto);
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Scholar")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("Sage")));

        roles = Resolved(Jobs(("Astrologian", AST), ("White Mage", WHM)), Auto);
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Astrologian")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("White Mage")));
    }

    [Fact]
    public void PhysicalRangedComeBeforeMagicRanged()
    {
        var roles = Resolved(Jobs(("Pictomancer", PCT), ("Machinist", MCH)), Auto);

        Assert.Equal(RoleId.R1, roles.GetRole(Player("Machinist")));
        Assert.Equal(RoleId.R2, roles.GetRole(Player("Pictomancer")));
    }

    [Fact]
    public void JobPriorityCanBeTurnedOff()
    {
        var roles = Resolved(
            Jobs(("Paladin", PLD), ("Warrior", WAR), ("Sage", SGE), ("White Mage", WHM)),
            new ResolveOptions(UseJobPriority: false));

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Paladin")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Warrior")));
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Sage")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("White Mage")));
    }

    [Fact]
    public void AllianceParties()
    {
        var party = Jobs(
            ("GNB", GNB), ("SCH", SCH), ("AST", AST), ("VPR", VPR),
            ("SAM", SAM), ("RPR", RPR), ("PCT", PCT), ("MCH", MCH));
        var roles = Resolved(party, Auto);

        Assert.Equal(
            ["MT", "H2", "H1", "M1", "M2", "M3", "R2", "R1"],
            party.Select(m => roles.GetIndicator(m.Key).Label));

        party = Jobs(
            ("PLD", PLD), ("WHM", WHM), ("SGE", SGE), ("MNK", MNK),
            ("BLM", BLM), ("RDM", RDM), ("BRD", BRD), ("DNC", DNC));
        roles = Resolved(party, Auto);

        Assert.Equal(
            ["MT", "H1", "H2", "M1", "R3", "R4", "R1", "R2"],
            party.Select(m => roles.GetIndicator(m.Key).Label));
    }

    [Fact]
    public void EasternLabelsNumberMeleeThenPhysicalThenMagicRanged()
    {
        var party = Jobs(
            ("GNB", GNB), ("SCH", SCH), ("AST", AST), ("VPR", VPR),
            ("SAM", SAM), ("RPR", RPR), ("PCT", PCT), ("MCH", MCH));
        var roles = Resolved(party, Eastern);

        Assert.Equal(
            ["MT", "H2", "H1", "D1", "D2", "D3", "D5", "D4"],
            party.Select(m => roles.GetIndicator(m.Key).Label));

        party = Jobs(
            ("PLD", PLD), ("WAR", WAR), ("SGE", SGE), ("WHM", WHM),
            ("SMN", SMN), ("DRG", DRG), ("MCH", MCH), ("NIN", NIN));
        roles = Resolved(party, Eastern);

        Assert.Equal(
            ["ST", "MT", "H2", "H1", "D4", "D1", "D3", "D2"],
            party.Select(m => roles.GetIndicator(m.Key).Label));
    }

    [Fact]
    public void EasternDpsSlotsAreColouredByJob()
    {
        var roles = Resolved(Jobs(("DRG", DRG), ("BRD", BRD)), Eastern);

        Assert.Equal(new RoleIndicator("D1", RoleCategory.Melee), roles.GetIndicator(Player("DRG")));
        Assert.Equal(new RoleIndicator("D2", RoleCategory.Ranged), roles.GetIndicator(Player("BRD")));
    }

    [Fact]
    public void ATankPartyOfThreeIsNumbered()
    {
        var roles = Resolved(Jobs(("PLD", PLD), ("WAR", WAR), ("DRK", DRK), ("WHM", WHM)), Auto);

        Assert.True(roles.NumberedTanks);
        Assert.Equal("T1", LabelOf(roles, "WAR"));
        Assert.Equal("T2", LabelOf(roles, "PLD"));
        Assert.Equal("T3", LabelOf(roles, "DRK"));
        Assert.Equal("H1", LabelOf(roles, "WHM"));

        // Back to MT/OT once the third tank is gone.
        roles.Resolve(Jobs(("PLD", PLD), ("WAR", WAR), ("WHM", WHM)), Auto);
        Assert.False(roles.NumberedTanks);
        Assert.Equal("MT", LabelOf(roles, "WAR"));
        Assert.Equal("OT", LabelOf(roles, "PLD"));
    }

    [Fact]
    public void ManualAssignmentWinsAndOthersMoveOutOfTheWay()
    {
        var roles = Resolved(StandardParty, Auto);

        // The second melee on the list calls M1.
        roles.SetManual(Player("Melee B"), RoleId.M1);
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.M1, roles.GetRole(Player("Melee B")));
        Assert.True(roles.IsManual(Player("Melee B")));
        Assert.Equal(RoleId.M2, roles.GetRole(Player("Melee A")));
        Assert.False(roles.IsManual(Player("Melee A")));
    }

    [Fact]
    public void ChangingRoleByHandMovesThePlayerToThatRole()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Ranged A"), RoleId.MT);
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Ranged A")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Tank A")));
        Assert.Equal(RoleId.T3, roles.GetRole(Player("Tank B")));
        Assert.Equal(RoleGroup.Tank, roles.GetCurrentGroup(Player("Ranged A")));
        Assert.Equal(new RoleIndicator("T1", RoleCategory.Tank), roles.GetIndicator(Player("Ranged A")));
        Assert.Equal(RoleId.R1, roles.GetRole(Player("Ranged B")));
    }

    [Fact]
    public void TheCurrentGroupFollowsTheJobUntilChangedByHand()
    {
        var roles = Resolved(StandardParty, Auto);
        Assert.Equal(RoleGroup.Healer, roles.GetCurrentGroup(Player("Healer A")));
        Assert.Equal(RoleGroup.Ranged, roles.GetCurrentGroup(Player("Ranged A")));
        Assert.Equal(RoleGroup.None, roles.GetCurrentGroup(Player("Stranger")));

        roles.SetManual(Player("Healer A"), RoleId.R1);
        roles.Resolve(StandardParty, Auto);
        Assert.Equal(RoleGroup.Ranged, roles.GetCurrentGroup(Player("Healer A")));

        // Now a ranged player, they may move between ranged slots, e.g. from chat.
        roles.SetManual(Player("Healer A"), RoleId.R3);
        roles.Resolve(StandardParty, Auto);
        Assert.Equal(RoleId.R3, roles.GetRole(Player("Healer A")));

        roles.ClearManual(Player("Healer A"));
        roles.Resolve(StandardParty, Auto);
        Assert.Equal(RoleGroup.Healer, roles.GetCurrentGroup(Player("Healer A")));
        Assert.Equal(RoleId.H1, roles.GetRole(Player("Healer A")));
    }

    [Fact]
    public void WithEasternLabelsMeleeAndRangedShareOneGroup()
    {
        var roles = Resolved(StandardParty, Eastern);

        Assert.Equal(RoleGroup.Dps, roles.GetCurrentGroup(Player("Melee A")));
        Assert.Equal(RoleGroup.Dps, roles.GetCurrentGroup(Player("Ranged A")));
    }

    [Fact]
    public void TakingAManuallyHeldRoleSwapsTheTwoPlayers()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Healer A"), RoleId.H1);
        roles.Resolve(StandardParty, Auto);
        roles.SetManual(Player("Healer B"), RoleId.H2);
        roles.Resolve(StandardParty, Auto);

        roles.SetManual(Player("Healer B"), RoleId.H1);
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.H1, roles.GetRole(Player("Healer B")));
        Assert.Equal(RoleId.H2, roles.GetRole(Player("Healer A")));
    }

    [Fact]
    public void TakingAManuallyHeldSlotOfAnotherRoleSendsItsHolderBackToAutomatic()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Ranged A"), RoleId.R1);
        roles.Resolve(StandardParty, Auto);

        // A healer is moved into R1 with "Change Role"; the ranged player must not become a healer.
        roles.SetManual(Player("Healer A"), RoleId.R1);
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.R1, roles.GetRole(Player("Healer A")));
        Assert.False(roles.IsManual(Player("Ranged A")));
        Assert.Equal(RoleGroup.Ranged, roles.GetRole(Player("Ranged A")).Group());
    }

    [Fact]
    public void RolesAreNeverDuplicatedWithinTheParty()
    {
        var roles = Resolved(StandardParty, Auto);

        roles.SetManual(Player("Tank B"), RoleId.MT);
        roles.Resolve(StandardParty, Auto);
        roles.SetManual(Player("Ranged B"), RoleId.M1);
        roles.Resolve(StandardParty, Auto);
        roles.SetManual(Player("Melee A"), RoleId.R2);
        roles.Resolve(StandardParty, Auto);

        var assigned = StandardParty.Select(m => roles.GetRole(m.Key)).Where(r => r != RoleId.None).ToList();
        Assert.Equal(assigned.Count, assigned.Distinct().Count());
        Assert.Equal(8, assigned.Count);
    }

    [Fact]
    public void ClearingReturnsThePlayerToAutomatic()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Melee B"), RoleId.M1);
        roles.Resolve(StandardParty, Auto);

        Assert.True(roles.ClearManual(Player("Melee B")));
        Assert.False(roles.ClearManual(Player("Melee B")));
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.M1, roles.GetRole(Player("Melee A")));
        Assert.Equal(RoleId.M2, roles.GetRole(Player("Melee B")));
        Assert.False(roles.HasManual);
    }

    [Fact]
    public void SwitchingTheNamingSchemeDropsSlotsThatNoLongerExist()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Melee B"), RoleId.M1);
        roles.SetManual(Player("Healer B"), RoleId.H1);
        roles.Resolve(StandardParty, Eastern);

        Assert.False(roles.IsManual(Player("Melee B")));
        Assert.True(roles.IsManual(Player("Healer B")));
        Assert.Equal(RoleId.D1, roles.GetRole(Player("Melee A")));
        Assert.Equal(RoleId.D2, roles.GetRole(Player("Melee B")));
    }

    [Fact]
    public void SomeoneWhoLeftDoesNotBlockTheirOldSlot()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Gone"), RoleId.MT);
        roles.Resolve(StandardParty, Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Tank A")));
        Assert.Equal(RoleId.OT, roles.GetRole(Player("Tank B")));
    }

    [Fact]
    public void ManualAssignmentsStillShowWithAutoAssignOff()
    {
        var roles = new RoleAssignments();
        roles.SetManual(Player("Tank B"), RoleId.MT);
        roles.Resolve(StandardParty, new ResolveOptions(AutoAssign: false));

        Assert.Equal(RoleId.MT, roles.GetRole(Player("Tank B")));
        Assert.False(roles.TryGetRole(Player("Tank A"), out _));
    }

    [Fact]
    public void PlayersOnDifferentWorldsAreDistinct()
    {
        var roles = new RoleAssignments();
        roles.SetManual(new PlayerKey("Same Name", 1), RoleId.MT);
        roles.Resolve([], Auto);

        Assert.Equal(RoleId.MT, roles.GetRole(new PlayerKey("Same Name", 1)));
        Assert.Equal(RoleId.None, roles.GetRole(new PlayerKey("Same Name", 2)));
    }

    [Fact]
    public void TheMenuOffersTheOwnRoleFirstAndTheOthersUnderChangeRole()
    {
        var roles = Resolved(StandardParty, Auto);
        var menu = roles.BuildMenu(Player("Ranged A"));

        Assert.NotNull(menu);
        Assert.Equal(RoleGroup.Ranged, menu.Own.Group);
        Assert.Equal(["R1", "R2", "R3", "R4", "R5", "R6"], menu.Own.Choices.Select(c => c.Label));
        Assert.True(menu.Own.Choices[0].IsCurrent);
        Assert.False(menu.ShowAutomatic);
        Assert.Equal([RoleGroup.Tank, RoleGroup.Healer, RoleGroup.Melee], menu.Others.Select(g => g.Group));

        // Labels are the ones the slots would have after the pick: a third tank turns MT/OT into T1-T3.
        Assert.Equal(["MT", "OT", "T3", "T4", "T5", "T6"], menu.Others[0].Choices.Select(c => c.Label));

        roles.SetManual(Player("Ranged A"), RoleId.R2);
        roles.Resolve(StandardParty, Auto);
        Assert.True(roles.BuildMenu(Player("Ranged A"))!.ShowAutomatic);
    }

    [Fact]
    public void TheMenuWithEasternLabelsOffersSevenDpsSlots()
    {
        var roles = Resolved(StandardParty, Eastern);

        var dps = roles.BuildMenu(Player("Ranged A"));
        Assert.NotNull(dps);
        Assert.Equal(["D1", "D2", "D3", "D4", "D5", "D6", "D7"], dps.Own.Choices.Select(c => c.Label));
        Assert.Equal([RoleGroup.Tank, RoleGroup.Healer], dps.Others.Select(g => g.Group));

        var tank = roles.BuildMenu(Player("Tank A"));
        Assert.NotNull(tank);
        Assert.Equal(["MT", "ST", "T3", "T4", "T5", "T6"], tank.Own.Choices.Select(c => c.Label));
    }

    [Fact]
    public void TankLabelsInTheMenuStayNumberedWhileAThirdTankIsThere()
    {
        var roles = Resolved(Jobs(("WAR", WAR), ("PLD", PLD), ("DRK", DRK)), Auto);

        var menu = roles.BuildMenu(Player("WAR"));
        Assert.NotNull(menu);
        Assert.Equal(["T1", "T2", "T3", "T4", "T5", "T6"], menu.Own.Choices.Select(c => c.Label));

        // For the third tank, the labels show what happens if they leave the extra slots.
        var third = roles.BuildMenu(Player("DRK"));
        Assert.NotNull(third);
        Assert.Equal(["MT", "OT", "T3", "T4", "T5", "T6"], third.Own.Choices.Select(c => c.Label));
    }
}
