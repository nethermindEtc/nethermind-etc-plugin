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
    private readonly ILogger _logger;

    public LocalEtchashSealer(Etchash ethash, Address coinbase, int threads, ILogManager logManager)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(threads, 1);
        _ethash = ethash ?? throw new ArgumentNullException(nameof(ethash));
        _coinbase = coinbase ?? throw new ArgumentNullException(nameof(coinbase));
        _threads = threads;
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

        (Hash256 mixHash, ulong nonce) = _ethash.Mine(block.Header, startNonce: null, _threads, cancellationToken);

        block.Header.Nonce = nonce;
        block.Header.MixHash = mixHash;

        if (_logger.IsInfo) _logger.Info($"Mined block {block.Number} with nonce {nonce:X16}");

        return block;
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
