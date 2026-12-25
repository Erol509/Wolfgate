#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Surgery;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Interaction;
using Content.Server.Research.Systems;
using Content.Shared.Research.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Surgery;

/// <summary>The operating computer tracks the operating table's patient, and research unlocks operations.</summary>
[TestFixture]
[TestOf(typeof(OperatingComputerSystem))]
public sealed class OperatingComputerTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task ComputerTracksTablePatient()
    {
        var map = await CreateTestMap();
        EntityUid computer = default;
        EntityUid table = default;
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            table = SEntMan.SpawnAttachedTo("OperatingTable", map.GridCoords);
            var computerCoords = map.GridCoords.Offset(new System.Numerics.Vector2(1, 0));
            computer = SEntMan.SpawnAttachedTo("WGOperatingComputer", computerCoords);
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(patient, null, table), Is.True,
                "The test patient should buckle to the operating table.");

            var scalpel = SEntMan.SpawnAttachedTo("Scalpel", map.GridCoords);
            var used = new InteractUsingEvent(patient, scalpel, computer,
                SEntMan.GetComponent<TransformComponent>(computer).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(computer, used);
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<OperatingComputerComponent>(computer);
            Assert.That(component.Table, Is.EqualTo(table), "The computer should find the adjacent table.");
            Assert.That(component.Patient, Is.EqualTo(patient), "The computer should track the table's occupant.");
        });
    }

    [Test]
    public async Task ResearchUnlocksOperation()
    {
        var map = await CreateTestMap();
        EntityUid database = default;

        await Server.WaitAssertion(() =>
        {
            database = SEntMan.SpawnAttachedTo("Wrench", map.GridCoords);
            SEntMan.EnsureComponent<TechnologyDatabaseComponent>(database);
            SEntMan.System<ResearchSystem>().AddTechnology(database, "WGAdvancedSurgery");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SurgicalOperationSystem>().IsUnlocked("WGImplantRemoval"), Is.True,
                "Researching WGAdvancedSurgery should unlock implant removal.");
            Assert.That(SEntMan.System<SurgicalOperationSystem>().IsUnlocked("WGMendSkin"), Is.True,
                "An operation without a research lock stays available.");
        });
    }
}
