// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Verifies the proof-of-work of every header it is asked about. <see cref="EthashSealValidator"/> checks an
/// unforced header only about once every 1024 blocks, and forward sync forces just two headers per batch, so a
/// peer could slip headers with fake seals into a batch. Headers below the sync pivot never reach a seal
/// validator: they are accepted only if they hash-chain back to the configured <c>Sync.PivotHash</c>.
/// </summary>
public sealed class EtchashSealValidator : ISealValidator
{
    private readonly EthashSealValidator _inner;

    public EtchashSealValidator(EthashSealValidator inner, ILogManager logManager)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        ILogger logger = logManager?.GetClassLogger<EtchashSealValidator>() ?? throw new ArgumentNullException(nameof(logManager));
        if (logger.IsInfo) logger.Info("Etchash seal validator verifies every header's proof-of-work");
    }

    public bool ValidateSeal(BlockHeader header, bool force) => _inner.ValidateSeal(header, force: true);

    public bool ValidateParams(BlockHeader parent, BlockHeader header, bool isUncle = false) =>
        _inner.ValidateParams(parent, header, isUncle);

    public void HintValidationRange(Guid guid, ulong start, ulong end) => _inner.HintValidationRange(guid, start, end);
}
