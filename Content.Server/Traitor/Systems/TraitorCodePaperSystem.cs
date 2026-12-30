// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Codewords;
using Content.Server.Traitor.Components;
using Content.Shared.Codewords;
using Content.Shared.Paper;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Traitor.Systems;

public sealed partial class TraitorCodePaperSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private CodewordSystem _codewordSystem = default!;
    [Dependency] private IConfigurationManager _cfg = default!; // GraveShift

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TraitorCodePaperComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(EntityUid uid, TraitorCodePaperComponent component, MapInitEvent args)
    {
        SetupPaper(uid, component);
    }

    private void SetupPaper(EntityUid uid, TraitorCodePaperComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        if (TryComp(uid, out PaperComponent? paperComp))
        {
            if (TryGetTraitorCode(out var paperContent, component))
            {
                _paper.SetContent((uid, paperComp), paperContent);
            }
        }
    }

    private bool TryGetTraitorCode([NotNullWhen(true)] out string? traitorCode, TraitorCodePaperComponent component)
    {
        traitorCode = null;

        var codesMessage = new FormattedMessage();
        // GraveShift - maps like Central Command load before the round has codewords, so there are none to ask for.
        // A paper on them that was meant to list the real ones says that they follow by fax, see CodewordFaxSystem.
        if (!component.FakeCodewords && !_codewordSystem.CodewordsAvailable() && _cfg.GetCVar(CodewordFaxCVars.Enabled))
        {
            traitorCode = Loc.GetString("codeword-registry-by-fax");
            return true;
        }

        var codeList = _codewordSystem.CodewordsAvailable()
            ? _codewordSystem.GetCodewords(component.CodewordFaction).ToList()
            : new List<string>();

        if (codeList.Count == 0)
        {
            if (component.FakeCodewords)
                codeList = _codewordSystem.GenerateCodewords(component.CodewordGenerator).ToList();
            else
                codeList = [Loc.GetString("traitor-codes-none")];
        }

        _random.Shuffle(codeList);

        int i = 0;
        foreach (var code in codeList)
        {
            i++;
            if (i > component.CodewordAmount && !component.CodewordShowAll)
                break;

            codesMessage.PushNewline();
            codesMessage.AddMarkupOrThrow(code);
        }

        if (!codesMessage.IsEmpty)
        {
            if (i == 1)
                traitorCode = Loc.GetString("traitor-codes-message-singular") + codesMessage;
            else
                traitorCode = Loc.GetString("traitor-codes-message-plural") + codesMessage;
        }
        return !codesMessage.IsEmpty;
    }
}
