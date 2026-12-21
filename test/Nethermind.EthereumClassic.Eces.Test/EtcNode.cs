// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Autofac;
using Autofac.Core;
using Nethermind.Api;
using Nethermind.Config;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Core.Test.Modules;
using Nethermind.Crypto;
using Nethermind.EthereumClassic.Config;
using Nethermind.Logging;
using Nethermind.Merge.Plugin;
using Nethermind.Specs.ChainSpecStyle;
using Nethermind.TxPool;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>A node's components, built for a chainspec as production builds them.</summary>
public static class EtcNode
{
    /// <summary>
    /// Nethermind's modules, then the plugin's, so its registrations win as they do in production. Only the
    /// proof-of-work is skipped.
    /// </summary>
    public static IContainer Build(ChainSpec chainSpec, Action<ContainerBuilder>? configure = null)
    {
        IModule plugin = new EthereumClassicPlugin(chainSpec, new InitConfig(), new EtcMiningConfig(), new EtcMessConfig(), new EtcValidationConfig(), new MergeConfig()).Module
            ?? throw new InvalidOperationException("The plugin is not enabled for the fixture's chainspec");

        ContainerBuilder builder = new ContainerBuilder()
            .AddModule(new TestNethermindModule(new ConfigProvider(), chainSpec, useTestSpecProvider: false))
            .AddModule(plugin)
            .AddSingleton<ISealValidator>(ctx => new NoProofSealValidator(new EthashSealValidator(
                ctx.Resolve<ILogManager>(),
                ctx.Resolve<IDifficultyCalculator>(),
                ctx.Resolve<ICryptoRandom>(),
                ctx.Resolve<IEthash>(),
                ctx.Resolve<ITimestamper>())))
            .AddSingleton<ITxPool>(NullTxPool.Instance)
            // The test logger writes errors, such as every rejected block's, to the output each test keeps.
            .AddSingleton<ILogManager>(NullLogManager.Instance);
        configure?.Invoke(builder);
        return builder.Build();
    }
}
