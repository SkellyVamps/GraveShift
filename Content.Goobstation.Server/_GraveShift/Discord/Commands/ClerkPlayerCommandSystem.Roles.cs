// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// Names of the roles that somebody can be banned from.
public sealed partial class ClerkPlayerCommandSystem
{
    private const int MaxChoices = 25;
    private const int MaxChoiceName = 100;

    /// <param name="Value">What Discord sends back for a suggestion, "job:Captain".</param>
    /// <param name="Prototype">"Captain"</param>
    /// <param name="Name">"Captain"</param>
    /// <param name="Label">"Captain (job)". No two roles have the same.</param>
    private sealed record BanRole(
        string Value,
        string Prototype,
        string Name,
        string Label,
        IReadOnlyList<ProtoId<JobPrototype>> Jobs,
        ProtoId<AntagPrototype>? Antag);

    /// <summary>
    /// Departments first, then jobs and antagonists, each by name.
    /// </summary>
    private List<BanRole> GetRoles()
    {
        var roles = new List<BanRole>();
        Add("department",
            ProtoMan.EnumeratePrototypes<DepartmentPrototype>()
                .Select(d => (d.ID, Loc.GetString(d.Name), d.Roles.Where(job => ProtoMan.HasIndex(job)).ToArray()))
                .Where(d => d.Item3.Length > 0),
            null);
        Add("job",
            ProtoMan.EnumeratePrototypes<JobPrototype>().Select(j => (j.ID, j.LocalizedName, new ProtoId<JobPrototype>[] { j.ID })),
            null);
        Add("antag",
            ProtoMan.EnumeratePrototypes<AntagPrototype>().Select(a => (a.ID, Loc.GetString(a.Name), Array.Empty<ProtoId<JobPrototype>>())),
            id => id);
        return roles;

        void Add(
            string kind,
            IEnumerable<(string Id, string Name, ProtoId<JobPrototype>[] Jobs)> found,
            Func<string, ProtoId<AntagPrototype>?>? antag)
        {
            // Some antagonists share a name. Only their ids tell them apart.
            foreach (var same in found.GroupBy(r => r.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                foreach (var (id, name, jobs) in same.OrderBy(r => r.Id, StringComparer.Ordinal))
                {
                    var label = Loc.GetString("clerk-roleban-role", ("name", name), ("kind", kind), ("twin", same.Count() > 1), ("id", id));
                    roles.Add(new BanRole($"{kind}:{id}", id, name, label, jobs, antag?.Invoke(id)));
                }
            }
        }
    }

    /// <summary>
    /// Finds a role by the value of a suggestion, its id or its name. False also if several have this name.
    /// </summary>
    private bool TryFindRole(string typed, [NotNullWhen(true)] out BanRole? role)
    {
        var roles = GetRoles();
        role = roles.FirstOrDefault(r => r.Value == typed);
        if (role != null)
            return true;

        var found = roles.Where(r => Is(r.Prototype) || Is(r.Name) || Is(r.Label)).Take(2).ToList();
        role = found.Count == 1 ? found[0] : null;
        return role != null;

        bool Is(string name) => name.Equals(typed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Jobs, antagonists and departments. Names that begin like that come first.
    /// </summary>
    public IReadOnlyList<ClerkChoice> SuggestRoles(string typed)
    {
        return GetRoles()
            .Where(r => r.Label.Contains(typed, StringComparison.OrdinalIgnoreCase)
                        || r.Prototype.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            .Take(MaxChoices)
            .Select(r => new ClerkChoice(ClerkText.Cut(r.Label, MaxChoiceName), r.Value))
            .ToList();
    }

    private string RoleName(BanRoleDef role)
    {
        return role.RoleType switch
        {
            BanManager.DbTypeJob when ProtoMan.TryIndex<JobPrototype>(role.RoleId, out var job) => job.LocalizedName,
            BanManager.DbTypeAntag when ProtoMan.TryIndex<AntagPrototype>(role.RoleId, out var antag) => Loc.GetString(antag.Name),
            _ => role.RoleId,
        };
    }
}
