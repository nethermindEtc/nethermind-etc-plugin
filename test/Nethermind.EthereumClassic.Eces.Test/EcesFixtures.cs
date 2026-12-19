// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// The fixture files of an extracted ECES release, found through the <c>ECES_FIXTURES</c> environment variable,
/// which names its <c>fixtures</c> directory. Without it there are no test cases, and the run reports none.
/// </summary>
public static class EcesFixtures
{
    private static readonly string? Root = Environment.GetEnvironmentVariable("ECES_FIXTURES");

    /// <summary>Fixtures that fail for a Nethermind bug fixed upstream but not yet released, by relative path.</summary>
    private static readonly Dictionary<string, string> Ignored = new()
    {
        ["for_wasp/etc_upstream/spurious_dragon/eip161_state_trie_clearing/deleted_account_storage/zero_tip_deletes_coinbase_storage.json"] =
            "Nethermind's flat state keeps the storage of an account removed and re-created in one block (NethermindEth/nethermind#16777)",
    };

    /// <summary>The JSON files under <paramref name="format"/>, such as <c>blockchain_tests</c>, by relative path.</summary>
    public static IEnumerable<TestCaseData> Files(string format)
    {
        if (string.IsNullOrEmpty(Root))
        {
            yield break;
        }

        string directory = Path.Combine(Root, format);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"ECES_FIXTURES has no {format} directory: {directory}");
        }

        foreach (string file in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(directory, file).Replace(Path.DirectorySeparatorChar, '/');
            TestCaseData data = new TestCaseData(file).SetArgDisplayNames(name);
            yield return Ignored.TryGetValue(name, out string? reason) ? data.Ignore(reason) : data;
        }
    }
}
