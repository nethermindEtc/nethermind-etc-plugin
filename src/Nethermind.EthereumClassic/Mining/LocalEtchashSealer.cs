// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-License-Identifier: LGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Crypto;
using Nethermind.Int256;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic.Mining;

/// <summary>
/// Sealer that performs local CPU mining using Etchash.
/// </summary>
internal sealed class LocalEtchashSealer : ISealer
{
    private readonly Etchash _ethash;
    private readonly Address _coinbase;
    private readonly int _threads;
    private readonly MiningHashrateTracker _hashrates;
    private readonly ITimestamper _timestamper;
    private readonly TimeSpan _reportEvery;
    private readonly Lock _hashrateLock = new();
    private long _unreportedHashes;
    private TimeSpan _unreportedSearch;
    private readonly ILogger _logger;

    /// <summary>The id under which the miner reports its hashrate to <c>eth_hashrate</c>.</summary>
    internal const string HashrateId = "local";

    /// <param name="reportEvery">
    /// How much search time the hashrate covers when reported. Searches end on each block and each template refresh,
    /// some within microseconds on chains of low difficulty, so a single one says little.
    /// </param>
    public LocalEtchashSealer(
        Etchash ethash,
        Address coinbase,
        int threads,
        MiningHashrateTracker hashrates,
        ITimestamper timestamper,
        ILogManager logManager,
        TimeSpan? reportEvery = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(threads, 1);
        _ethash = ethash ?? throw new ArgumentNullException(nameof(ethash));
        _coinbase = coinbase ?? throw new ArgumentNullException(nameof(coinbase));
        _threads = threads;
        _hashrates = hashrates;
        _timestamper = timestamper;
        _reportEvery = reportEvery ?? TimeSpan.FromSeconds(1);
        _logger = logManager?.GetClassLogger<LocalEtchashSealer>() ?? throw new ArgumentNullException(nameof(logManager));
    }

    /// <summary>The threads for <c>EtcMining.Threads</c>: the value given, or with 0 one per core but one, at least 1.</summary>
    public static int ThreadsFor(int configured, int processorCount) =>
        configured > 0 ? configured : Math.Max(1, processorCount - 1);

    public Address Address => _coinbase;

    public bool CanSeal(ulong blockNumber, Hash256 parentHash) => true;

    public async Task<Block> SealBlock(Block block, CancellationToken cancellationToken)
    {
        ValidateBlock(block);

        Block sealedBlock = await Task.Factory.StartNew(() => Mine(block, cancellationToken), cancellationToken);
        sealedBlock.Header.Hash = sealedBlock.Header.CalculateHash();
        return sealedBlock;
    }

    private Block Mine(Block block, CancellationToken cancellationToken)
    {
        if (_logger.IsInfo) _logger.Info($"Starting CPU mining for block {block.Number} on {_threads} threads");

        Etchash.MiningProgress progress = new();
        Hash256 mixHash;
        ulong nonce;
        try
        {
            (mixHash, nonce) = _ethash.Mine(block.Header, startNonce: null, _threads, cancellationToken, progress);
        }
        finally
        {
            ReportHashrate(progress);
        }

        block.Header.Nonce = nonce;
        block.Header.MixHash = mixHash;

        if (_logger.IsInfo) _logger.Info($"Mined block {block.Number} with nonce {nonce:X16}");

        return block;
    }

    // In Local mode a search ends within EtcMining.WorkRefreshSeconds, so reports come before the last one expires.
    private void ReportHashrate(Etchash.MiningProgress progress)
    {
        lock (_hashrateLock)
        {
            _unreportedHashes += progress.Hashes;
            _unreportedSearch += progress.Elapsed;
            if (_unreportedSearch <= TimeSpan.Zero || _unreportedSearch < _reportEvery) return;

            UInt256 rate = (UInt256)(ulong)(_unreportedHashes / _unreportedSearch.TotalSeconds);
            _hashrates.Submit(HashrateId, rate, _timestamper.UnixTime.MillisecondsLong);
            (_unreportedHashes, _unreportedSearch) = (0, TimeSpan.Zero);
        }
    }

    private static void ValidateBlock(Block block)
    {
        if (block.Header.TxRoot is null ||
            block.Header.StateRoot is null ||
            block.Header.ReceiptsRoot is null ||
            block.Header.UnclesHash is null ||
            block.Header.Bloom is null ||
            block.Header.ExtraData is null)
        {
            throw new InvalidOperationException($"Requested to mine an invalid block {block.Header}");
        }
    }
}
