// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Nethermind.EthereumClassic;

internal sealed class EtchashEpochCalculator
{
    private const ulong EtchashEpochLength = 60_000;

    private readonly ulong _ecip1099Transition;
    private readonly uint _transitionEpoch;

    public EtchashEpochCalculator(ulong ecip1099Transition)
    {
        _ecip1099Transition = ecip1099Transition;
        _transitionEpoch = (uint)(ecip1099Transition / EthashBase.EpochLength);
    }

    public uint TransitionEpoch => _transitionEpoch;

    public EtchashCacheEpoch GetCacheEpoch(ulong blockNumber)
    {
        uint dagEpoch = GetDagEpoch(blockNumber);
        return new EtchashCacheEpoch(dagEpoch, GetSeedEpoch(dagEpoch, blockNumber >= _ecip1099Transition));
    }

    public IReadOnlyList<EtchashCacheEpoch> GetCacheEpochs(ulong startBlock, ulong endBlock, int maxEpochs = int.MaxValue)
    {
        if (endBlock < startBlock)
            throw new ArgumentOutOfRangeException(nameof(endBlock), "End block must be greater than or equal to start block.");

        List<EtchashCacheEpoch> epochs = [];

        if (startBlock < _ecip1099Transition)
        {
            ulong preTransitionEnd = Math.Min(endBlock, _ecip1099Transition - 1);
            if (preTransitionEnd >= startBlock)
            {
                uint startEpoch = GetDagEpoch(startBlock);
                uint endEpoch = GetDagEpoch(preTransitionEnd);
                for (uint epoch = startEpoch; epoch <= endEpoch; epoch++)
                {
                    AddEpoch(epochs, new EtchashCacheEpoch(epoch, epoch), maxEpochs);
                }
            }
        }

        if (endBlock >= _ecip1099Transition)
        {
            ulong postTransitionStart = Math.Max(startBlock, _ecip1099Transition);
            uint startEpoch = GetDagEpoch(postTransitionStart);
            uint endEpoch = GetDagEpoch(endBlock);
            for (uint epoch = startEpoch; epoch <= endEpoch; epoch++)
            {
                AddEpoch(epochs, new EtchashCacheEpoch(epoch, GetSeedEpoch(epoch, ecip1099Active: true)), maxEpochs);
            }
        }

        return epochs;
    }

    private static void AddEpoch(List<EtchashCacheEpoch> epochs, EtchashCacheEpoch epoch, int maxEpochs)
    {
        // Ethash's last epoch before an ECIP-1099 transition that is not a multiple of 60,000 can be the same as
        // Etchash's first.
        if (epochs.Contains(epoch))
            return;

        if (epochs.Count >= maxEpochs)
            throw new InvalidOperationException("Hint too wide");

        epochs.Add(epoch);
    }

    /// <summary>
    /// The Ethash epoch of 30,000 blocks before ECIP-1099, and from it on the Etchash epoch of 60,000 blocks counted
    /// from block 0, as ECIP-1099 defines it whatever its activation block.
    /// </summary>
    private uint GetDagEpoch(ulong blockNumber) =>
        (uint)(blockNumber / (blockNumber < _ecip1099Transition ? EthashBase.EpochLength : EtchashEpochLength));

    private static uint GetSeedEpoch(uint dagEpoch, bool ecip1099Active) =>
        ecip1099Active ? dagEpoch * 2 : dagEpoch;
}
