// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using Nethermind.Blockchain;
using Nethermind.Consensus;
using Nethermind.Consensus.Validators;
using Nethermind.Core;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Upstream's <see cref="UnclesValidator"/> plus the uncles' proof-of-work, which it never checks: it validates
/// an uncle's header with only its difficulty and timestamp.
/// </summary>
public sealed class EtcUnclesValidator : IUnclesValidator
{
    private readonly UnclesValidator _inner;
    private readonly ISealValidator _sealValidator;
    private readonly ILogger _logger;

    public EtcUnclesValidator(IBlockTree blockTree, IHeaderValidator headerValidator, ISealValidator sealValidator, ILogManager logManager)
    {
        _inner = new UnclesValidator(blockTree, headerValidator, logManager);
        _sealValidator = sealValidator ?? throw new ArgumentNullException(nameof(sealValidator));
        _logger = logManager?.GetClassLogger<EtcUnclesValidator>() ?? throw new ArgumentNullException(nameof(logManager));
        if (_logger.IsInfo) _logger.Info("ETC uncles validator verifies uncle proof-of-work");
    }

    public bool Validate(BlockHeader header, BlockHeader[] uncles)
    {
        if (!_inner.Validate(header, uncles))
        {
            return false;
        }

        // After kinship and the block's own seal, so a block that did no work cannot make the node build the
        // cache of an old epoch. Gossip validates a block before its seal.
        if (uncles.Length > 0 && !_sealValidator.ValidateSeal(header, force: true))
        {
            if (_logger.IsWarn) _logger.Warn($"Invalid block ({header.ToString(BlockHeader.Format.Short)}) - invalid proof-of-work seal");
            return false;
        }

        foreach (BlockHeader uncle in uncles)
        {
            if (!_sealValidator.ValidateSeal(uncle, force: true))
            {
                if (_logger.IsWarn) _logger.Warn($"Invalid block ({header.ToString(BlockHeader.Format.Short)}) - uncle {uncle.Hash} has an invalid proof-of-work seal");
                return false;
            }
        }

        return true;
    }
}
