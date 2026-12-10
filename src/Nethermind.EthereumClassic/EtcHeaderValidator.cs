// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Blockchain;
using Nethermind.Consensus;
using Nethermind.Consensus.Validators;
using Nethermind.Core;
using Nethermind.Core.Specs;
using Nethermind.Logging;

namespace Nethermind.EthereumClassic;

/// <summary>
/// <see cref="HeaderValidator"/> with two rules upstream leaves out on a proof-of-work chain without EIP-1559:
/// <list type="bullet">
/// <item>An uncle's proof-of-work is verified. Upstream checks only its difficulty and timestamp, and no other
/// path looks at an uncle's seal.</item>
/// <item>A header must not carry a base fee while EIP-1559 is off. Upstream checks the base fee only when
/// EIP-1559 is on, so a non-zero value would be accepted.</item>
/// </list>
/// </summary>
public class EtcHeaderValidator : HeaderValidator
{
    public EtcHeaderValidator(IBlockTree? blockTree, ISealValidator? sealValidator, ISpecProvider? specProvider, ILogManager? logManager)
        : base(blockTree, sealValidator, specProvider, logManager)
    {
        if (_logger.IsInfo) _logger.Info("ETC header validator verifies uncle proof-of-work and rejects a base fee before EIP-1559");
    }

    // Runs the base-fee rule after all of upstream's, so it also covers orphaned headers, where upstream skips
    // Validate1559.
    protected override bool Validate<TOrphaned>(BlockHeader header, BlockHeader? parent, bool isUncle, out string? error, bool validateHash) =>
        base.Validate<TOrphaned>(header, parent, isUncle, out error, validateHash)
        && ValidateNoBaseFee(header, ref error);

    // The base check comes first: it validates the difficulty, so the proof-of-work is evaluated against a correct,
    // non-zero target, and the block number, so a peer cannot make us build the cache of an arbitrary epoch.
    protected override bool ValidateSeal(BlockHeader header, BlockHeader parent, bool isUncle, ref string? error)
    {
        if (!base.ValidateSeal(header, parent, isUncle, ref error))
        {
            return false;
        }

        if (isUncle && !_sealValidator.ValidateSeal(header, force: true))
        {
            if (_logger.IsWarn) _logger.Warn($"Invalid uncle header ({header.Hash}) - proof-of-work seal is invalid");
            error = "InvalidUncleSeal: Uncle proof-of-work is invalid.";
            return false;
        }

        return true;
    }

    private bool ValidateNoBaseFee(BlockHeader header, ref string? error)
    {
        if (header.BaseFeePerGas.IsZero || _specProvider.GetSpec(header).IsEip1559Enabled)
        {
            return true;
        }

        if (_logger.IsWarn) _logger.Warn($"Invalid block header ({header.ToString(BlockHeader.Format.Short)}) - base fee {header.BaseFeePerGas} before EIP-1559");
        error = $"InvalidBaseFeePerGas: No base fee is allowed before EIP-1559, got {header.BaseFeePerGas}.";
        return false;
    }
}
