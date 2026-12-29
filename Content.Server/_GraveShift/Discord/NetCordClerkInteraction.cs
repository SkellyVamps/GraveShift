// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using NetCord;
using NetCord.Rest;
using DiscordInteraction = NetCord.Interaction; // "Interaction" alone is a namespace of the game

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// A real command, click, choice or form.
/// </summary>
internal sealed class NetCordClerkInteraction : IClerkInteraction
{
    private readonly DiscordInteraction _interaction;

    public ulong Id => _interaction.Id;
    public ulong User => _interaction.User.Id;
    public ulong Channel => _interaction.Channel.Id;
    public ulong? Message { get; private init; }
    public bool DiscordAdministrator { get; }
    public IReadOnlySet<ulong> Roles { get; }
    public required ClerkInteractionKind Kind { get; init; }
    public required string Route { get; init; }
    public IReadOnlyDictionary<string, string> Values { get; private init; } = new Dictionary<string, string>();
    public IReadOnlyList<string> Selected { get; private init; } = [];
    public string? Focused { get; private init; }

    private NetCordClerkInteraction(DiscordInteraction interaction)
    {
        _interaction = interaction;

        // Outside a Discord server there are neither roles nor rights, but nothing from there gets this far.
        var member = interaction.User as GuildInteractionUser;
        DiscordAdministrator = member?.Permissions.HasFlag(Permissions.Administrator) == true;
        Roles = NetCordMapping.ToSet(member?.RoleIds ?? []);
    }

    /// <summary>
    /// Null for a kind that the bot never offers.
    /// </summary>
    public static NetCordClerkInteraction? Read(DiscordInteraction interaction)
    {
        switch (interaction)
        {
            case SlashCommandInteraction command:
            {
                var (name, options) = NetCordMapping.FromCommand(command.Data);
                return new NetCordClerkInteraction(interaction)
                {
                    Kind = ClerkInteractionKind.Command,
                    Route = name,
                    Values = NetCordMapping.FromOptions(options),
                };
            }
            case AutocompleteInteraction typing:
            {
                var (name, options) = NetCordMapping.FromCommand(typing.Data);
                return new NetCordClerkInteraction(interaction)
                {
                    Kind = ClerkInteractionKind.Suggest,
                    Route = name,
                    Values = NetCordMapping.FromOptions(options),
                    Focused = options.FirstOrDefault(o => o.Focused)?.Name,
                };
            }
            case ButtonInteraction button:
                return new NetCordClerkInteraction(interaction)
                {
                    Kind = ClerkInteractionKind.Button,
                    Route = button.Data.CustomId,
                    Message = button.Message.Id,
                };
            case StringMenuInteraction menu:
                return new NetCordClerkInteraction(interaction)
                {
                    Kind = ClerkInteractionKind.Menu,
                    Route = menu.Data.CustomId,
                    Message = menu.Message.Id,
                    Selected = menu.Data.SelectedValues,
                };
            case ModalInteraction form:
                return new NetCordClerkInteraction(interaction)
                {
                    Kind = ClerkInteractionKind.Form,
                    Route = form.Data.CustomId,
                    Message = form.Message?.Id,
                    Values = NetCordMapping.FromForm(form.Data),
                };
            default:
                return null;
        }
    }

    public Task Acknowledge(ClerkAck ack)
    {
        return Do(() => _interaction.SendResponseAsync(ack switch
        {
            ClerkAck.Private => InteractionCallback.DeferredMessage(MessageFlags.Ephemeral),
            ClerkAck.Public => InteractionCallback.DeferredMessage(),
            _ => InteractionCallback.DeferredModifyMessage,
        }));
    }

    public Task ShowForm(ClerkForm form)
    {
        return Do(() => _interaction.SendResponseAsync(InteractionCallback.Modal(NetCordMapping.ToForm(form))));
    }

    public Task Suggest(IReadOnlyList<ClerkChoice> choices)
    {
        return Do(() => _interaction.SendResponseAsync(InteractionCallback.Autocomplete(NetCordMapping.ToChoices(choices))));
    }

    public Task Answer(ClerkPost post)
    {
        return Do(() => _interaction.ModifyResponseAsync(NetCordMapping.ToEdit(post)));
    }

    public Task FollowUp(ClerkPost post, bool isPrivate)
    {
        return Do(() => _interaction.SendFollowupMessageAsync(NetCordMapping.ToFollowUp(post, isPrivate)));
    }

    // Not on the main thread, which has better things to do than to write JSON.
    private static async Task Do(Func<Task> work)
    {
        try
        {
            await Task.Run(work);
        }
        catch (Exception e)
        {
            throw NetCordMapping.ToError(e);
        }
    }
}
