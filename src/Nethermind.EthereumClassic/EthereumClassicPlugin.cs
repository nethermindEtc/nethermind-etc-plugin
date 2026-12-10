// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Linq;
using System.Threading.Tasks;
using Autofac;
using Autofac.Core;
using Autofac.Features.AttributeFilters;
using Nethermind.Api;
using Nethermind.Api.Extensions;
using Nethermind.Api.Steps;
using Nethermind.Blockchain;
using Nethermind.Config;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Consensus.Producers;
using Nethermind.Consensus.Rewards;
using Nethermind.Consensus.Validators;
using Nethermind.Core.Specs;
using Nethermind.Crypto;
using Nethermind.EthereumClassic.Config;
using Nethermind.EthereumClassic.Mining;
using Nethermind.JsonRpc.Modules;
using Nethermind.KeyStore.Config;
using Nethermind.Logging;
using Nethermind.Core;
using Nethermind.Specs.ChainSpecStyle;
using Nethermind.Synchronization.Peers;
using Nethermind.TxPool;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Consensus plugin for Ethereum Classic Etchash.
/// Implements IConsensusPlugin so that EthashPlugin is fully replaced:
/// EtchashChainSpecEngineParameters sets SealEngineType to "Etchash" (not "Ethash"),
/// which disables EthashPlugin and makes this the sole consensus plugin.
/// This avoids Autofac failing on EthashSealer's internal constructor.
/// </summary>
public class EthereumClassicPlugin(
    ChainSpec chainSpec,
    IEtcMiningConfig miningConfig,
    IEtcMessConfig messConfig,
    IEtcValidationConfig validationConfig) : IConsensusPlugin
{
    string INethermindPlugin.Name => "Etchash";
    string INethermindPlugin.Description => "Ethereum Classic Etchash Consensus (ECIP-1099)";
    string INethermindPlugin.Author => "Ethereum Classic Community";

    private EtchashChainSpecEngineParameters? GetEtchashParams() =>
        chainSpec.EngineChainSpecParametersProvider?.AllChainSpecParameters
            .OfType<EtchashChainSpecEngineParameters>().FirstOrDefault();

    bool INethermindPlugin.Enabled => GetEtchashParams() is not null;

    public IModule? Module
    {
        get
        {
            var p = GetEtchashParams();
            if (p is null) return null;

            if (p.Ecip1099Transition is null)
                throw new InvalidOperationException("ecip1099Transition is required for Etchash chains");
            if (p.Ecip1017EraRounds == 0)
                throw new InvalidOperationException("ecip1017EraRounds is required for Etchash chains");

            return new EthereumClassicModule(
                p.Ecip1099Transition.Value,
                p.Ecip1017EraRounds,
                p.DieHardTransition,
                p.GothamTransition,
                p.Ecip1041Transition,
                miningConfig.Mode,
                miningConfig.Coinbase,
                messConfig.Enabled,
                validationConfig.ForceSealCheck);
        }
    }
}

public class EthereumClassicModule(
    ulong ecip1099Transition,
    ulong ecip1017EraRounds,
    ulong? dieHardTransition,
    ulong? gothamTransition,
    ulong? ecip1041Transition,
    EtcMiningMode miningMode,
    Address? coinbase,
    bool messEnabled,
    bool forceSealCheck) : Module
{
    protected override void Load(ContainerBuilder builder)
    {
        builder.AddStep(typeof(InitializeEtcPlugin));

        // Register EtcBlockTree as IBlockTree when MESS is enabled
        if (messEnabled)
        {
            builder.RegisterType<EtcBlockTree>()
                .WithAttributeFiltering()
                .As<IBlockTree>()
                .AsSelf()
                .SingleInstance();

            builder.AddStep(typeof(StartMessActivationMonitor));
        }

        // Override IEthash with Etchash implementation; the local sealer resolves it directly
        // for the Mine overload that takes a cancellation token
        builder.Register(ctx => new Etchash(ctx.Resolve<ILogManager>(), ecip1099Transition))
            .As<IEthash>()
            .AsSelf()
            .SingleInstance();

        // Override IDifficultyCalculator with ETC-specific implementation
        // Bomb transitions are configurable via chainspec
        builder.Register(ctx => new EtchashDifficultyCalculator(
                ctx.Resolve<ISpecProvider>(),
                dieHardTransition,
                gothamTransition,
                ecip1041Transition))
            .As<IDifficultyCalculator>()
            .SingleInstance();

        // Override IRewardCalculator with ETC-specific implementation
        // Era period is configurable: 5M for mainnet, 2M for Mordor
        builder.Register(_ => new EtcRewardCalculator(ecip1017EraRounds))
            .As<IRewardCalculator>()
            .SingleInstance();

        // Register ISealValidator (previously provided by EthashPlugin), verifying every header it is asked
        // about instead of sampling
        builder.Register(ctx => new EtchashSealValidator(
                new EthashSealValidator(
                    ctx.Resolve<ILogManager>(),
                    ctx.Resolve<IDifficultyCalculator>(),
                    ctx.Resolve<ICryptoRandom>(),
                    ctx.Resolve<IEthash>(),
                    ctx.Resolve<ITimestamper>()),
                ctx.Resolve<ILogManager>()))
            .As<ISealValidator>()
            .SingleInstance();

        // Override the core's IHeaderValidator: verifies uncle seals and rejects a base fee before EIP-1559.
        // BlockValidator, UnclesValidator and SealValidatingBlockValidator take IHeaderValidator, so they use it.
        builder.RegisterType<EtcHeaderValidator>()
            .As<IHeaderValidator>()
            .SingleInstance();

        // Block production. Since Nethermind 1.39.0 the block producer is wired via
        // DI-registered factories instead of the removed IConsensusPlugin.InitBlockProducer /
        // InitBlockProducerRunner hooks. Resolved lazily and only after block production starts.
        builder.RegisterType<EtchashBlockProducerFactory>()
            .As<IBlockProducerFactory>()
            .As<IBlockProducerRunnerFactory>()
            .SingleInstance();

        // Opt-in full re-validation: also verify the PoW seal of blocks that never go through header sync with a
        // peer (Era1 import, fast-sync bodies below the pivot). The core registers IBlockValidator -> BlockValidator;
        // plugin modules load after core, so this registration wins — same mechanism as the overrides above.
        if (forceSealCheck)
        {
            builder.Register(ctx => new SealValidatingBlockValidator(
                    ctx.Resolve<ITxValidator>(),
                    ctx.Resolve<IHeaderValidator>(),
                    ctx.Resolve<IUnclesValidator>(),
                    ctx.Resolve<ISpecProvider>(),
                    ctx.Resolve<ISealValidator>(),
                    ctx.Resolve<ILogManager>()))
                .As<IBlockValidator>()
                .SingleInstance();
        }

        // Register mining components based on mode
        if (miningMode == EtcMiningMode.Remote)
        {
            // RemoteSealerClient for eth_getWork/eth_submitWork
            builder.Register(ctx => new RemoteSealerClient(
                    ctx.Resolve<IEthash>(),
                    ecip1099Transition,
                    ctx.Resolve<ILogManager>()))
                .As<IRemoteSealerClient>()
                .SingleInstance();

            // RPC module for eth_getWork/eth_submitWork
            builder.RegisterSingletonJsonRpcModule<IEtcMiningRpcModule, EtcMiningRpcModule>();

            // Override EthashSealer with RemoteEtchashSealer
            builder.Register(ctx => new RemoteEtchashSealer(
                    ctx.Resolve<IRemoteSealerClient>(),
                    coinbase!,
                    ctx.Resolve<IBlockTree>(),
                    ctx.Resolve<ILogManager>()))
                .As<ISealer>()
                .SingleInstance();
        }
        else if (miningMode is EtcMiningMode.Local or EtcMiningMode.Manual)
        {
            // Override EthashSealer with LocalEtchashSealer for CPU mining
            builder.Register(ctx => new LocalEtchashSealer(
                    ctx.Resolve<Etchash>(),
                    coinbase!,
                    ctx.Resolve<ILogManager>()))
                .As<ISealer>()
                .SingleInstance();
        }
    }
}
