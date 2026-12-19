// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Consensus.Rewards;
using Nethermind.Core;
using Nethermind.Core.Test.Builders;
using Nethermind.Int256;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class EtcRewardCalculatorTests
{
    private static readonly UInt256 Ether = 1_000_000_000_000_000_000;

    [TestCase(4_999_999UL, 5_000UL)]
    [TestCase(5_000_000UL, 3_200UL)]
    [TestCase(6_000_001UL, 2_560UL)]
    public void Applies_the_eras_from_Gotham(ulong block, ulong milliEther)
    {
        EtcRewardCalculator calculator = new(2_000_000, gothamTransition: 5_000_000);

        Assert.That(calculator.CalculateRewards(Build.A.Block.WithNumber(block).TestObject).Single().Value,
            Is.EqualTo(Ether * milliEther / 1000));
    }

    [Test]
    public void Keeps_the_reward_of_the_first_era_without_Gotham()
    {
        EtcRewardCalculator calculator = new(2_000_000, gothamTransition: null);

        Assert.That(calculator.CalculateRewards(Build.A.Block.WithNumber(50_000_000).TestObject).Single().Value, Is.EqualTo(Ether * 5));
    }

    [TestCase(null, 50_000_000UL, 5_000UL, 3_750UL)]
    [TestCase(5_000_000UL, 4_999_999UL, 5_000UL, 3_750UL)]
    [TestCase(5_000_000UL, 6_000_001UL, 2_560UL, 80UL)]
    public void Rewards_an_uncle_by_its_age_in_the_first_era_only(ulong? gotham, ulong block, ulong winnerMilliEther, ulong uncleMilliEther)
    {
        EtcRewardCalculator calculator = new(2_000_000, gotham);
        Block withUncle = Build.A.Block.WithNumber(block)
            .WithUncles(Build.A.BlockHeader.WithNumber(block - 2).WithBeneficiary(TestItem.AddressB).TestObject).TestObject;

        BlockReward[] rewards = calculator.CalculateRewards(withUncle);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rewards[0].Value, Is.EqualTo(Ether * winnerMilliEther / 1000 + Ether * winnerMilliEther / 1000 / 32));
            Assert.That(rewards[1].Value, Is.EqualTo(Ether * uncleMilliEther / 1000));
        }
    }
}
