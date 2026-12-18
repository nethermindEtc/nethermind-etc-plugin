// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics.CodeAnalysis;
using Nethermind.Consensus;
using Nethermind.Consensus.Validators;
using Nethermind.Core;
using Nethermind.Core.Specs;
using Nethermind.Logging;
using Nethermind.TxPool;

namespace Nethermind.EthereumClassic;

/// <summary>
/// A <see cref="BlockValidator"/> that also verifies the Etchash proof-of-work seal of every block it validates,
/// and the seals of its uncles where nothing else does. Registered as <see cref="IBlockValidator"/> only when
/// <c>EtcValidation.ForceSealCheck</c> is set, turning an Era1 import into a full independent re-validation
/// (state + PoW).
/// </summary>
/// <remarks>
/// Without it, an Era1 import never checks a block's own seal (<c>ValidateSuggestedBlock</c>), and bodies below
/// the sync pivot never have their uncles validated (<c>ValidateBodyAgainstHeader</c>).
/// </remarks>
public class SealValidatingBlockValidator(
    ITxValidator? txValidator,
    IHeaderValidator? headerValidator,
    IUnclesValidator? unclesValidator,
    ISpecProvider? specProvider,
    ISealValidator sealValidator,
    ILogManager? logManager)
    : BlockValidator(txValidator, headerValidator, unclesValidator, specProvider, logManager), IBlockValidator
{
    // How far below its block an uncle may be (yellow paper; UnclesValidator's RelationshipLevel).
    private const int MaxUncleDepth = 6;
    private const int MaxUncles = 2;

    private readonly ISealValidator _sealValidator = sealValidator ?? throw new ArgumentNullException(nameof(sealValidator));
    private readonly ILogger _logger = logManager?.GetClassLogger<SealValidatingBlockValidator>() ?? throw new ArgumentNullException(nameof(logManager));

    // Not virtual upstream: re-implementing IBlockValidator routes the interface call here.
    public new bool ValidateSuggestedBlock(Block block, BlockHeader parent, [NotNullWhen(false)] out string? error, bool validateHashes = true)
    {
        if (!base.ValidateSuggestedBlock(block, parent, out error, validateHashes))
        {
            return false;
        }

        return ValidateSeal(block.Header, out error);
    }

    public override bool ValidateBodyAgainstHeader(BlockHeader header, BlockBody toBeValidated, out string? error)
    {
        if (!ValidateSeal(header, out error) || !base.ValidateBodyAgainstHeader(header, toBeValidated, out error))
        {
            return false;
        }

        // The header's difficulty is unchecked here, so its seal may be cheap: bound the uncles before hashing
        // them, so a peer cannot make the node build the cache of an epoch of its choosing.
        if (toBeValidated.Uncles.Length > MaxUncles)
        {
            error = $"Block {header.Number} ({header.Hash}) has {toBeValidated.Uncles.Length} uncles";
            if (_logger.IsWarn) _logger.Warn(error);
            return false;
        }

        foreach (BlockHeader uncle in toBeValidated.Uncles)
        {
            if (uncle.Number >= header.Number || uncle.Number + MaxUncleDepth < header.Number)
            {
                error = $"Uncle {uncle.Hash} of block {header.Number} ({header.Hash}) is at number {uncle.Number}";
                if (_logger.IsWarn) _logger.Warn(error);
                return false;
            }

            if (!_sealValidator.ValidateSeal(uncle, force: true))
            {
                error = $"Invalid proof-of-work seal for uncle {uncle.Hash} of block {header.Number} ({header.Hash})";
                if (_logger.IsWarn) _logger.Warn(error);
                return false;
            }
        }

        return true;
    }

    private bool ValidateSeal(BlockHeader header, [NotNullWhen(false)] out string? error)
    {
        if (_sealValidator.ValidateSeal(header, force: true))
        {
            error = null;
            return true;
        }

        error = $"Invalid proof-of-work seal for block {header.Number} ({header.Hash})";
        if (_logger.IsWarn) _logger.Warn(error);
        return false;
    }
}
