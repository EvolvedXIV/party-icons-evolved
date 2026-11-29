using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Roles;
using Xunit;

namespace PartyIconsEvolved.Tests;

public class RoleParsingTests
{
    [Theory]
    [InlineData("MT", RoleId.MT)]
    [InlineData("OT", RoleId.OT)]
    [InlineData("ST", RoleId.OT)]
    [InlineData("t1", RoleId.MT)]
    [InlineData("T2", RoleId.OT)]
    [InlineData("T3", RoleId.T3)]
    [InlineData("T6", RoleId.T6)]
    [InlineData("H1", RoleId.H1)]
    [InlineData("H6", RoleId.H6)]
    [InlineData("M1", RoleId.M1)]
    [InlineData("M6", RoleId.M6)]
    [InlineData("R1", RoleId.R1)]
    [InlineData("R6", RoleId.R6)]
    [InlineData("m3", RoleId.M3)]
    [InlineData("  r2 ", RoleId.R2)]
    public void WesternSlotsAreRecognised(string message, RoleId expected)
    {
        Assert.True(RoleExtensions.TryParseRole(message, RoleNaming.Western, out var role));
        Assert.Equal(expected, role);
    }

    [Theory]
    [InlineData("MT", RoleId.MT)]
    [InlineData("ST", RoleId.OT)]
    [InlineData("OT", RoleId.OT)]
    [InlineData("T4", RoleId.T4)]
    [InlineData("H2", RoleId.H2)]
    [InlineData("D1", RoleId.D1)]
    [InlineData("d7", RoleId.D7)]
    public void EasternSlotsAreRecognised(string message, RoleId expected)
    {
        Assert.True(RoleExtensions.TryParseRole(message, RoleNaming.Eastern, out var role));
        Assert.Equal(expected, role);
    }

    [Theory]
    [InlineData("D1", RoleNaming.Western)]
    [InlineData("M1", RoleNaming.Eastern)]
    [InlineData("R2", RoleNaming.Eastern)]
    [InlineData("M7", RoleNaming.Western)]
    [InlineData("H7", RoleNaming.Western)]
    [InlineData("T7", RoleNaming.Western)]
    [InlineData("D8", RoleNaming.Eastern)]
    [InlineData("T0", RoleNaming.Western)]
    public void SlotsThatDoNotExistAreIgnored(string message, RoleNaming naming)
    {
        Assert.False(RoleExtensions.TryParseRole(message, naming, out var role));
        Assert.Equal(RoleId.None, role);
    }

    [Theory]
    [InlineData("")]
    [InlineData("M")]
    [InlineData("M1?")]
    [InlineData("I'm M1")]
    [InlineData("M1 M2")]
    [InlineData("M 1")]
    [InlineData("MT pulls")]
    [InlineData("mt/ot")]
    public void AnythingElseIsIgnored(string message)
    {
        Assert.False(RoleExtensions.TryParseRole(message, RoleNaming.Western, out var role));
        Assert.Equal(RoleId.None, role);
    }

    [Fact]
    public void LabelsFollowTheNamingScheme()
    {
        Assert.Equal("OT", RoleId.OT.Label(RoleNaming.Western, numberedTanks: false));
        Assert.Equal("ST", RoleId.OT.Label(RoleNaming.Eastern, numberedTanks: false));
        Assert.Equal("MT", RoleId.MT.Label(RoleNaming.Eastern, numberedTanks: false));
        Assert.Equal("R2", RoleId.R2.Label(RoleNaming.Western, numberedTanks: false));
        Assert.Equal("D4", RoleId.D4.Label(RoleNaming.Eastern, numberedTanks: false));
        Assert.Equal(string.Empty, RoleId.None.Label(RoleNaming.Western, numberedTanks: false));
    }

    [Fact]
    public void NumberedTanksReadT1ToT6()
    {
        foreach (var naming in new[] { RoleNaming.Western, RoleNaming.Eastern }) {
            Assert.Equal("T1", RoleId.MT.Label(naming, numberedTanks: true));
            Assert.Equal("T2", RoleId.OT.Label(naming, numberedTanks: true));
            Assert.Equal("T3", RoleId.T3.Label(naming, numberedTanks: true));
            Assert.Equal("T6", RoleId.T6.Label(naming, numberedTanks: true));
        }
    }

    [Fact]
    public void EveryLabelParsesBackToItsSlot()
    {
        foreach (var naming in new[] { RoleNaming.Western, RoleNaming.Eastern }) {
            foreach (var group in RoleExtensions.Groups(naming)) {
                foreach (var slot in group.Slots()) {
                    foreach (var numbered in new[] { false, true }) {
                        Assert.True(RoleExtensions.TryParseRole(slot.Label(naming, numbered), naming, out var parsed));
                        Assert.Equal(slot, parsed);
                    }
                }
            }
        }
    }

    [Fact]
    public void EveryGroupHasTheRightNumberOfSlots()
    {
        Assert.Equal(6, RoleGroup.Tank.Slots().Length);
        Assert.Equal(6, RoleGroup.Healer.Slots().Length);
        Assert.Equal(6, RoleGroup.Melee.Slots().Length);
        Assert.Equal(6, RoleGroup.Ranged.Slots().Length);
        Assert.Equal(7, RoleGroup.Dps.Slots().Length);

        foreach (var group in new[] { RoleGroup.Tank, RoleGroup.Healer, RoleGroup.Melee, RoleGroup.Ranged, RoleGroup.Dps }) {
            var number = 1;
            foreach (var slot in group.Slots()) {
                Assert.Equal(group, slot.Group());
                Assert.Equal(number++, slot.SlotNumber());
            }
        }
    }
}
