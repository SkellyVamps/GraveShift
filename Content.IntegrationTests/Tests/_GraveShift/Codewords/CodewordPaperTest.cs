// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Traitor.Systems;
using Content.Shared.Codewords;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Codewords;

/// <summary>
/// Central Command is loaded before the round has codewords, so the codeword registry on it says that none are known.
/// It must not start to list the real ones when the round starts. One made during the round does list them.
/// </summary>
[TestFixture, TestOf(typeof(TraitorCodePaperSystem))]
public sealed class CodewordPaperTest : GameTest
{
    private const string Registry = "AllTraitorCodesPaper";

    public override PoolSettings PoolSettings => new() { Dirty = true, DummyTicker = false, InLobby = true };

    [Test]
    public async Task PaperFromBeforeTheRoundListsNothing()
    {
        var entMan = Server.EntMan;
        var ticker = entMan.System<ServerGameTicker>();
        var codewords = entMan.System<CodewordSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var none = Server.ResolveDependency<ILocalizationManager>().GetString("traitor-codes-none");

        var early = EntityUid.Invalid;
        var before = string.Empty;

        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(codewords.CodewordsAvailable(), Is.False);

            maps.CreateMap(out var map);
            early = entMan.Spawn(Registry, new MapCoordinates(0, 0, map));
            before = entMan.GetComponent<PaperComponent>(early).Content;
            Assert.That(before, Does.Contain(none));

            ticker.StartRound(true);
        });

        await Server.WaitRunTicks(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(codewords.CodewordsAvailable(), Is.True);
            Assert.That(entMan.GetComponent<PaperComponent>(early).Content, Is.EqualTo(before));

            var late = entMan.SpawnAttachedTo(Registry, entMan.GetComponent<TransformComponent>(early).Coordinates);
            var content = entMan.GetComponent<PaperComponent>(late).Content;
            var real = codewords.GetCodewords("Traitor");
            Assert.That(real, Is.Not.Empty);
            foreach (var word in real)
            {
                Assert.That(content, Does.Contain(word));
            }
        });
    }
}
