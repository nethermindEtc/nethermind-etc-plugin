// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;
using Nethermind.Core;
using Nethermind.Specs;
using Nethermind.Specs.ChainSpecStyle;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Chain spec engine parameters for Ethereum Classic (ETC) using the Etchash algorithm.
/// Inherits from EthashChainSpecEngineParametersBase but reimplements IChainSpecEngineParameters
/// to customize Fork ID calculation per ECIP-1082/ECIP-1091.
/// </summary>
public class EtchashChainSpecEngineParameters : EthashChainSpecEngineParametersBase, IChainSpecEngineParameters
{
    // Reimplemented to match "Etchash" engine section in chainspec
    string? IChainSpecEngineParameters.EngineName => "Etchash";

    // Use "Etchash" seal engine type to disable EthashPlugin and let
    // EthereumClassicPlugin be the sole IConsensusPlugin
    string? IChainSpecEngineParameters.SealEngineType => "Etchash";

    /// <summary>
    /// Block number at which ECIP-1099 (Thanos/Etchash) activates.
    /// After this block, epoch length changes from 30000 to 60000.
    /// For ETC mainnet, this is block 11,700,000. Absent, the chain keeps Ethash.
    /// </summary>
    public ulong? Ecip1099Transition { get; set; }

    /// <summary>
    /// Block number for EIP-3855 (PUSH0 opcode) - Spiral fork.
    /// ETC uses block-based transitions unlike post-merge ETH which uses timestamps.
    /// </summary>
    public ulong? Eip3855Transition { get; set; }

    /// <summary>
    /// Block number for EIP-3860 (initcode size limit) - Spiral fork.
    /// ETC uses block-based transitions unlike post-merge ETH which uses timestamps.
    /// </summary>
    public ulong? Eip3860Transition { get; set; }

    /// <summary>
    /// Block number for EIP-3651 (warm COINBASE) - Spiral fork.
    /// ETC uses block-based transitions unlike post-merge ETH which uses timestamps.
    /// </summary>
    public ulong? Eip3651Transition { get; set; }

    /// <summary>
    /// Block from which EIP-1559 applies with the base fee pinned at zero (ECIP-1131, Wasp). The chainspec's
    /// <c>eip1559Transition</c> only marks Mystique, which did not adopt it, in the fork id.
    /// </summary>
    public ulong? Ecip1131Transition { get; set; }

    /// <summary>
    /// ECIP-1017 era length in blocks.
    /// ETC mainnet: 5,000,000. Mordor testnet: 2,000,000.
    /// </summary>
    public ulong Ecip1017EraRounds { get; set; }

    /// <summary>
    /// Block at which Die Hard activates (ECIP-1010: the difficulty bomb pauses).
    /// Absent, the bomb grows as in Homestead. ETC mainnet: 3,000,000.
    /// </summary>
    public ulong? DieHardTransition { get; set; }

    /// <summary>
    /// Block at which Gotham activates: the bomb paused at Die Hard resumes, delayed by the periods of the pause, and
    /// the block rewards follow the eras of ECIP-1017. Absent, neither happens. ETC mainnet: 5,000,000.
    /// </summary>
    public ulong? GothamTransition { get; set; }

    /// <summary>
    /// Block at which ECIP-1041 activates (difficulty bomb removal).
    /// Absent, the bomb stays. ETC mainnet: 5,900,000.
    /// </summary>
    public ulong? Ecip1041Transition { get; set; }

    /// <summary>
    /// Per ECIP-1082/ECIP-1091: Block reward reductions (ECIP-1017) should NOT affect Fork ID.
    /// This override excludes BlockReward entries from fork transitions.
    /// </summary>
    void IChainSpecEngineParameters.AddTransitions(SortedSet<ulong> blockNumbers, SortedSet<ulong> timestamps)
    {
        if (DifficultyBombDelays is not null)
        {
            foreach ((ulong blockNumber, _) in DifficultyBombDelays)
            {
                blockNumbers.Add(blockNumber);
            }
        }

        // BlockReward changes are intentionally NOT added to fork transitions per ECIP-1082

        if (HomesteadTransition is not null) blockNumbers.Add(HomesteadTransition.Value);
        if (DaoHardforkTransition is not null) blockNumbers.Add(DaoHardforkTransition.Value);
        if (Eip100bTransition is not null) blockNumbers.Add(Eip100bTransition.Value);
        if (DieHardTransition is not null) blockNumbers.Add(DieHardTransition.Value);
        if (GothamTransition is not null) blockNumbers.Add(GothamTransition.Value);
        if (Ecip1041Transition is not null) blockNumbers.Add(Ecip1041Transition.Value);
        if (Ecip1099Transition is not null) blockNumbers.Add(Ecip1099Transition.Value);
        if (Eip3651Transition is not null) blockNumbers.Add(Eip3651Transition.Value);
        if (Eip3855Transition is not null) blockNumbers.Add(Eip3855Transition.Value);
        if (Eip3860Transition is not null) blockNumbers.Add(Eip3860Transition.Value);
        if (Ecip1131Transition is not null) blockNumbers.Add(Ecip1131Transition.Value);
    }

    void IChainSpecEngineParameters.ApplyToChainSpec(ChainSpec chainSpec)
    {
        // ETC doesn't have Muir Glacier, Arrow Glacier, or Gray Glacier
        chainSpec.MuirGlacierNumber = null;
        chainSpec.ArrowGlacierBlockNumber = null;
        chainSpec.GrayGlacierBlockNumber = null;
        chainSpec.HomesteadBlockNumber = HomesteadTransition;
        chainSpec.DaoForkBlockNumber = DaoHardforkTransition;
    }

    void IChainSpecEngineParameters.ApplyToReleaseSpec(ReleaseSpec spec, ulong startBlock, ulong? startTimestamp)
    {
        // Call base implementation first (sets BlockReward, etc.)
        base.ApplyToReleaseSpec(spec, startBlock, startTimestamp);

        // EtchashDifficultyCalculator computes the bomb from the Die Hard, Gotham and ECIP-1041 transitions, not from
        // DifficultyBombDelays.
        spec.DifficultyBombDelay = 0;

        // Mystique did not adopt EIP-1559 (its eip1559Transition only marks the fork id); ECIP-1131 adopts it with the
        // base fee pinned at zero.
        spec.IsEip1559Enabled = startBlock >= (Ecip1131Transition ?? ulong.MaxValue);
        spec.Eip1559TransitionBlock = Ecip1131Transition ?? ulong.MaxValue;
        if (spec.IsEip1559Enabled)
        {
            spec.BaseFeeCalculator = ZeroBaseFeeCalculator.Instance;
            spec.ForkBaseFee = 0;
            spec.ElasticityMultiplier = 1;
        }

        // Spiral fork (block-based transitions for ETC)
        // EIP-3855: PUSH0 opcode
        if (Eip3855Transition is not null)
        {
            spec.IsEip3855Enabled = startBlock >= Eip3855Transition.Value;
        }

        // EIP-3860: Initcode size limit
        if (Eip3860Transition is not null)
        {
            spec.IsEip3860Enabled = startBlock >= Eip3860Transition.Value;
        }

        // EIP-3651: Warm COINBASE
        if (Eip3651Transition is not null)
        {
            spec.IsEip3651Enabled = startBlock >= Eip3651Transition.Value;
        }
    }
}
