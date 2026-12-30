// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Client._GraveShift.Lobby;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Goobstation.Client._GraveShift.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.Lobby;

/// <summary>
/// The note in the character editor under a job that the coming map does not have.
/// </summary>
[TestOf(typeof(JobMapNoteSystem))]
public sealed class JobMapNoteTest : GameTest
{
    private const string Job = "ChiefEngineer";
    private const string WithoutJob = "Hike";
    private const string WithJob = "Saltern";

    // The server looks for a change once a second.
    private const int Ticks = 60;

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private JobMapNoteSystem _notes = default!;

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    [Test]
    [Description("The character editor marks a job that the chosen map lacks, names the maps without it while none is chosen, and follows a new choice without being reopened.")]
    public async Task EditorMarksJobsTheMapLacks()
    {
        HumanoidProfileEditor editor = null;
        await Client.WaitPost(() =>
        {
            var setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            editor = Descendants(setup).OfType<HumanoidProfileEditor>().Single();
        });

        List<string> Notes() => Descendants(editor).OfType<JobMapNoteLabel>()
            .Where(label => label.Job == Job)
            .Select(label => label.Note)
            .Distinct()
            .ToList();

        await OverrideCVar(Side.Server, CCVars.GameMap, WithoutJob);
        await RunTicksSync(Ticks);
        await Client.WaitAssertion(() => Assert.That(Notes(),
            Is.EqualTo(new[] { _loc.GetString("lobby-job-note-map", ("map", "Hike Habitat")) })));

        await OverrideCVar(Side.Server, CCVars.GameMap, WithJob);
        await RunTicksSync(Ticks);
        await Client.WaitAssertion(() => Assert.That(Notes(), Is.Empty));

        await OverrideCVar(Side.Server, CCVars.GameMap, string.Empty);
        await RunTicksSync(Ticks);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_notes.Maps.Select(map => map.Name), Does.Contain("Hike Habitat").And.Contain("Saltern"));
            Assert.That(Notes(), Is.EqualTo(new[] { _loc.GetString("lobby-job-note-some-maps", ("maps", "Hike Habitat")) }));
        });
    }
}
