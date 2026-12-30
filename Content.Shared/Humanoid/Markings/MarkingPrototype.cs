// SPDX-License-Identifier: MIT

using Content.Shared.DisplacementMap; // GraveShift
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid.Markings
{
    [Prototype] // Floof
    public sealed partial class MarkingPrototype : IPrototype
    {
        [IdDataField]
        public string ID { get; private set; } = "uwu";

        public string Name { get; private set; } = default!;

        [DataField("bodyPart", required: true)]
        public HumanoidVisualLayers BodyPart { get; private set; } = default!;

        // GraveShift: only written in the files where it differs from what the body part gives.
        [DataField("markingCategory")]
        private MarkingCategories? _markingCategory;

        public MarkingCategories MarkingCategory => _markingCategory ?? MarkingCategoriesConversion.FromHumanoidVisualLayers(BodyPart);

        /// <summary>
        ///     A list of markings groups that are able to use this marking.
        /// </summary>
        [DataField]
        public List<ProtoId<MarkingsGroupPrototype>>? GroupWhitelist; // GraveShift: official's groups instead of a list of species

        [DataField("sexRestriction")]
        public Sex? SexRestriction { get; private set; }

        [DataField("forcedColoring")]
        public bool ForcedColoring { get; private set; } = false;

        [DataField("coloring")]
        public MarkingColors Coloring { get; private set; } = new();

        /// <summary>
        /// Do we need to apply any displacement maps to this marking? Set to false if your marking is incompatible
        /// with a standard human doll, and is used for some special races with unusual shapes
        /// </summary>
        [DataField]
        public bool CanBeDisplaced { get; private set; } = true;

        /// <summary>
        /// GraveShift: maps that this marking needs instead of the usual ones of a body, for example to be moved where others are cut.
        /// </summary>
        [DataField]
        public Dictionary<ProtoId<DisplacementDataPrototype>, ProtoId<DisplacementDataPrototype>> OtherDisplacements { get; private set; } = new();

        /// <summary>
        ///     A list of layers associated with this marking. Layer, linked colour and shader are fields of each layer.
        /// </summary>
        [DataField("sprites", required: true)]
        public List<MarkingLayerData> Sprites { get; private set; } = default!; // GraveShift: official's layer data

        public Marking AsMarking()
        {
            return new Marking(ID, Sprites.Count);
        }

        /// <summary>
        /// Chance this marking will be added by appearance randomizer.
        /// </summary>
        /// <remarks>
        /// Default value is 1.
        /// </remarks>
        [DataField]
        public float RandomWeight = 1f;
    }
}

/* * * * * * * * * * * * * * * * * * * * * * * * *
 * HOW 2 MAKE MARKINGS WITH MULTIPLE LAYERS
 * by Dank Elly
 *
 * So, since the dawn of SS14, markings have been a single layer.
 * This is fine, since most markings are simple in terms of how they appear on a mob.
 * Just a cool skin color, or a pattern, or something.
 *
 * Then, tails were added.
 * Tails are different, if you think about it!
 * They tend to hang from the body, and appear behind the mob from some angles, and
 * in front of the mob from others. No real way around it, otherwise it'll look wierd!
 *
 * But, markings are still a single layer, which means that all the images sit in the
 * stacked deck of cards that is our sprite layers. If a marking is set to be in the
 * Underwear layer, that marking will only ever be in the Underwear layer, no matter
 * which way you turn! Fine and all for most markings, but not for tails.
 *
 * The previous solution was to just cookie-cut out a human shape from some directions
 * of the tail sprites, then layer then on top of the mob, over clothes and such.
 * This worked! Sort of! It wouldnt support missing legs, it only worked if you were
 * wearing skin-tight jumpsuits, and it made it so that you can't have any fancy leg
 * shapes (digilegs my beloved~)
 *
 * However, SS13 had solved this years ago, which I am totally taking credit for cus
 * I made roughly this system for Goonstation! The solution here was to just use
 * two layers lmao! A layer for the tail from most angles, and a layer for the tail
 * when youre facing away. This is known as the Behind and Oversuit layers, cus one
 * goes behind the mob, the other goes over your suit (and ideally under the backpack).
 *
 * LOREDUMP OVER HOW TO MAKE IT DO THIS
 *
 * First, make your marking prototype as normal.
 *   Note, you'll need extra sprites for every layer you want to add.
 *   This includes things like colorable accessories, which will need to be
 *   added to the new layers as well.
 * GraveShift: the layer is now written with the picture.
 * Next, add a 'layer' to each sprite that shouldn't be drawn in the layer of the body part.
 *   This points to an entry in the enum stored in this file:
 *     Content.Shared/Humanoid/HumanoidVisualLayers.cs
 *   Capitalization matters!
 * If a sprite should take the color of another sprite, add a 'colorLink' with the state of that other sprite.
 *   It then has no color of its own in the character editor.
 *
 * Heres an example:
 *
- type: marking
  id: TailDebugPro
  bodyPart: Tail
  groupWhitelist: [Reptilian, Slime, IPC, Rodentia, Vulpkanin, Felinid, Human, Oni]
  sprites:
  - sprite: _Floof/Mobs/Customization/debug.rsi
    state: tail_oversuit
    layer: TailOversuit
  - sprite: _Floof/Mobs/Customization/debug.rsi
    state: tail_behind
    layer: TailBehind
    colorLink: tail_oversuit
 */
