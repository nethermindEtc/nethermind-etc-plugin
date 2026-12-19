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
/// <see cref="HeaderValidator"/> that requires a header to carry <c>baseFeePerGas</c> exactly when EIP-1559 applies
/// (ECIP-1131). Upstream checks the base fee only when EIP-1559 is on, so a header before it could carry one. It
/// applies to uncles as well, since <see cref="UnclesValidator"/> validates them through this class.
/// </summary>
public class EtcHeaderValidator : HeaderValidator
{
    public EtcHeaderValidator(IBlockTree? blockTree, ISealValidator? sealValidator, ISpecProvider? specProvider, ILogManager? logManager)
        : base(blockTree, sealValidator, specProvider, logManager)
    {
        if (_logger.IsInfo) _logger.Info("ETC header validator requires a base fee exactly when EIP-1559 applies");
    }

    // Runs the base-fee rule after all of upstream's, so it also covers orphaned headers, where upstream skips
    // Validate1559.
    protected override bool Validate<TOrphaned>(BlockHeader header, BlockHeader? parent, bool isUncle, out string? error, bool validateHash) =>
        base.Validate<TOrphaned>(header, parent, isUncle, out error, validateHash)
        && ValidateBaseFeeField(header, ref error);

    private bool ValidateBaseFeeField(BlockHeader header, ref string? error)
    {
        bool eip1559 = _specProvider.GetSpec(header).IsEip1559Enabled;
        if (HasBaseFee(header) == eip1559)
        {
            return true;
        }

        if (_logger.IsWarn) _logger.Warn($"Invalid block header ({header.ToString(BlockHeader.Format.Short)}) - {BaseFeeFieldError(eip1559)}");
        error = $"InvalidBaseFeePerGas: {BaseFeeFieldError(eip1559)}.";
        return false;
    }

    /// <summary>Whether the header carries <c>baseFeePerGas</c>, which <see cref="EtcHeaderDecoder"/> records.</summary>
    internal static bool HasBaseFee(BlockHeader header) => header is EtcBlockHeader || !header.BaseFeePerGas.IsZero;

    internal static string BaseFeeFieldError(bool eip1559) =>
        eip1559 ? "a header must carry a base fee from EIP-1559 on" : "no base fee is allowed before EIP-1559";
}
