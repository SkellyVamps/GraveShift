// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.Power.Components;
using Content.Shared.APC;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;
using JetBrains.Annotations;

namespace Content.Server.Power.NodeGroups
{
    public interface IApcNet : IBasePowerNet
    {
        void AddPowerProvider(Entity<ApcPowerProviderComponent> provider);

        void RemovePowerProvider(Entity<ApcPowerProviderComponent> provider);

        void QueueNetworkReconnect();
    }

    [NodeGroup(NodeGroupID.Apc)]
    [UsedImplicitly]
    public sealed partial class ApcNet : BasePowerNet<IApcNet>, IApcNet
    {
        [ViewVariables] public readonly List<Entity<ApcPowerProviderComponent>> Providers = new();

        /// <summary>
        /// Batteries of the APCs on this net. APCs discharge into the net through their power provider,
        /// so these are cached when that provider joins or leaves.
        /// </summary>
        [ViewVariables] public readonly List<Entity<PowerNetworkBatteryComponent>> Apcs = new();

        //Debug property
        [ViewVariables] private int TotalReceivers => Providers.Sum(provider => provider.Comp.LinkedReceivers.Count);

        [ViewVariables]
        private IEnumerable<ApcPowerReceiverComponent> AllReceivers =>
            Providers.SelectMany(provider => provider.Comp.LinkedReceivers);

        public override void Initialize(Node sourceNode, IEntityManager entMan)
        {
            base.Initialize(sourceNode, entMan);
            PowerNetSystem.InitApcNet(this);
        }

        public override void AfterRemake(IEnumerable<IGrouping<INodeGroup?, Node>> newGroups)
        {
            base.AfterRemake(newGroups);

            PowerNetSystem?.DestroyApcNet(this);
        }

        public void AddPowerProvider(Entity<ApcPowerProviderComponent> provider)
        {
            Providers.Add(provider);

            if (TryGetApcBattery(provider.Owner, out var netBattery))
            {
                netBattery.NetworkBattery.LinkedNetworkDischarging = default;
                Apcs.Add((provider.Owner, netBattery));
            }

            QueueNetworkReconnect();
        }

        public void RemovePowerProvider(Entity<ApcPowerProviderComponent> provider)
        {
            Providers.Remove(provider);

            // GraveShift - drop the APC's battery by owner instead of looking it up again. When the APC is being
            // deleted its battery component is already gone by the time this provider is removed, so the lookup
            // failed, the battery stayed listed and its freed id went back into the solver's network. That threw
            // in the power solver whenever the net outlived the APC, as it does while an explosion pauses node
            // group updates.
            var owner = provider.Owner;
            for (var i = Apcs.Count - 1; i >= 0; i--)
            {
                if (Apcs[i].Owner != owner)
                    continue;

                Apcs[i].Comp.NetworkBattery.LinkedNetworkDischarging = default;
                Apcs.RemoveAt(i);
            }

            QueueNetworkReconnect();
        }

        private bool TryGetApcBattery(EntityUid uid, [NotNullWhen(true)] out PowerNetworkBatteryComponent? netBattery)
        {
            netBattery = null;
            return EntMan.HasComponent<ApcComponent>(uid) && EntMan.TryGetComponent(uid, out netBattery);
        }

        public override void QueueNetworkReconnect()
        {
            PowerNetSystem?.QueueReconnectApcNet(this);
        }

        protected override void SetNetConnectorNet(EntityUid uid, IBaseNetConnectorComponent<IApcNet> netConnectorComponent)
        {
            netConnectorComponent.SetNet(uid, this);
        }

        public override string? GetDebugData()
        {
            // This is just recycling the multi-tool examine.

            var ps = PowerNetSystem.GetNetworkStatistics(NetworkNode);

            float storageRatio = ps.InStorageCurrent / Math.Max(ps.InStorageMax, 1.0f);
            float outStorageRatio = ps.OutStorageCurrent / Math.Max(ps.OutStorageMax, 1.0f);
            return @$"Current Supply: {ps.SupplyCurrent:G3}
From Batteries: {ps.SupplyBatteries:G3}
Theoretical Supply: {ps.SupplyTheoretical:G3}
Ideal Consumption: {ps.Consumption:G3}
Input Storage: {ps.InStorageCurrent:G3} / {ps.InStorageMax:G3} ({storageRatio:P1})
Output Storage: {ps.OutStorageCurrent:G3} / {ps.OutStorageMax:G3} ({outStorageRatio:P1})";
        }
    }
}
