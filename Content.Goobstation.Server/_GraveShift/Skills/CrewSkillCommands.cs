// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// What the skill commands share. They need the same admin right as the service record commands.
/// </summary>
public abstract partial class CrewSkillCommand : LocalizedEntityCommands
{
    [Dependency] protected CrewSkillsSystem Skills = default!;
    [Dependency] protected IPrototypeManager Prototypes = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMindSystem _mind = default!;

    /// <summary>
    /// Checks the number of arguments and finds the character of the player named first. It also finds a player
    /// who has disconnected, as long as their character is in the round. Writes the error itself.
    /// </summary>
    protected bool TryGetCharacter(IConsoleShell shell, string[] args, int count, out EntityUid mindId)
    {
        mindId = default;

        if (args.Length != count)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return false;
        }

        if (!_player.TryGetUserId(args[0], out var user)
            || !_mind.TryGetMind(user, out var mind, out _))
        {
            shell.WriteError(Loc.GetString("cmd-skills-no-character"));
            return false;
        }

        mindId = mind.Value;
        return true;
    }

    protected static string Admin(IConsoleShell shell)
    {
        return shell.Player?.Name ?? "Server";
    }

    protected CompletionResult PlayerCompletion()
    {
        return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1 ? PlayerCompletion() : CompletionResult.Empty;
    }
}

/// <summary>
/// Shows everything about the skills of a player's character.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class SkillsShowCommand : CrewSkillCommand
{
    [Dependency] private IEntityManager _entities = default!;

    public override string Command => "skills_show";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!TryGetCharacter(shell, args, 1, out var mindId))
            return;

        if (!_entities.TryGetComponent<CrewSkillRecordComponent>(mindId, out var record))
        {
            shell.WriteLine(Loc.GetString("cmd-skills-no-record"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-skills-show-header",
            ("job", record.Job?.Id ?? "-"),
            ("moved", record.MovedTo?.Id ?? "-"),
            ("lessons", Skills.GetLessonsLeft((mindId, record)))));

        shell.WriteLine(Loc.GetString(Skills.HasHiddenTraining((mindId, record))
            ? "cmd-skills-show-hidden"
            : "cmd-skills-show-not-hidden"));

        foreach (var skill in CrewSkillMath.Ordered(Prototypes))
        {
            shell.WriteLine(Loc.GetString("cmd-skills-show-skill",
                ("skill", Loc.GetString(skill.Name)),
                ("id", skill.ID),
                ("visible", CrewSkillText.Level(Loc, Skills.GetVisibleLevel(mindId, skill.ID) ?? CrewSkillLevel.Familiar)),
                ("effective", CrewSkillText.Level(Loc, Skills.GetEffectiveLevel(mindId, skill.ID) ?? CrewSkillLevel.Familiar))));
        }

        foreach (var (at, text) in record.History)
        {
            shell.WriteLine(Loc.GetString("cmd-skills-show-history", ("time", at.ToString(@"hh\:mm\:ss")), ("text", text)));
        }
    }
}

/// <summary>
/// Sets the own level of a player's character in one skill.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class SkillsSetCommand : CrewSkillCommand
{
    public override string Command => "skills_set";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!TryGetCharacter(shell, args, 3, out var mindId))
            return;

        if (!TryGetSkill(args[1], out var skill))
        {
            shell.WriteError(Loc.GetString("cmd-skills-bad-skill",
                ("skills", string.Join(", ", CrewSkillMath.Ordered(Prototypes).Select(known => known.ID)))));
            return;
        }

        // By name only: Enum.TryParse would also take any number.
        var name = Enum.GetNames<CrewSkillLevel>().FirstOrDefault(known => known.Equals(args[2], StringComparison.OrdinalIgnoreCase));
        if (name == null)
        {
            shell.WriteError(Loc.GetString("cmd-skills-bad-level", ("levels", string.Join(", ", Enum.GetNames<CrewSkillLevel>()))));
            return;
        }

        Skills.AdminSetLevel(mindId, skill.ID, Enum.Parse<CrewSkillLevel>(name), Admin(shell));
        shell.WriteLine(Loc.GetString("cmd-skills-set-done",
            ("skill", Loc.GetString(skill.Name)),
            ("level", CrewSkillText.Level(Loc, Skills.GetVisibleLevel(mindId, skill.ID) ?? CrewSkillLevel.Familiar))));
    }

    private bool TryGetSkill(string text, [NotNullWhen(true)] out CrewSkillPrototype? skill)
    {
        skill = CrewSkillMath.Ordered(Prototypes).FirstOrDefault(known => known.ID.Equals(text, StringComparison.OrdinalIgnoreCase));
        return skill != null;
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => PlayerCompletion(),
            2 => CompletionResult.FromHintOptions(
                CrewSkillMath.Ordered(Prototypes).Select(skill => skill.ID),
                Loc.GetString("cmd-skills-hint-skill")),
            3 => CompletionResult.FromHintOptions(Enum.GetNames<CrewSkillLevel>(), Loc.GetString("cmd-skills-hint-level")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>
/// Puts a player's character back to the starting set of its job, with full lessons.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class SkillsResetCommand : CrewSkillCommand
{
    public override string Command => "skills_reset";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!TryGetCharacter(shell, args, 1, out var mindId))
            return;

        if (Skills.AdminReset(mindId, Admin(shell)))
            shell.WriteLine(Loc.GetString("cmd-skills-reset-done"));
        else
            shell.WriteError(Loc.GetString("cmd-skills-no-record"));
    }
}

/// <summary>
/// Sets how many lessons a player's character can still take.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class SkillsLessonsCommand : CrewSkillCommand
{
    private const int Most = 100;

    public override string Command => "skills_lessons";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!TryGetCharacter(shell, args, 2, out var mindId))
            return;

        if (!int.TryParse(args[1], out var left) || left is < 0 or > Most)
        {
            shell.WriteError(Loc.GetString("cmd-skills-bad-lessons", ("max", Most)));
            return;
        }

        if (Skills.AdminSetLessons(mindId, left, Admin(shell)))
            shell.WriteLine(Loc.GetString("cmd-skills-lessons-done", ("count", left)));
        else
            shell.WriteError(Loc.GetString("cmd-skills-no-record"));
    }
}
