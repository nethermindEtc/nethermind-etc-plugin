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
using Nethermind.EthereumClassic.GenesisFormat;
using Nethermind.EthereumClassic.Mining;
using Nethermind.JsonRpc.Modules;
using Nethermind.KeyStore.Config;
using Nethermind.Logging;
using Nethermind.Merge.Plugin;
using Nethermind.Serialization.Rlp;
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
public class EthereumClassicPlugin : IConsensusPlugin
{
    private readonly ChainSpec _chainSpec;
    private readonly IEtcMiningConfig _miningConfig;
    private readonly IEtcMessConfig _messConfig;
    private readonly IEtcValidationConfig _validationConfig;

    public EthereumClassicPlugin(
        ChainSpec chainSpec,
        IInitConfig initConfig,
        IEtcMiningConfig miningConfig,
        IEtcMessConfig messConfig,
        IEtcValidationConfig validationConfig,
        IMergeConfig mergeConfig)
    {
        _chainSpec = chainSpec;
        _miningConfig = miningConfig;
        _messConfig = messConfig;
        _validationConfig = validationConfig;
        EtcGenesisChainSpec.TryReplace(chainSpec, initConfig);

        // Merge.Enabled, true by default, also starts the health checks' consensus client tracker, which warns every
        // few seconds that no consensus client is calling, though the Merge plugin stays off on an Etchash chain.
        if (GetEtchashParams() is not null)
        {
            mergeConfig.Enabled = false;
        }
    }

    string INethermindPlugin.Name => "Etchash";
    string INethermindPlugin.Description => "Ethereum Classic Etchash Consensus (ECIP-1099)";
    string INethermindPlugin.Author => "Ethereum Classic Community";

    private EtchashChainSpecEngineParameters? GetEtchashParams() =>
        _chainSpec.EngineChainSpecParametersProvider?.AllChainSpecParameters
            .OfType<EtchashChainSpecEngineParameters>().FirstOrDefault();

    bool INethermindPlugin.Enabled => GetEtchashParams() is not null;

    public IModule? Module
    {
        get
        {
            var p = GetEtchashParams();
            if (p is null) return null;

            if (p.Ecip1017EraRounds == 0)
                throw new InvalidOperationException("ecip1017EraRounds is required for Etchash chains");

            return new EthereumClassicModule(
                p.Ecip1099Transition ?? ulong.MaxValue, // Absent: Ethash throughout.
                p.Ecip1017EraRounds,
                p.DieHardTransition,
                p.GothamTransition,
                p.Ecip1041Transition,
                _miningConfig.Mode,
                _miningConfig.Coinbase,
                _messConfig.Enabled,
                _validationConfig.ForceSealCheck);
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

        // Globally as well: some call sites take the decoders from the static registry, not from DI.
        BlockDecoder blockDecoder = new(EtcHeaderDecoder.Instance);
        BlockBodyDecoder blockBodyDecoder = new(EtcHeaderDecoder.Instance);
        Rlp.RegisterDecoder(typeof(BlockHeader), EtcHeaderDecoder.Instance);
        Rlp.RegisterDecoder(typeof(Block), blockDecoder);
        Rlp.RegisterDecoder(typeof(BlockBody), blockBodyDecoder);
        builder
            .AddSingleton<IHeaderDecoder>(EtcHeaderDecoder.Instance)
            .AddSingleton(blockDecoder)
            .AddSingleton(blockBodyDecoder);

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
        builder.Register(ctx => new Etchash(
                ctx.Resolve<ILogManager>(),
                ecip1099Transition,
                DagDirectory(ctx.Resolve<IEtcMiningConfig>(), ctx.Resolve<IInitConfig>())))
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
        builder.Register(_ => new EtcRewardCalculator(ecip1017EraRounds, gothamTransition))
            .As<IRewardCalculator>()
            .SingleInstance();

        // Register ISealValidator (previously provided by EthashPlugin)
        builder.Register(ctx => new EtchashSealValidator(
                new EthashSealValidator(
                    ctx.Resolve<ILogManager>(),
                    ctx.Resolve<IDifficultyCalculator>(),
                    ctx.Resolve<ICryptoRandom>(),
                    ctx.Resolve<IEthash>(),
                    ctx.Resolve<ITimestamper>()),
                ctx.Resolve<ISpecProvider>(),
                ctx.Resolve<ILogManager>()))
            .As<ISealValidator>()
            .SingleInstance();

        // Override the core's header and uncles validators
        builder.RegisterType<EtcHeaderValidator>()
            .As<IHeaderValidator>()
            .SingleInstance();

        builder.RegisterType<EtcUnclesValidator>()
            .As<IUnclesValidator>()
            .SingleInstance();

        // Block production. Since Nethermind 1.39.0 the block producer is wired via
        // DI-registered factories instead of the removed IConsensusPlugin.InitBlockProducer /
        // InitBlockProducerRunner hooks. Resolved lazily and only after block production starts.
        builder.RegisterType<EtchashBlockProducerFactory>()
            .As<IBlockProducerFactory>()
            .As<IBlockProducerRunnerFactory>()
            .SingleInstance();

        // Opt-in full re-validation of Era1 imports and bodies below the pivot. Plugin modules load after core,
        // so this registration wins over the core's BlockValidator.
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
        if (miningMode != EtcMiningMode.None)
        {
            builder.AddSingleton<MiningHashrateTracker>();
            builder.Register(ctx => new EtcMiningRpcModule(
                    miningMode,
                    coinbase!,
                    ctx.Resolve<MiningHashrateTracker>(),
                    ctx.Resolve<ITimestamper>()))
                .As<IEtcMiningRpcModule>()
                .SingleInstance();
            builder.RegisterSingletonJsonRpcModule<IEtcMiningRpcModule>();
        }

        if (miningMode == EtcMiningMode.Remote)
        {
            // RemoteSealerClient for eth_getWork/eth_submitWork
            builder.Register(ctx => new RemoteSealerClient(
                    ctx.Resolve<IEthash>(),
                    ecip1099Transition,
                    ctx.Resolve<ILogManager>()))
                .As<IRemoteSealerClient>()
                .SingleInstance();

            builder.RegisterSingletonJsonRpcModule<IEtcGetWorkRpcModule, EtcGetWorkRpcModule>();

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
                    LocalEtchashSealer.ThreadsFor(ctx.Resolve<IEtcMiningConfig>().Threads, Environment.ProcessorCount),
                    ctx.Resolve<MiningHashrateTracker>(),
                    ctx.Resolve<ITimestamper>(),
                    ctx.Resolve<ILogManager>()))
                .As<ISealer>()
                .SingleInstance();
        }
    }

    private static string? DagDirectory(IEtcMiningConfig miningConfig, IInitConfig initConfig) =>
        string.IsNullOrWhiteSpace(miningConfig.DagDir) ? null : miningConfig.DagDir.GetApplicationResourcePath(initConfig.DataDir);
}
