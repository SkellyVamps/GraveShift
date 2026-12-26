// SPDX-License-Identifier: MIT

using Content.Server.Database;
using Content.Shared.CCVar;
using Robust.Server.Upload;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Administration;

public sealed partial class ContentNetworkResourceManager
{
    [Dependency] private IServerDbManager _serverDb = default!;
    [Dependency] private NetworkResourceManager _netRes = default!;
    [Dependency] private IConfigurationManager _cfgManager = default!;

    [ViewVariables] public bool StoreUploaded { get; set; } = true;

    public void Initialize()
    {
        _cfgManager.OnValueChanged(CCVars.ResourceUploadingStoreEnabled, value => StoreUploaded = value, true);
        AutoDelete(_cfgManager.GetCVar(CCVars.ResourceUploadingStoreDeletionDays));
        _netRes.ResourcesUploaded += OnResourcesUploaded;
    }

    private void OnResourcesUploaded(NetworkResourcesUploadedEvent ev)
    {
        foreach (var (relative, data) in ev.Files)
        {
            StoreUploadedResource(ev.Session, relative, data);
        }
    }

    private async void StoreUploadedResource(ICommonSession session, ResPath path, byte[] data)
    {
        if (StoreUploaded)
            await _serverDb.AddUploadedResourceLogAsync(session.UserId, DateTime.Now, path.ToString(), data);
    }

    private async void AutoDelete(int days)
    {
        if (days > 0)
            await _serverDb.PurgeUploadedResourceLogAsync(days);
    }
}
