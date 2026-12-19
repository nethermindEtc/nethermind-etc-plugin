// SPDX-FileCopyrightText: 2024 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

// This file is a standalone copy of EthashChainSpecEngineParameters from Nethermind.Consensus.Ethash
// to enable the ETC plugin to be distributed independently via NuGet. Unlike upstream, an absent
// HomesteadTransition or Eip100bTransition means never, not block 0.

using System.Collections.Generic;
using System.Linq;
using Nethermind.Core;
using Nethermind.Int256;
using Nethermind.Specs;
using Nethermind.Specs.ChainSpecStyle;
using Nethermind.Specs.ChainSpecStyle.Json;
using System.Text.Json.Serialization;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Base chain spec engine parameters for Ethash-based chains.
/// This is a standalone copy to avoid dependency on Nethermind.Consensus.Ethash.
/// </summary>
public class EthashChainSpecEngineParametersBase : IChainSpecEngineParameters
{
    public virtual string? EngineName => SealEngineType;
    public virtual string? SealEngineType => Core.SealEngineType.Ethash;

    /// <summary>Homestead's difficulty formula; never when absent.</summary>
    public ulong? HomesteadTransition { get; set; }
    public ulong? DaoHardforkTransition { get; set; }
    public Address? DaoHardforkBeneficiary { get; set; }
    public Address[] DaoHardforkAccounts { get; set; } = [];
    /// <summary>EIP-100's difficulty adjustment for uncles; never when absent.</summary>
    public ulong? Eip100bTransition { get; set; }
    public ulong? FixedDifficulty { get; set; }
    public ulong DifficultyBoundDivisor { get; set; } = 0x0800;
    public ulong DurationLimit { get; set; } = 13;
    public UInt256 MinimumDifficulty { get; set; } = 0;

    [JsonConverter(typeof(BlockRewardConverter))]
    public SortedDictionary<ulong, UInt256>? BlockReward { get; set; }
    [JsonConverter(typeof(DifficultyBombDelaysConverter))]
    public IDictionary<ulong, ulong>? DifficultyBombDelays { get; set; }

    public virtual void AddTransitions(SortedSet<ulong> blockNumbers, SortedSet<ulong> timestamps)
    {
        if (DifficultyBombDelays is not null)
        {
            foreach ((ulong blockNumber, _) in DifficultyBombDelays)
            {
                blockNumbers.Add(blockNumber);
            }
        }

        if (BlockReward is not null)
        {
            foreach ((ulong blockNumber, _) in BlockReward)
            {
                blockNumbers.Add(blockNumber);
            }
        }

        if (HomesteadTransition is not null) blockNumbers.Add(HomesteadTransition.Value);
        if (DaoHardforkTransition is not null) blockNumbers.Add(DaoHardforkTransition.Value);
        if (Eip100bTransition is not null) blockNumbers.Add(Eip100bTransition.Value);
    }

    public virtual void ApplyToReleaseSpec(ReleaseSpec spec, ulong startBlock, ulong? startTimestamp)
    {
        SetDifficultyBombDelays(spec, startBlock);

        spec.IsEip2Enabled = HomesteadTransition <= startBlock;
        spec.IsEip7Enabled = HomesteadTransition <= startBlock;
        spec.IsEip100Enabled = Eip100bTransition <= startBlock;
        spec.DifficultyBoundDivisor = DifficultyBoundDivisor;
        spec.FixedDifficulty = FixedDifficulty;
    }

    private void SetDifficultyBombDelays(ReleaseSpec spec, ulong startBlock)
    {
        if (BlockReward is not null)
        {
            foreach (KeyValuePair<ulong, UInt256> blockReward in BlockReward)
            {
                if (blockReward.Key <= startBlock)
                {
                    spec.BlockReward = blockReward.Value;
                }
            }
        }

        if (DifficultyBombDelays is not null)
        {
            foreach (KeyValuePair<ulong, ulong> bombDelay in DifficultyBombDelays)
            {
                if (bombDelay.Key <= startBlock)
                {
                    spec.DifficultyBombDelay += bombDelay.Value;
                }
            }
        }
    }

    public virtual void ApplyToChainSpec(ChainSpec chainSpec)
    {
        chainSpec.MuirGlacierNumber = DifficultyBombDelays?.Keys.Skip(2).FirstOrDefault();
        chainSpec.ArrowGlacierBlockNumber = DifficultyBombDelays?.Keys.Skip(4).FirstOrDefault();
        chainSpec.GrayGlacierBlockNumber = DifficultyBombDelays?.Keys.Skip(5).FirstOrDefault();
        chainSpec.HomesteadBlockNumber = HomesteadTransition;
        chainSpec.DaoForkBlockNumber = DaoHardforkTransition;
    }
}
