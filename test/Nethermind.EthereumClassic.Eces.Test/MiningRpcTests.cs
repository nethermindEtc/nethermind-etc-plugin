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

    // A stopped clock: a report never expires during a test, however long the test takes.
    private static ManualTimestamper Clock() => new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    [TestCase(EtcMiningMode.Local, true)]
    [TestCase(EtcMiningMode.Remote, true)]
    [TestCase(EtcMiningMode.Manual, false)]
    public void Reports_the_coinbase_and_whether_the_node_mines(EtcMiningMode mode, bool mining)
    {
        EtcMiningRpcModule module = new(mode, Coinbase, new MiningHashrateTracker(), Clock());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(module.eth_coinbase().Data, Is.EqualTo(Coinbase));
            Assert.That(module.eth_mining().Data, Is.EqualTo(mining));
        }
    }

    [Test]
    public void Reports_the_hashrate_of_the_tracker()
    {
        ManualTimestamper clock = Clock();
        MiningHashrateTracker hashrates = new();
        hashrates.Submit("a", 1_000, clock.UnixTime.MillisecondsLong);
        hashrates.Submit("b", 234, clock.UnixTime.MillisecondsLong);

        Assert.That(new EtcMiningRpcModule(EtcMiningMode.Remote, Coinbase, hashrates, clock).eth_hashrate().Data,
            Is.EqualTo((UInt256)1_234));
    }

    [Test]
    public void Counts_the_hashes_of_a_search()
    {
        BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, Coinbase, UInt256.One, 1, 8_000_000, 1, []);
        Etchash.MiningProgress progress = new();

        new Etchash(LimboLogs.Instance, ecip1099Transition: 0).Mine(header, startNonce: 0, threads: 2, CancellationToken.None, progress);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(progress.Hashes, Is.GreaterThan(0));
            Assert.That(progress.Elapsed, Is.GreaterThan(TimeSpan.Zero));
        }
    }

    [Test]
    public void Records_a_cancelled_search()
    {
        BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, Coinbase, UInt256.One, 1, 8_000_000, 1, []);
        Etchash.MiningProgress progress = new();

        Assert.That(
            () => new Etchash(LimboLogs.Instance, ecip1099Transition: 0).Mine(header, startNonce: 0, threads: 2, new CancellationToken(canceled: true), progress),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(progress.Elapsed, Is.GreaterThan(TimeSpan.Zero));
    }

    [Test]
    public async Task Reports_the_hashrate_of_the_local_miner()
    {
        ManualTimestamper clock = Clock();
        MiningHashrateTracker hashrates = new();
        LocalEtchashSealer sealer = new(new Etchash(LimboLogs.Instance, ecip1099Transition: 0), Coinbase, threads: 2, hashrates, clock, LimboLogs.Instance, reportEvery: TimeSpan.Zero);
        Block block = Build.A.Block.WithNumber(1).WithDifficulty(1_000).WithBeneficiary(Coinbase).TestObject;

        await sealer.SealBlock(block, CancellationToken.None);

        Assert.That(hashrates.GetTotal(clock.UnixTime.MillisecondsLong), Is.GreaterThan(UInt256.Zero));
    }
}
