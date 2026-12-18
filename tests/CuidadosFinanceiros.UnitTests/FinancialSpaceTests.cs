using CuidadosFinanceiros.Domain.Spaces;

namespace CuidadosFinanceiros.UnitTests;

public sealed class FinancialSpaceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PersonalSpaceAllowsOnlyItsOwner()
    {
        var ownerId = Guid.NewGuid();
        var space = FinancialSpace.CreatePersonal(ownerId, Now);

        Assert.Equal(ownerId, space.PersonalOwnerId);
        Assert.Equal(SpaceKind.Personal, space.Kind);
        Assert.Equal("BRL", space.Currency);
        Assert.Equal("America/Sao_Paulo", space.TimeZone);
        Assert.Throws<InvalidOperationException>(() => SpaceMembership.Create(space, Guid.NewGuid(), SpaceRole.Owner, Now));
        Assert.Throws<InvalidOperationException>(() => SpaceMembership.Create(space, ownerId, SpaceRole.Editor, Now));
    }

    [Theory]
    [InlineData(SpaceRole.Owner, true, true)]
    [InlineData(SpaceRole.Editor, true, false)]
    [InlineData(SpaceRole.Reader, false, false)]
    public void ActiveMembershipGrantsOnlyItsRolePermissions(SpaceRole role, bool mayWrite, bool mayManageAccess)
    {
        var space = FinancialSpace.CreateFamily("Família", Now);
        var membership = SpaceMembership.Create(space, Guid.NewGuid(), role, Now);

        Assert.True(membership.Allows(SpacePermission.Read));
        Assert.Equal(mayWrite, membership.Allows(SpacePermission.Write));
        Assert.Equal(mayManageAccess, membership.Allows(SpacePermission.ManageAccess));
    }

    [Fact]
    public void RevocationDisablesPermissionsAndPreservesItsTimestamp()
    {
        var space = FinancialSpace.CreateFamily("Família", Now);
        var member = SpaceMembership.Create(space, Guid.NewGuid(), SpaceRole.Editor, Now);
        var owner = SpaceMembership.Create(space, Guid.NewGuid(), SpaceRole.Owner, Now);
        var revokedAt = Now.AddDays(1);

        member.Revoke(revokedAt);
        member.Revoke(revokedAt.AddHours(1));

        Assert.False(member.IsActive);
        Assert.Equal(revokedAt, member.RevokedAt);
        Assert.All(Enum.GetValues<SpacePermission>(), permission => Assert.False(member.Allows(permission)));
        Assert.Throws<InvalidOperationException>(() => owner.Revoke(revokedAt));
    }

    [Fact]
    public void RenameTrimsAndRejectsInvalidNames()
    {
        var space = FinancialSpace.CreatePersonal(Guid.NewGuid(), Now);
        space.Rename("  Casa  ");

        Assert.Equal("Casa", space.Name);
        Assert.Throws<ArgumentException>(() => space.Rename("  "));
        Assert.Throws<ArgumentException>(() => space.Rename(new string('a', FinancialSpace.MaxNameLength + 1)));
        Assert.Equal("Casa", space.Name);
    }
}
