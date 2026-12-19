// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using FluentAssertions;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Test;

[TestFixture]
public class EtchashEpochCalculatorTests
{
    private const ulong Ecip1099Transition = 11_700_000;

    private readonly EtchashEpochCalculator _calculator = new(Ecip1099Transition);

    [Test]
    public void GetCacheEpoch_BeforeTransition_UsesEthashEpochAsSeed()
    {
        _calculator.GetCacheEpoch(Ecip1099Transition - 1)
            .Should().Be(new EtchashCacheEpoch(DagEpoch: 389, SeedEpoch: 389));
    }

    [Test]
    public void GetCacheEpoch_AtTransition_UsesHalvedDagEpochAndDoubledSeed()
    {
        _calculator.GetCacheEpoch(Ecip1099Transition)
            .Should().Be(new EtchashCacheEpoch(DagEpoch: 195, SeedEpoch: 390));
    }

    [TestCase(59_999UL, 0U)]
    [TestCase(60_000UL, 1U)]
    [TestCase(89_999UL, 1U)]
    public void GetCacheEpoch_AfterUnalignedTransition_CountsFromBlockZero(ulong blockNumber, uint dagEpoch)
    {
        new EtchashEpochCalculator(30_000).GetCacheEpoch(blockNumber)
            .Should().Be(new EtchashCacheEpoch(DagEpoch: dagEpoch, SeedEpoch: dagEpoch * 2));
    }

    [Test]
    public void GetCacheEpochs_CrossingTransition_ReturnsBothSides()
    {
        _calculator.GetCacheEpochs(Ecip1099Transition - 1, Ecip1099Transition)
            .Should().Equal(
                new EtchashCacheEpoch(DagEpoch: 389, SeedEpoch: 389),
                new EtchashCacheEpoch(DagEpoch: 195, SeedEpoch: 390));
    }

    [Test]
    public void GetCacheEpochs_AfterTransition_SkipsUnusedOddSeedEpochs()
    {
        _calculator.GetCacheEpochs(Ecip1099Transition, Ecip1099Transition + 120_000)
            .Should().Equal(
                new EtchashCacheEpoch(DagEpoch: 195, SeedEpoch: 390),
                new EtchashCacheEpoch(DagEpoch: 196, SeedEpoch: 392),
                new EtchashCacheEpoch(DagEpoch: 197, SeedEpoch: 394));
    }

    [Test]
    public void GetCacheEpochs_AcrossUnalignedTransitions_ListsEachEpochOnce()
    {
        new EtchashEpochCalculator(30_000).GetCacheEpochs(0, 59_999)
            .Should().Equal(new EtchashCacheEpoch(DagEpoch: 0, SeedEpoch: 0));
        new EtchashEpochCalculator(60_005).GetCacheEpochs(60_000, 60_005)
            .Should().Equal(
                new EtchashCacheEpoch(DagEpoch: 2, SeedEpoch: 2),
                new EtchashCacheEpoch(DagEpoch: 1, SeedEpoch: 2));
    }

    [Test]
    public void GetCacheEpochs_RejectsOverlyWideRangesBeforeAllocatingAllEpochs()
    {
        Action act = () => _calculator.GetCacheEpochs(0, 330_000, maxEpochs: 11);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Hint too wide");
    }
}
