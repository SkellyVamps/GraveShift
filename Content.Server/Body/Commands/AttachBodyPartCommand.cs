// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq; // GraveShift
using Content.Shared.Body; // GraveShift
using Content.Server.Administration;
using Content.Server.Body.Systems;
using Content.Server.Hands.Systems; // GraveShift
using Content.Shared.Administration;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Robust.Shared.Console;

namespace Content.Server.Body.Commands
{
    [AdminCommand(AdminFlags.Fun)]
    public sealed class AttachBodyPartCommand : IConsoleCommand
    {
        [Dependency] private readonly IEntityManager _entManager = default!;

        public string Command => "attachbodypart";
        public string Description => "Attaches a body part to you or someone else.";
        public string Help => $"{Command} <partEntityUid> / {Command} <entityUid> <partEntityUid>";

        public void Execute(IConsoleShell shell, string argStr, string[] args)
        {
            var player = shell.Player;

            EntityUid bodyId;
            EntityUid? partUid;

            switch (args.Length)
            {
                case 1:
                    if (player == null)
                    {
                        shell.WriteLine($"You need to specify an entity to attach the part to if you aren't a player.\n{Help}");
                        return;
                    }

                    if (player.AttachedEntity == null)
                    {
                        shell.WriteLine($"You need to specify an entity to attach the part to if you aren't attached to an entity.\n{Help}");
                        return;
                    }

                    if (!NetEntity.TryParse(args[0], out var partNet) || !_entManager.TryGetEntity(partNet, out partUid))
                    {
                        shell.WriteLine($"{args[0]} is not a valid entity uid.");
                        return;
                    }

                    bodyId = player.AttachedEntity.Value;

                    break;
                case 2:
                    if (!NetEntity.TryParse(args[0], out var entityNet) || !_entManager.TryGetEntity(entityNet, out var entityUid))
                    {
                        shell.WriteLine($"{args[0]} is not a valid entity uid.");
                        return;
                    }

                    if (!NetEntity.TryParse(args[1], out partNet) || !_entManager.TryGetEntity(partNet, out partUid))
                    {
                        shell.WriteLine($"{args[1]} is not a valid entity uid.");
                        return;
                    }

                    if (!_entManager.EntityExists(entityUid))
                    {
                        shell.WriteLine($"{entityUid} is not a valid entity.");
                        return;
                    }

                    bodyId = entityUid.Value;
                    break;
                default:
                    shell.WriteLine(Help);
                    return;
            }

            if (!_entManager.TryGetComponent(bodyId, out BodyComponent? body))
            {
                shell.WriteLine($"Entity {_entManager.GetComponent<MetaDataComponent>(bodyId).EntityName} with uid {bodyId} does not have a {nameof(BodyComponent)}.");
                return;
            }

            if (!_entManager.EntityExists(partUid))
            {
                shell.WriteLine($"{partUid} is not a valid entity.");
                return;
            }

            if (!_entManager.TryGetComponent(partUid, out BodyPartComponent? part))
            {
                shell.WriteLine($"Entity {_entManager.GetComponent<MetaDataComponent>(partUid.Value).EntityName} with uid {args[0]} does not have a {nameof(BodyPartComponent)}.");
                return;
            }

            var bodySystem = _entManager.System<ServerSurgicalBodySystem>();
            if (bodySystem.BodyHasChild(bodyId, partUid.Value, body, part))
            {
                shell.WriteLine($"Body part {_entManager.GetComponent<MetaDataComponent>(partUid.Value).EntityName} with uid {partUid} is already attached to entity {_entManager.GetComponent<MetaDataComponent>(bodyId).EntityName} with uid {bodyId}");
                return;
            }

            // GraveShift start - the part went nowhere if the body had its root already, and the command said that it worked
            if (bodySystem.GetRootPartOrNull((bodyId, body)) is not { } root)
            {
                if (!bodySystem.AttachPartToRoot(bodyId, partUid.Value, body, part))
                {
                    shell.WriteError($"Could not attach {_entManager.ToPrettyString(partUid.Value)}: {_entManager.ToPrettyString(bodyId)} has no body parts, and this one can't be its first.");
                    return;
                }
            }
            else if (part.Body is { } owner && bodySystem.GetRootPartOrNull(owner) == partUid)
            {
                shell.WriteError($"Could not attach {_entManager.ToPrettyString(partUid.Value)}: all other parts of {_entManager.ToPrettyString(owner)} hang on it.");
                return;
            }
            else if (!TryAttachToFreeSlot(bodySystem, (bodyId, body), (partUid.Value, part)))
            {
                // No place for it is free, so it becomes an additional one, for example in the slot "left arm 2".
                // The body only knows a part whose slot has the part's own slot name in it. The part keeps that name for its next body.
                var children = _entManager.GetComponent<BodyPartComponent>(root).Children;
                var name = bodySystem.GetSlotFromBodyPart(part);
                var number = 2;
                while (children.ContainsKey($"{name} {number}"))
                {
                    number++;
                }

                var slotId = $"{name} {number}";
                if (!bodySystem.TryCreatePartSlotAndAttach(root, slotId, partUid.Value, part.PartType, part.Symmetry, child: part))
                {
                    shell.WriteError($"Could not attach {_entManager.ToPrettyString(partUid.Value)} to the slot {slotId} of {_entManager.ToPrettyString(root)}.");
                    return;
                }
            }

            if (part.Body != bodyId)
            {
                shell.WriteError($"{_entManager.ToPrettyString(partUid.Value)} hangs on {_entManager.ToPrettyString(bodyId)}, but the body doesn't know it.");
                return;
            }
            // GraveShift end

            shell.WriteLine($"Attached part {_entManager.ToPrettyString(partUid.Value)} to {_entManager.ToPrettyString(bodyId)}");
        }

        /// <summary>
        /// GraveShift: puts a part where the body lacks one of its kind and side, for example an arm on an empty shoulder.
        /// </summary>
        private bool TryAttachToFreeSlot(ServerSurgicalBodySystem bodySystem, Entity<BodyComponent> body, Entity<BodyPartComponent> part)
        {
            var name = bodySystem.GetSlotFromBodyPart(part.Comp);
            // A hand is named after its slot, and the wrist of an additional arm is called like the first one.
            var isHand = _entManager.HasComponent<HandOrganComponent>(part);
            var hands = _entManager.System<HandsSystem>();
            foreach (var (parent, parentPart) in bodySystem.GetBodyChildren(body, body.Comp).ToList())
            {
                foreach (var slot in parentPart.Children.Keys.ToList())
                {
                    // The body doesn't notice a part in a slot with another name.
                    if (!slot.Contains(name) || isHand && hands.TryGetHand(body.Owner, slot, out _))
                        continue;

                    if (bodySystem.CanAttachPart(parent, slot, part, parentPart, part.Comp))
                        return bodySystem.AttachPart(parent, slot, part, parentPart, part.Comp);
                }
            }

            return false;
        }
    }
}
