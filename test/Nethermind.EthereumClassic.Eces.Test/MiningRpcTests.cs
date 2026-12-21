// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Test.Builders;
using Nethermind.EthereumClassic.Config;
using Nethermind.EthereumClassic.Mining;
using Nethermind.Int256;
using Nethermind.Logging;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class MiningRpcTests
{
    private static readonly Address Coinbase = new("0x00000000000000000000000000000000000000aa");

    [TestCase(EtcMiningMode.Local, true)]
    [TestCase(EtcMiningMode.Remote, true)]
    [TestCase(EtcMiningMode.Manual, false)]
    public void Reports_the_coinbase_and_whether_the_node_mines(EtcMiningMode mode, bool mining)
    {
        EtcMiningRpcModule module = new(mode, Coinbase, new MiningHashrateTracker(), Timestamper.Default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(module.eth_coinbase().Data, Is.EqualTo(Coinbase));
            Assert.That(module.eth_mining().Data, Is.EqualTo(mining));
        }
    }

    [Test]
    public void Reports_the_hashrate_of_the_tracker()
    {
        MiningHashrateTracker hashrates = new();
        hashrates.Submit("a", 1_000, Timestamper.Default.UnixTime.MillisecondsLong);
        hashrates.Submit("b", 234, Timestamper.Default.UnixTime.MillisecondsLong);

        Assert.That(new EtcMiningRpcModule(EtcMiningMode.Remote, Coinbase, hashrates, Timestamper.Default).eth_hashrate().Data,
            Is.EqualTo((UInt256)1_234));
    }

    [Test]
    public void Counts_the_hashes_of_a_cancelled_search()
    {
        BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, Coinbase, 100_000, 1, 8_000_000, 1, []);
        Etchash.MiningProgress progress = new();
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(300));

        try
        {
            new Etchash(LimboLogs.Instance, ecip1099Transition: 0).Mine(header, startNonce: 0, threads: 2, cancellation.Token, progress);
        }
        catch (OperationCanceledException)
        {
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(progress.Hashes, Is.GreaterThan(0));
            Assert.That(progress.Elapsed, Is.GreaterThan(TimeSpan.Zero));
        }
    }

    [Test]
    public async Task Reports_the_hashrate_of_the_local_miner()
    {
        MiningHashrateTracker hashrates = new();
        LocalEtchashSealer sealer = new(new Etchash(LimboLogs.Instance, ecip1099Transition: 0), Coinbase, threads: 2, hashrates, Timestamper.Default, LimboLogs.Instance, reportEvery: TimeSpan.Zero);
        Block block = Build.A.Block.WithNumber(1).WithDifficulty(1_000).WithBeneficiary(Coinbase).TestObject;

        await sealer.SealBlock(block, CancellationToken.None);

        Assert.That(hashrates.GetTotal(Timestamper.Default.UnixTime.MillisecondsLong), Is.GreaterThan(UInt256.Zero));
    }
}
