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
/// A <see cref="BlockValidator"/> that also verifies the Etchash proof-of-work seal of every block it validates.
/// Registered as <see cref="IBlockValidator"/> only when <c>EtcValidation.ForceSealCheck</c> is set, turning an
/// Era1 import into a full independent re-validation (state + PoW).
/// </summary>
/// <remarks>
/// Without it, an Era1 import never checks a block's own seal (<c>ValidateSuggestedBlock</c>), and bodies below
/// the sync pivot are trusted because their headers chain back to the pivot (<c>ValidateBodyAgainstHeader</c>).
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
        if (!ValidateSeal(header, out error))
        {
            return false;
        }

        return base.ValidateBodyAgainstHeader(header, toBeValidated, out error);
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
