// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Shared._GraveShift.HardsuitInjector;

/// <summary>
/// Gives a suit an emergency injector compartment that holds one sealed autoinjector cartridge.
/// The wearer can open or close the compartment and fire the injector with two actions; the suit fires by itself
/// while the wearer is in critical condition.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(HardsuitInjectorSystem))]
public sealed partial class HardsuitInjectorComponent : Component
{
    /// <summary>
    /// Container and item slot id. Prototypes must declare it under ContainerContainer.
    /// </summary>
    public const string CartridgeSlotId = "hardsuit-injector-cartridge";

    /// <summary>
    /// The cartridge slot, registered with <see cref="ItemSlotsSystem"/> on component init.
    /// AlwaysPushInheritance lets a child prototype override one sub-field (startingItem) and keep the rest.
    /// </summary>
    [DataField, AlwaysPushInheritance]
    public ItemSlot CartridgeSlot = new();

    /// <summary>
    /// Whether the compartment is open. A cartridge can only be loaded or removed while it is.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Open;

    /// <summary>
    /// Inventory slot the suit must be worn in for the actions and for automatic injection.
    /// </summary>
    [DataField]
    public SlotFlags RequiredSlot = SlotFlags.OUTERCLOTHING;

    /// <summary>
    /// False makes the suit a manual-only injector.
    /// </summary>
    [DataField]
    public bool AutoInject = true;

    /// <summary>
    /// Recycle time after any injection.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    /// <summary>
    /// When a cartridge is inserted while the wearer is critical, the recycle time is cut so that the injector is
    /// ready this long after the previous shot. Null: no shortening (full recycle). Zero: fires at once.
    /// </summary>
    [DataField]
    public TimeSpan? RescueCooldown = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The time at which the injector has finished recycling.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextInjectTime = TimeSpan.Zero;

    /// <summary>
    /// Whether the running recycle time has already been cut down by a rescue reload. A recycle time is only cut
    /// once, otherwise loading twice would undercut <see cref="RescueCooldown"/>. Cleared by the next shot.
    /// </summary>
    [DataField]
    public bool RescueShortened;

    /// <summary>
    /// Base delay for another person opening or closing the compartment on the wearer.
    /// Null: nobody else can operate it while the suit is worn.
    /// </summary>
    [DataField]
    public TimeSpan? StripDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId<InstantActionComponent> ToggleAction = "ActionHardsuitInjectorToggle";

    [DataField]
    public EntProtoId<InstantActionComponent> InjectAction = "ActionHardsuitInjectorInject";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;

    [DataField, AutoNetworkedField]
    public EntityUid? InjectActionEntity;

    [DataField]
    public SoundSpecifier InjectSound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");

    [DataField]
    public SoundSpecifier OpenSound = new SoundPathSpecifier("/Audio/Machines/screwdriveropen.ogg");

    [DataField]
    public SoundSpecifier CloseSound = new SoundPathSpecifier("/Audio/Machines/screwdriverclose.ogg");

    [DataField]
    public SoundSpecifier EmptySound = new SoundPathSpecifier("/Audio/Weapons/Guns/Empty/empty.ogg");
}
