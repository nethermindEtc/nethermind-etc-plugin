// SPDX-FileCopyrightText: 2025 Demerzel Solutions Limited
// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Numerics;

namespace Nethermind.EthereumClassic;

/// <summary>
/// Pure calculation methods for Ethereum Classic difficulty bomb.
/// This class has no dependencies on Nethermind runtime types and can be tested in isolation.
/// </summary>
public static class DifficultyBombCalculator
{
    /// <summary>
    /// The block number where the difficulty bomb first becomes active.
    /// </summary>
    public const ulong InitialBombBlock = 200_000;

    /// <summary>
    /// The exponential difficulty period (100,000 blocks).
    /// </summary>
    public const ulong ExponentialPeriod = 100_000;

    /// <summary>
    /// Calculates the difficulty bomb contribution for a given block.
    /// </summary>
    /// <param name="blockNumber">The block number.</param>
    /// <param name="dieHardBlock">DieHard fork block (bomb paused), or null if the bomb is never paused.</param>
    /// <param name="gothamBlock">Gotham fork block (bomb delayed), or null if not applicable.</param>
    /// <param name="ecip1041Block">ECIP-1041 block (bomb removed), or null if not applicable.</param>
    /// <returns>The difficulty bomb value to add to the difficulty calculation.</returns>
    public static BigInteger CalculateTimeBomb(
        ulong blockNumber,
        ulong? dieHardBlock,
        ulong? gothamBlock,
        ulong? ecip1041Block)
    {
        // If ECIP-1041 is active, bomb is removed
        if (ecip1041Block is not null && blockNumber >= ecip1041Block)
            return BigInteger.Zero;

        ulong period = blockNumber / ExponentialPeriod;

        // Gotham: the bomb resumes, delayed by the periods it was paused at Die Hard; without Die Hard there was no pause.
        if (dieHardBlock is not null && gothamBlock is not null && blockNumber >= gothamBlock)
        {
            ulong bombDelay = (gothamBlock.Value - dieHardBlock.Value) / ExponentialPeriod;
            return period < bombDelay + 2
                ? BigInteger.Zero
                : BigInteger.Pow(2, (int)(period - bombDelay - 2));
        }

        // Die Hard: bomb paused at fixed period
        if (dieHardBlock is not null && blockNumber >= dieHardBlock)
        {
            ulong fixedPeriod = dieHardBlock.Value / ExponentialPeriod;
            return fixedPeriod < 2 ? BigInteger.Zero : BigInteger.Pow(2, (int)(fixedPeriod - 2));
        }

        // Pre-Die Hard: normal bomb
        if (blockNumber < InitialBombBlock)
            return BigInteger.Zero;

        return period < 2 ? BigInteger.Zero : BigInteger.Pow(2, (int)(period - 2));
    }
}
