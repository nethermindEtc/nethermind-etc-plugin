// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics;
using System.Threading;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Int256;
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
    private readonly EthashDataSetStore? _dataSetStore;
    private readonly Lock _miningDataSetLock = new();
    private (EtchashCacheEpoch Epoch, EthashDataSet DataSet)? _miningDataSet;

    /// <param name="dagDir">The directory that keeps the mining datasets, or null to keep them only in memory.</param>
    public Etchash(ILogManager logManager, ulong ecip1099Transition, string? dagDir = null)
    {
        _logger = logManager.GetClassLogger<Etchash>();
        _dataSetStore = dagDir is null ? null : new EthashDataSetStore(dagDir, _logger);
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
        Hash256 headerHash = SealHash(header);
        (_, ValueHash256 result, bool mixHashOk) = EthashBase.Hashimoto(dataSize, lease.DataSet, headerHash, header.MixHash, header.Nonce);
        bool meetsTarget = EthashBase.IsValidPoWResult(mixHashOk, result.Bytes, header.Difficulty);

        if (!meetsTarget && _logger.IsWarn)
            _logger.Warn($"Etchash validation failed for block {header.Number}, dagEpoch {cacheEpoch.DagEpoch}, difficulty {header.Difficulty}");

        return meetsTarget;
    }

    public (Hash256, ulong) Mine(BlockHeader header, ulong? startNonce) =>
        Mine(header, startNonce, threads: 1, CancellationToken.None);

    /// <summary>
    /// Searches nonces from <paramref name="startNonce"/> (or a random one) on <paramref name="threads"/> threads,
    /// each taking every <paramref name="threads"/>-th nonce, until one meets the difficulty. <paramref name="progress"/>
    /// receives the hashes computed and the time spent searching, also when the search is cancelled.
    /// </summary>
    public (Hash256, ulong) Mine(BlockHeader header, ulong? startNonce, int threads, CancellationToken cancellationToken, MiningProgress? progress = null)
    {
        EtchashCacheEpoch cacheEpoch = _epochCalculator.GetCacheEpoch(header.Number);
        ulong dataSize = EthashBase.GetDataSize(cacheEpoch.DagEpoch);
        using EtchashHintBasedCache.Lease lease = AcquireDataSet(cacheEpoch, header.Number);
        IEthashDataSet dataSet = MiningDataSet(cacheEpoch, dataSize, lease.DataSet, header.Difficulty, threads);

        Hash256 headerHash = SealHash(header);
        ulong firstNonce = startNonce ?? (ulong)Random.Shared.NextInt64();
        (Hash256, ulong)? found = null;
        Lock foundLock = new();
        using CancellationTokenSource done = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        long hashes = 0;

        void Search(ulong nonce)
        {
            long searched = 0;
            while (!done.IsCancellationRequested)
            {
                (byte[]? mix, ValueHash256 result, bool ok) = EthashBase.Hashimoto(dataSize, dataSet, headerHash, null, nonce);
                searched++;
                if (EthashBase.IsValidMiningResult(mix, ok, result.Bytes, header.Difficulty))
                {
                    lock (foundLock) found ??= (new Hash256(mix), nonce);
                    done.Cancel();
                    break;
                }

                nonce += (ulong)threads;
            }

            Interlocked.Add(ref hashes, searched);
        }

        long started = Stopwatch.GetTimestamp();

        Thread[] searchers = new Thread[threads];
        for (int i = 0; i < threads; i++)
        {
            ulong first = firstNonce + (ulong)i;
            searchers[i] = new Thread(() => Search(first)) { IsBackground = true, Name = $"Etchash miner {i}" };
            searchers[i].Start();
        }

        foreach (Thread searcher in searchers) searcher.Join();
        progress?.Record(hashes, Stopwatch.GetElapsedTime(started));

        if (found is null) cancellationToken.ThrowIfCancellationRequested();
        return found!.Value;
    }

    /// <summary>
    /// The full dataset of the epoch, read from disk or built once and kept for the blocks that follow, when its build costs less than
    /// the expected search over the cache: a hash computes 128 dataset items from the cache, and a block takes
    /// <c>difficulty</c> hashes on average. Below that, as on chains of difficulty 1, the cache is cheaper.
    /// </summary>
    private IEthashDataSet MiningDataSet(EtchashCacheEpoch epoch, ulong dataSize, IEthashDataSet cache, in UInt256 difficulty, int threads)
    {
        lock (_miningDataSetLock)
        {
            if (_miningDataSet is { } built && built.Epoch == epoch) return built.DataSet;

            if (!IsDataSetWorthBuilding(difficulty, dataSize)) return cache;

            _miningDataSet = null;
            if (_dataSetStore?.TryLoad(epoch, dataSize, cache) is { } saved)
            {
                _miningDataSet = (epoch, saved);
                if (_logger.IsInfo) _logger.Info($"Loaded the Etchash dataset of epoch {epoch.DagEpoch} from {_dataSetStore.PathOf(epoch)}");
                return saved;
            }

            if (_logger.IsInfo) _logger.Info($"Building the Etchash dataset of epoch {epoch.DagEpoch} ({dataSize / (1024 * 1024)} MiB) for mining");
            long started = Stopwatch.GetTimestamp();
            EthashDataSet dataSet = new(dataSize, cache, threads);
            _miningDataSet = (epoch, dataSet);
            if (_logger.IsInfo) _logger.Info($"Built the Etchash dataset of epoch {epoch.DagEpoch} in {Stopwatch.GetElapsedTime(started).TotalSeconds:F1} s");
            _dataSetStore?.Save(epoch, dataSet);
            return dataSet;
        }
    }

    internal static bool IsDataSetWorthBuilding(in UInt256 difficulty, ulong dataSize) =>
        difficulty >= (UInt256)(dataSize / EthashBase.HashBytes / (EthashBase.Accesses * 2));

    /// <summary>The hashes a search computed and the time it took, without building the dataset.</summary>
    internal sealed class MiningProgress
    {
        public long Hashes { get; private set; }

        public TimeSpan Elapsed { get; private set; }

        public void Record(long hashes, TimeSpan elapsed) => (Hashes, Elapsed) = (hashes, elapsed);
    }

    /// <summary>
    /// The hash the seal covers: the header without mixHash and nonce, with a zero base fee from Wasp on, which
    /// Nethermind's own decoder leaves out.
    /// </summary>
    internal static Hash256 SealHash(BlockHeader header) =>
        Keccak.Compute(EtcHeaderDecoder.Instance.Encode(header, RlpBehaviors.ForSealing));

    // The hint keeps the most recently used epoch cached after the lease is released.
    private EtchashHintBasedCache.Lease AcquireDataSet(EtchashCacheEpoch cacheEpoch, ulong blockNumber)
    {
        HintRange(Guid.Empty, blockNumber, blockNumber);
        return _cache.Acquire(cacheEpoch);
    }

    private static IEthashDataSet BuildCache(EtchashCacheEpoch epoch) =>
        new EthashCache(EthashBase.GetCacheSize(epoch.DagEpoch), EthashBase.GetSeedHash(epoch.SeedEpoch).Bytes);
}
