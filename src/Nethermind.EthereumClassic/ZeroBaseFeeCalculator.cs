// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Core;
using Nethermind.Core.Specs;
using Nethermind.Int256;

namespace Nethermind.EthereumClassic;

/// <summary>The base fee of ECIP-1131: zero in every block, not computed from the parent.</summary>
public sealed class ZeroBaseFeeCalculator : IBaseFeeCalculator
{
    public static readonly ZeroBaseFeeCalculator Instance = new();

    public UInt256 Calculate(BlockHeader parent, IEip1559Spec specFor1559) => UInt256.Zero;
}
