// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Consensus;
using Nethermind.Consensus.Ethash;
using Nethermind.Core;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// The production seal validator without the proof-of-work: the fixtures are filled without it (their seal engine is
/// <c>NoProof</c>). The header rules it checks, the difficulty among them, still run.
/// </summary>
internal sealed class NoProofSealValidator(EthashSealValidator inner) : ISealValidator
{
    public bool ValidateParams(BlockHeader parent, BlockHeader header, bool isUncle = false) =>
        inner.ValidateParams(parent, header, isUncle);

    public bool ValidateSeal(BlockHeader header, bool force) => true;

    public void HintValidationRange(Guid guid, ulong start, ulong end) { }
}
