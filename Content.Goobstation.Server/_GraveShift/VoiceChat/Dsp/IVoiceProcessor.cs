// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift (16 kHz).

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// One step of a voice effect. Keeps its state between calls, so the length of the pieces makes no difference.
/// </summary>
public interface IVoiceProcessor
{
    void Process(Span<float> buffer);

    /// <summary>Forgets the sound heard so far.</summary>
    void Reset();
}
