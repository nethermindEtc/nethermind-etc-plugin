// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Blockchain;
using Nethermind.Config;
using Nethermind.Consensus;
using Nethermind.Consensus.Processing;
using Nethermind.Consensus.Producers;
using Nethermind.Consensus.Transactions;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Test.Builders;
using Nethermind.EthereumClassic.Mining;
using Nethermind.Evm.State;
using Nethermind.Logging;
using Nethermind.Specs.ChainSpecStyle;
using NSubstitute;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class BlockProducerTests
{
    private const ulong ParentGasLimit = 8_000_000;
    private const ulong MaxStep = ParentGasLimit / 1024 - 1;

    [TestCase(null, ParentGasLimit)]
    [TestCase(30_000_000ul, ParentGasLimit + MaxStep)]
    [TestCase(1_000_000ul, ParentGasLimit - MaxStep)]
    [TestCase(ParentGasLimit + 100, ParentGasLimit + 100)]
    public async Task Moves_the_gas_limit_towards_the_target(ulong? target, ulong expected)
    {
        IBlockchainProcessor processor = Substitute.For<IBlockchainProcessor>();
        processor.Process(default!, default, default!, default).ReturnsForAnyArgs(call => call.Arg<Block>());
        IWorldState state = Substitute.For<IWorldState>();
        state.HasStateForTargetBlock(default!).ReturnsForAnyArgs(true);
        EtchashBlockProducer producer = new(
            EmptyTxSource.Instance,
            processor,
            state,
            Substitute.For<IBlockTree>(),
            new ManualTimestamper(),
            new ChainSpecBasedSpecProvider(EtcNetworks.Mainnet()),
            new BlocksConfig { TargetBlockGasLimit = target },
            Substitute.For<ISealer>(),
            Substitute.For<IDifficultyCalculator>(),
            LimboLogs.Instance);
        BlockHeader parent = Build.A.BlockHeader.WithNumber(20_000_000).WithGasLimit(ParentGasLimit).TestObject;

        Block? block = await producer.BuildBlock(parent, flags: IBlockProducer.Flags.DontSeal);

        Assert.That(block!.GasLimit, Is.EqualTo(expected));
    }
}
