// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using FluentAssertions;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Test;

[TestFixture]
public class EtchashHintBasedCacheTests
{
    [Test]
    public void Hint_AddsAndRemovesEpochRefsPerGuid()
    {
        EtchashHintBasedCache cache = new(_ => new TestDataSet());
        Guid firstGuid = Guid.NewGuid();
        Guid secondGuid = Guid.NewGuid();
        EtchashCacheEpoch epoch = new(DagEpoch: 195, SeedEpoch: 390);

        cache.Hint(firstGuid, [epoch]);
        cache.Hint(secondGuid, [epoch]);

        cache.CachedEpochsCount.Should().Be(1);
        cache.Get(epoch).Should().NotBeNull();

        cache.Hint(firstGuid, []);
        cache.CachedEpochsCount.Should().Be(1);
        cache.Get(epoch).Should().NotBeNull();

        cache.Hint(secondGuid, []);
        cache.CachedEpochsCount.Should().Be(0);
        cache.Get(epoch).Should().BeNull();
    }

    [Test]
    public void Keeps_apart_the_epochs_of_an_unaligned_transition_that_share_a_seed()
    {
        EtchashHintBasedCache cache = new(_ => new TestDataSet());
        // With ecip1099Transition at 60,005: Ethash's epoch at block 60,004 and Etchash's at block 60,005.
        EtchashCacheEpoch ethash = new(DagEpoch: 2, SeedEpoch: 2);
        EtchashCacheEpoch etchash = new(DagEpoch: 1, SeedEpoch: 2);

        cache.Hint(Guid.Empty, [ethash]);
        using EtchashHintBasedCache.Lease ethashLease = cache.Acquire(ethash);
        cache.Hint(Guid.Empty, [etchash]);
        using EtchashHintBasedCache.Lease etchashLease = cache.Acquire(etchash);

        etchashLease.DataSet.Should().NotBeSameAs(ethashLease.DataSet);
    }

    [Test]
    public void Hint_ReusesRecentlyReleasedEpoch()
    {
        int builds = 0;
        EtchashHintBasedCache cache = new(_ =>
        {
            builds++;
            return new TestDataSet();
        });

        Guid guid = Guid.NewGuid();
        EtchashCacheEpoch epoch = new(DagEpoch: 195, SeedEpoch: 390);

        cache.Hint(guid, [epoch]);
        IEthashDataSet? firstDataSet = cache.Get(epoch);
        cache.Hint(guid, []);
        cache.Hint(guid, [epoch]);

        cache.Get(epoch).Should().BeSameAs(firstDataSet);
        builds.Should().Be(1);
    }

    [Test]
    public void Acquire_KeepsEpochWhileAnotherHintReplacesIt()
    {
        EtchashHintBasedCache cache = new(_ => new TestDataSet());
        EtchashCacheEpoch first = new(DagEpoch: 195, SeedEpoch: 390);
        EtchashCacheEpoch second = new(DagEpoch: 196, SeedEpoch: 392);

        // Two validations sharing Guid.Empty: the second one's hint releases the first epoch.
        cache.Hint(Guid.Empty, [first]);
        using (EtchashHintBasedCache.Lease lease = cache.Acquire(first))
        {
            cache.Hint(Guid.Empty, [second]);

            cache.Get(first).Should().NotBeNull();
            lease.DataSet.Should().BeSameAs(cache.Get(first));
        }

        cache.Get(first).Should().BeNull();
        cache.Get(second).Should().NotBeNull();
    }

    [Test]
    public void Acquire_BuildsAnUnhintedEpochAndReleasesItOnDispose()
    {
        int builds = 0;
        EtchashHintBasedCache cache = new(_ =>
        {
            builds++;
            return new TestDataSet();
        });
        EtchashCacheEpoch epoch = new(DagEpoch: 195, SeedEpoch: 390);

        EtchashHintBasedCache.Lease lease = cache.Acquire(epoch);
        lease.DataSet.Should().NotBeNull();
        cache.CachedEpochsCount.Should().Be(1);

        lease.Dispose();
        lease.Dispose();

        cache.CachedEpochsCount.Should().Be(0);
        builds.Should().Be(1);
    }

    [Test]
    public void Hint_RejectsOverlyWideRanges()
    {
        EtchashHintBasedCache cache = new(_ => new TestDataSet());
        EtchashCacheEpoch[] epochs = Enumerable.Range(0, 12)
            .Select(i => new EtchashCacheEpoch((uint)i, (uint)i))
            .ToArray();

        Action act = () => cache.Hint(Guid.NewGuid(), epochs);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Hint too wide");
    }

    [Test]
    public void Dispose_Disposes_Cached_And_Recently_Released_Datasets()
    {
        List<TestDataSet> created = [];
        EtchashHintBasedCache cache = new(_ =>
        {
            TestDataSet dataSet = new();
            created.Add(dataSet);
            return dataSet;
        });

        Guid guid = Guid.NewGuid();
        EtchashCacheEpoch active = new(DagEpoch: 195, SeedEpoch: 390);
        EtchashCacheEpoch released = new(DagEpoch: 196, SeedEpoch: 392);

        cache.Hint(guid, [released]);
        cache.Get(released);
        cache.Hint(guid, [active]); // released moves into the recent pool
        cache.Get(active);

        created.Should().HaveCount(2);
        cache.Dispose();

        created.Should().AllSatisfy(ds => ds.DisposeCount.Should().Be(1));
    }

    [Test]
    public void Hint_Across_Ecip1099_Transition_Builds_Both_Sides()
    {
        const ulong ecip1099Transition = 11_700_000;
        EtchashEpochCalculator calculator = new(ecip1099Transition);
        EtchashHintBasedCache cache = new(epoch => new TestDataSet(epoch.SeedEpoch));
        IReadOnlyList<EtchashCacheEpoch> epochs =
            calculator.GetCacheEpochs(ecip1099Transition - 1, ecip1099Transition);

        cache.Hint(Guid.NewGuid(), epochs);

        cache.CachedEpochsCount.Should().Be(2);
        ((TestDataSet)cache.Get(epochs[0])!).SeedEpoch.Should().Be(389);
        ((TestDataSet)cache.Get(epochs[1])!).SeedEpoch.Should().Be(390);
    }

    private sealed class TestDataSet : IEthashDataSet
    {
        public TestDataSet(uint seedEpoch = 0) => SeedEpoch = seedEpoch;

        public uint SeedEpoch { get; }

        public int DisposeCount { get; private set; }

        public uint Size => 0;

        public uint[] CalcDataSetItem(uint i) => [];

        public void Dispose() => DisposeCount++;
    }
}
