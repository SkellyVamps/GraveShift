// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Skills;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Skills;

/// <summary>
/// The "Skills" section of the character window. It first shows the skills that differ from Familiar and opens
/// the rest on request. It follows changes while the window is open.
/// </summary>
public sealed partial class CrewSkillsControl : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private readonly CrewSkillsSystem _system;
    private readonly EntityUid _entity;

    /// <summary>
    /// How wide a line gets before it breaks: what fits into the character window beside its scroll bar.
    /// </summary>
    private const float LineWidth = 355;

    private readonly BoxContainer _rows = new() { Orientation = LayoutOrientation.Vertical };
    private readonly BoxContainer _summary = new() { Orientation = LayoutOrientation.Vertical };

    /// <summary>
    /// Switches between the skills that differ from Familiar and all of them.
    /// </summary>
    public readonly Button ShowAll;

    /// <summary>
    /// The skills shown now, in order.
    /// </summary>
    public readonly List<ProtoId<CrewSkillPrototype>> Shown = new();

    /// <summary>
    /// Every line shown now, without markup.
    /// </summary>
    public readonly List<string> Lines = new();

    public CrewSkillsControl(CrewSkillsSystem system, EntityUid entity)
    {
        IoCManager.InjectDependencies(this);

        _system = system;
        _entity = entity;

        Orientation = LayoutOrientation.Vertical;
        Margin = new Thickness(5);

        ShowAll = new Button { ToggleMode = true, HorizontalAlignment = HAlignment.Left };
        ShowAll.OnToggled += _ => Rebuild();

        AddChild(StandingUi.Heading(_loc.GetString("crew-skills-window-title")));
        AddChild(_summary);
        AddChild(_rows);
        AddChild(ShowAll);

        Rebuild();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system.OwnSkillsChanged += Rebuild;
        Rebuild();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _system.OwnSkillsChanged -= Rebuild;
    }

    private void Rebuild()
    {
        _rows.RemoveAllChildren();
        _summary.RemoveAllChildren();
        Shown.Clear();
        Lines.Clear();

        var skills = _system.GetSkills(_entity);
        Visible = skills != null;
        if (skills == null)
            return;

        Line(_summary, _loc.GetString("crew-skills-window-lessons", ("count", skills.LessonsLeft)));

        if (skills.HiddenTraining)
            Line(_summary, _loc.GetString("crew-skills-window-hidden"), StandingUi.Ledger);

        var all = ShowAll.Pressed;
        ShowAll.Text = _loc.GetString(all ? "crew-skills-window-show-less" : "crew-skills-window-show-all");

        foreach (var skill in CrewSkillMath.Ordered(_prototypes))
        {
            if (!skills.Levels.TryGetValue(skill.ID, out var level) || !all && level == CrewSkillLevel.Familiar)
                continue;

            AddSkill(skills, skill, level);
        }

        if (Shown.Count == 0)
            Line(_rows, _loc.GetString("crew-skills-window-all-familiar"), StandingUi.Dim);
    }

    private void AddSkill(CrewSkillsComponent skills, CrewSkillPrototype skill, CrewSkillLevel level)
    {
        Shown.Add(skill.ID);

        var color = level switch
        {
            CrewSkillLevel.Unfamiliar => StandingUi.Bad,
            CrewSkillLevel.Familiar => Color.White,
            _ => StandingUi.Good,
        };

        Line(_rows,
            _loc.GetString("crew-skills-window-skill", ("skill", _loc.GetString(skill.Name)), ("level", CrewSkillText.Level(_loc, level))),
            color,
            new Thickness(0, 6, 0, 0));
        Detail(_loc.GetString(skill.Description));

        var effects = _prototypes.EnumeratePrototypes<CrewSkillEffectPrototype>()
            .Where(effect => effect.Skill == skill.ID)
            .OrderBy(effect => effect.ID, StringComparer.Ordinal)
            .ToList();
        var unfinished = effects.RemoveAll(effect => !effect.InUse) > 0;

        // Nothing is promised that the game does not do yet.
        if (effects.Count == 0)
        {
            Detail(_loc.GetString("crew-skills-window-not-in-use"));
            return;
        }

        var changes = 0;
        foreach (var effect in effects)
        {
            if (CrewSkillText.Effect(_loc, effect, _system.GetFactor(_entity, effect.ID)) is not { } text)
                continue;

            Detail(text);
            changes++;
        }

        var penalty = skills.Penalties.GetValueOrDefault(skill.ID);
        if (penalty is CrewSkillPenalty.QuietRound or CrewSkillPenalty.NoSpecialist or CrewSkillPenalty.SwitchedOff)
            Detail(_loc.GetString($"crew-skills-window-penalty-{penalty}"));
        else if (skills.Helped.Contains(skill.ID))
            Detail(_loc.GetString("crew-skills-window-helped"));
        else if (changes == 0)
            Detail(_loc.GetString("crew-skills-window-normal"));

        if (unfinished)
            Detail(_loc.GetString("crew-skills-window-partly-in-use"));
    }

    private void Detail(string text)
    {
        Line(_rows, text, StandingUi.Dim, new Thickness(10, 0, 0, 0));
    }

    private void Line(BoxContainer box, string text, Color? color = null, Thickness margin = default)
    {
        Lines.Add(text);

        // A rich text label, because it breaks long lines. It needs a width for that, because the character window
        // scrolls sideways as well. The text is not read as markup.
        var label = new RichTextLabel { Margin = margin, MaxWidth = LineWidth - margin.Left, HorizontalAlignment = HAlignment.Left };
        label.SetMessage(FormattedMessage.FromUnformatted(text), defaultColor: color ?? Color.White);
        box.AddChild(label);
    }
}
