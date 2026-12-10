// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Config;

namespace Nethermind.EthereumClassic.Config;

public interface IEtcValidationConfig : IConfig
{
    [ConfigItem(
        Description = "Also verify the Etchash proof-of-work seal of blocks that do not come from header sync " +
                      "with a peer: blocks imported from Era1 archives, and bodies downloaded below the sync pivot " +
                      "during a fast/snap sync. Headers synced from peers, gossiped blocks and uncles are always " +
                      "verified; the headers below the pivot are trusted because they chain back to the configured " +
                      "Sync.PivotHash. Enable this for a fully independent re-validation (state + PoW), e.g. a " +
                      "consensus replay from Era1 files. Slower: it hashes every such header, which makes the " +
                      "bodies phase of a fast/snap sync dramatically slower.",
        DefaultValue = "false")]
    bool ForceSealCheck { get; set; }
}
