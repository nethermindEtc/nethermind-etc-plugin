// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Threading;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Logging;
using Nethermind.Serialization.Rlp;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Etchash (ECIP-1099): epoch length doubles from 30,000 to 60,000 blocks post-transition.
/// Uses standalone Ethash implementation to enable independent plugin distribution.
/// </summary>
internal class Etchash : IEthash
{
    private readonly ILogger _logger;
    private readonly EtchashEpochCalculator _epochCalculator;
    private readonly EtchashHintBasedCache _cache;

    public Etchash(ILogManager logManager, ulong ecip1099Transition)
    {
        _logger = logManager.GetClassLogger<Etchash>();
        _epochCalculator = new EtchashEpochCalculator(ecip1099Transition);
        _cache = new EtchashHintBasedCache(BuildCache);
        if (_logger.IsInfo)
        {
            _logger.Info(ecip1099Transition == ulong.MaxValue
                ? "Etchash initialized without ECIP-1099: the chain keeps Ethash's epochs"
                : $"Etchash initialized with ECIP-1099 transition at block {ecip1099Transition} (epoch {_epochCalculator.TransitionEpoch})");
        }
    }

    public void HintRange(Guid guid, ulong start, ulong end)
    {
        _cache.Hint(guid, _epochCalculator.GetCacheEpochs(start, end, EtchashHintBasedCache.MaxHintEpochs));
    }

    public bool Validate(BlockHeader header)
    {
        EtchashCacheEpoch cacheEpoch = _epochCalculator.GetCacheEpoch(header.Number);
        using EtchashHintBasedCache.Lease lease = AcquireDataSet(cacheEpoch, header.Number);

        ulong dataSize = EthashBase.GetDataSize(cacheEpoch.DagEpoch);
        var headerHash = Keccak.Compute(new HeaderDecoder().Encode(header, RlpBehaviors.ForSealing));
        (_, ValueHash256 result, bool mixHashOk) = EthashBase.Hashimoto(dataSize, lease.DataSet, headerHash, header.MixHash, header.Nonce);
        bool meetsTarget = EthashBase.IsValidPoWResult(mixHashOk, result.Bytes, header.Difficulty);

        if (!meetsTarget && _logger.IsWarn)
            _logger.Warn($"Etchash validation failed for block {header.Number}, dagEpoch {cacheEpoch.DagEpoch}, difficulty {header.Difficulty}");

        return meetsTarget;
    }

    public (Hash256, ulong) Mine(BlockHeader header, ulong? startNonce) =>
        Mine(header, startNonce, CancellationToken.None);

    public (Hash256, ulong) Mine(BlockHeader header, ulong? startNonce, CancellationToken cancellationToken)
    {
        EtchashCacheEpoch cacheEpoch = _epochCalculator.GetCacheEpoch(header.Number);
        using EtchashHintBasedCache.Lease lease = AcquireDataSet(cacheEpoch, header.Number);
        IEthashDataSet dataSet = lease.DataSet;

        var headerHash = Keccak.Compute(new HeaderDecoder().Encode(header, RlpBehaviors.ForSealing));
        ulong nonce = startNonce ?? (ulong)Random.Shared.NextInt64();
        ulong dataSize = EthashBase.GetDataSize(cacheEpoch.DagEpoch);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (byte[]? mix, ValueHash256 result, bool ok) = EthashBase.Hashimoto(dataSize, dataSet, headerHash, null, nonce);
            if (EthashBase.IsValidMiningResult(mix, ok, result.Bytes, header.Difficulty))
                return (new Hash256(mix), nonce);

            nonce++;
        }
    }

    // The hint keeps the most recently used epoch cached after the lease is released.
    private EtchashHintBasedCache.Lease AcquireDataSet(EtchashCacheEpoch cacheEpoch, ulong blockNumber)
    {
        HintRange(Guid.Empty, blockNumber, blockNumber);
        return _cache.Acquire(cacheEpoch);
    }

    private static IEthashDataSet BuildCache(EtchashCacheEpoch epoch) =>
        new EthashCache(EthashBase.GetCacheSize(epoch.DagEpoch), EthashBase.GetSeedHash(epoch.SeedEpoch).Bytes);
}
