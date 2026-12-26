// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Cryptography;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// One person as listeners know them: a speaker id with a name. Someone who is disguised has another one, and the two
/// share nothing that a listener's program receives.
/// </summary>
public sealed class VoiceIdentity(ushort id, string name)
{
    /// <summary>
    /// Listeners keep streams, volumes and mutes by this.
    /// </summary>
    public readonly ushort Id = id;

    /// <summary>
    /// Added to the browser's running number, which would otherwise go on across a switch.
    /// </summary>
    public readonly ushort SequenceOffset = (ushort) RandomNumberGenerator.GetInt32(ushort.MaxValue + 1);

    public readonly VoiceEncoder Encoder = new();

    /// <summary>
    /// Who has been told the name during this transmission.
    /// </summary>
    public readonly HashSet<INetChannel> InfoSent = new();

    public readonly string Name = name;

    /// <summary>
    /// The channel, which only the speaker is told.
    /// </summary>
    public string Channel = string.Empty;

    /// <summary>
    /// The character's own name if <see cref="Name"/> is another one. For admins.
    /// </summary>
    public string? RealName { get; private set; }

    /// <summary>
    /// The next frame is the first since the speaker changed to this identity.
    /// </summary>
    public bool Fresh = true;

    public void SetRealName(string? realName)
    {
        if (realName == RealName)
            return;

        RealName = realName;
        InfoSent.Clear();
    }
}

/// <summary>
/// The names one player has spoken under, each with an identity of its own. A name that comes back gets its earlier one, so
/// that a listener's mute and volume last. No identity ever changes its name, which would show that two names are one player.
/// </summary>
public sealed class VoiceIdentitySet(Func<ushort> allocateId, Action<ushort> retireId)
{
    /// <summary>
    /// With more names than this, the one that was used least recently is forgotten.
    /// </summary>
    public const int MaxNames = 8;

    // The last one was used last.
    private readonly List<VoiceIdentity> _identities = new();

    public VoiceIdentity? Last => _identities.Count == 0 ? null : _identities[^1];

    public VoiceIdentity Get(string name, string? realName = null)
    {
        var index = _identities.FindIndex(identity => identity.Name == name);
        VoiceIdentity identity;
        if (index >= 0)
        {
            identity = _identities[index];
            _identities.RemoveAt(index);
        }
        else
        {
            if (_identities.Count >= MaxNames)
            {
                retireId(_identities[0].Id);
                _identities.RemoveAt(0);
            }

            identity = new VoiceIdentity(allocateId(), name);
        }

        _identities.Add(identity);
        identity.SetRealName(realName);
        return identity;
    }

    public void ForgetInfo()
    {
        foreach (var identity in _identities)
        {
            identity.InfoSent.Clear();
        }
    }
}

/// <summary>
/// What others heard, as noted in the recordings. The name is empty when it is the character's own.
/// </summary>
/// <param name="Disguised">Others were shown another name.</param>
/// <param name="ByDisguiser">By the voice disguiser, not an old mask.</param>
/// <param name="Voice">The voice others heard.</param>
public readonly record struct VoiceShownIdentity(bool Disguised, bool ByDisguiser, VoiceEffect Voice, string Name)
{
    /// <summary>
    /// The character's voice and the touch of the species, as others heard them.
    /// </summary>
    public CharacterVoiceSettings Character { get; init; }

    /// <summary>
    /// The other name was picked by an admin ghost.
    /// </summary>
    public bool ByAdminGhost { get; init; }

    public static readonly VoiceShownIdentity None = new(false, false, VoiceEffect.None, string.Empty);
}
