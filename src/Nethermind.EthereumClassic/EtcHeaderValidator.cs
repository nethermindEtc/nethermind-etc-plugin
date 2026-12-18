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
/// <see cref="HeaderValidator"/> that rejects a header carrying a base fee while EIP-1559 is off. Upstream checks
/// the base fee only when EIP-1559 is on, so a non-zero value would be accepted. It applies to uncles as well,
/// since <see cref="UnclesValidator"/> validates them through this class.
/// </summary>
public class EtcHeaderValidator : HeaderValidator
{
    public EtcHeaderValidator(IBlockTree? blockTree, ISealValidator? sealValidator, ISpecProvider? specProvider, ILogManager? logManager)
        : base(blockTree, sealValidator, specProvider, logManager)
    {
        if (_logger.IsInfo) _logger.Info("ETC header validator rejects a base fee before EIP-1559");
    }

    // Runs the base-fee rule after all of upstream's, so it also covers orphaned headers, where upstream skips
    // Validate1559.
    protected override bool Validate<TOrphaned>(BlockHeader header, BlockHeader? parent, bool isUncle, out string? error, bool validateHash) =>
        base.Validate<TOrphaned>(header, parent, isUncle, out error, validateHash)
        && ValidateNoBaseFee(header, ref error);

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
