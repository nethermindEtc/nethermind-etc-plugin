// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Verifies the proof-of-work of every header it is asked about, where <see cref="EthashSealValidator"/> samples
/// about one in 1024 unless forced.
/// </summary>
public sealed class EtchashSealValidator : ISealValidator
{
    private readonly EthashSealValidator _inner;
    private readonly ILogger _logger;

    public EtchashSealValidator(EthashSealValidator inner, ILogManager logManager)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _logger = logManager?.GetClassLogger<EtchashSealValidator>() ?? throw new ArgumentNullException(nameof(logManager));
        if (_logger.IsInfo) _logger.Info("Etchash seal validator verifies every header's proof-of-work");
    }

    public bool ValidateSeal(BlockHeader header, bool force) => _inner.ValidateSeal(header, force: true);

    public bool ValidateParams(BlockHeader parent, BlockHeader header, bool isUncle = false) =>
        _inner.ValidateParams(parent, header, isUncle);

    public void HintValidationRange(Guid guid, ulong start, ulong end) => _inner.HintValidationRange(guid, start, end);
}
