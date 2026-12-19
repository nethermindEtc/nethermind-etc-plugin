// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;
using Nethermind.Core.Specs;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Verifies the proof-of-work of every header it is asked about, where <see cref="EthashSealValidator"/> samples
/// about one in 1024 unless forced.
/// </summary>
/// <remarks>
/// It also rejects a header that carries a base fee before EIP-1559 or none from it on, as
/// <see cref="EtcHeaderValidator"/> does, so forward sync refuses such a header on arrival and penalises the peer
/// that served it.
/// </remarks>
public sealed class EtchashSealValidator : ISealValidator
{
    private readonly EthashSealValidator _inner;
    private readonly ISpecProvider _specProvider;
    private readonly ILogger _logger;

    public EtchashSealValidator(EthashSealValidator inner, ISpecProvider specProvider, ILogManager logManager)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _specProvider = specProvider ?? throw new ArgumentNullException(nameof(specProvider));
        _logger = logManager?.GetClassLogger<EtchashSealValidator>() ?? throw new ArgumentNullException(nameof(logManager));
        if (_logger.IsInfo) _logger.Info("Etchash seal validator verifies every header's proof-of-work");
    }

    public bool ValidateSeal(BlockHeader header, bool force)
    {
        // Checked first: it is free, and a header that fails it needs no epoch cache.
        bool eip1559 = _specProvider.GetSpec(header).IsEip1559Enabled;
        if (EtcHeaderValidator.HasBaseFee(header) != eip1559)
        {
            if (_logger.IsWarn) _logger.Warn($"Invalid block header ({header.ToString(BlockHeader.Format.Short)}) - {EtcHeaderValidator.BaseFeeFieldError(eip1559)}");
            return false;
        }

        return _inner.ValidateSeal(header, force: true);
    }

    public bool ValidateParams(BlockHeader parent, BlockHeader header, bool isUncle = false) =>
        _inner.ValidateParams(parent, header, isUncle);

    public void HintValidationRange(Guid guid, ulong start, ulong end) => _inner.HintValidationRange(guid, start, end);
}
