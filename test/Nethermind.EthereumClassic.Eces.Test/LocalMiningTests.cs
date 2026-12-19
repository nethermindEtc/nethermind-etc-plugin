// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Config;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Exceptions;
using Nethermind.EthereumClassic.Config;
using Nethermind.EthereumClassic.Mining;
using Nethermind.Int256;
using Nethermind.KeyStore.Config;
using Nethermind.Logging;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class LocalMiningTests
{
    private static readonly ulong DataSizeOfEpoch0 = EthashBase.GetDataSize(0);

    // A hash over the cache computes 128 of the dataset's items.
    private static readonly ulong BuildCostInHashes = DataSizeOfEpoch0 / EthashBase.HashBytes / 128;

    // Built once: its dataset of epoch 0 takes a gigabyte.
    private static readonly Etchash Miner = new(LimboLogs.Instance, ecip1099Transition: 0);

    [TestCase(0, 18, 17)]
    [TestCase(0, 2, 1)]
    [TestCase(0, 1, 1)]
    [TestCase(4, 18, 4)]
    [TestCase(32, 2, 32)]
    public void Takes_the_configured_threads_or_one_per_core_but_one(int configured, int cores, int threads) =>
        Assert.That(LocalEtchashSealer.ThreadsFor(configured, cores), Is.EqualTo(threads));

    [Test]
    public void Refuses_negative_threads()
    {
        InitializeEtcPlugin step = new(
            new EtcMiningConfig { Mode = EtcMiningMode.Local, Coinbase = TestAddress, Threads = -1 },
            new KeyStoreConfig());

        Assert.That(() => step.Execute(CancellationToken.None), Throws.TypeOf<InvalidConfigurationException>()
            .With.Message.Contains("EtcMining.Threads"));
    }

    [Test]
    public void Builds_the_dataset_items_the_cache_computes()
    {
        using EthashCache cache = new(EthashBase.GetCacheSize(0), EthashBase.GetSeedHash(0).Bytes);
        EthashDataSet dataSet = new(1_024 * EthashBase.HashBytes, cache, threads: 4);
        uint[] fromCache = new uint[EthashBase.WordsInHash];
        uint[] fromDataSet = new uint[EthashBase.WordsInHash];

        foreach (uint i in (uint[])[0, 1, 511, 1_023])
        {
            cache.CalcDataSetItem(i, fromCache);
            dataSet.CalcDataSetItem(i, fromDataSet);
            Assert.That(fromDataSet, Is.EqualTo(fromCache), $"item {i}");
        }
    }

    [TestCase(-1, false)]
    [TestCase(0, true)]
    public void Builds_the_dataset_when_a_block_costs_more_hashes_over_the_cache(int offset, bool worthBuilding) =>
        Assert.That(Etchash.IsDataSetWorthBuilding(BuildCostInHashes + (ulong)(long)offset, DataSizeOfEpoch0), Is.EqualTo(worthBuilding));

    // 131,072, the minimum difficulty, builds the full dataset of epoch 0; 1 keeps the cache.
    [TestCase(131_072ul, 4)]
    [TestCase(1ul, 1)]
    [TestCase(1ul, 3)]
    public void Mines_a_seal_the_seal_validation_accepts(ulong difficulty, int threads)
    {
        BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, TestAddress, difficulty, 1, 8_000_000, 1, []);

        (Hash256 mixHash, ulong nonce) = Miner.Mine(header, startNonce: null, threads, CancellationToken.None);
        header.MixHash = mixHash;
        header.Nonce = nonce;

        Assert.That(new Etchash(LimboLogs.Instance, ecip1099Transition: 0).Validate(header), Is.True);
    }

    [Test]
    public void Stops_every_thread_when_cancelled()
    {
        BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, TestAddress, UInt256.MaxValue, 1, 8_000_000, 1, []);
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

        Assert.That(() => Miner.Mine(header, startNonce: null, threads: 3, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    private static readonly Address TestAddress = new("0x0000000000000000000000000000000000000001");
}
