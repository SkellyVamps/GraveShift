// SPDX-License-Identifier: MIT

using Content.Server.Speech.Components;
using Content.Shared.Clothing;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;

namespace Content.Server.Speech.EntitySystems;

/// <summary>
/// Goobstation - kept after official removed it, see <see cref="AddAccentClothingComponent"/>.
/// </summary>
public sealed class AddAccentClothingSystem : EntitySystem
{
    [Dependency] private ReplacementAccentSystem _replacementAccent = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AddAccentClothingComponent, ClothingGotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<AddAccentClothingComponent, ClothingGotUnequippedEvent>(OnGotUnequipped);
    }

    private void OnGotEquipped(EntityUid uid, AddAccentClothingComponent component, ref ClothingGotEquippedEvent args)
    {
        // does the user already has this accent?
        var componentType = Factory.GetRegistration(component.Accent).Type;
        if (HasComp(args.Wearer, componentType))
            return;

        // snowflake case for replacement accent
        if (componentType == typeof(ReplacementAccentComponent))
        {
            _replacementAccent.ApplyAccent(args.Wearer, component.ReplacementPrototype!.Value);
        }
        else
        {
            // add accent to the user
            var accentComponent = (Component) Factory.GetComponent(componentType);
            AddComp(args.Wearer, accentComponent);
        }

        component.IsActive = true;
    }

    private void OnGotUnequipped(EntityUid uid, AddAccentClothingComponent component, ref ClothingGotUnequippedEvent args)
    {
        if (!component.IsActive)
            return;

        // try to remove accent
        var componentType = Factory.GetRegistration(component.Accent).Type;
        RemComp(args.Wearer, componentType);

        component.IsActive = false;
    }
}
