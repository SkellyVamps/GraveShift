// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.Json.Nodes;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Robust.Server.ServerStatus;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

// The roleplay tag that the public server list shows. It follows the level of the round.
public sealed partial class RoleplayLevelSystem
{
    private const string TagPrefix = "rp:";

    [Dependency] private IStatusHost _status = default!;

    // Status requests come from another thread, so they only read this.
    private volatile string? _roleplayTag;

    private void InitializeServerList()
    {
        _status.OnStatusRequest += OnStatusRequest;
    }

    private void ShutdownServerList()
    {
        _status.OnStatusRequest -= OnStatusRequest;
    }

    private void SetLevel(RoleplayLevelInfo level)
    {
        _rules.SetRoleplayLevel(level);
        _roleplayTag = TagPrefix + (level.Level == RoleplayLevel.Medium ? "med" : "low");
    }

    private void OnStatusRequest(JsonNode status)
    {
        if (_roleplayTag is { } tag)
            SetRoleplayTag(status, tag);
    }

    /// <summary>
    /// Replaces the roleplay tags among the server's own tags, and keeps the others.
    /// </summary>
    public static void SetRoleplayTag(JsonNode status, string roleplayTag)
    {
        var tags = new JsonArray();
        if (status["tags"] is JsonArray old)
        {
            foreach (var node in old)
            {
                if (node?.GetValue<string>() is { } tag &&
                    !tag.Trim().StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    tags.Add(tag);
                }
            }
        }

        tags.Add(roleplayTag);
        status["tags"] = tags;
    }
}
