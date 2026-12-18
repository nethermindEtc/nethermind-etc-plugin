// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Config;

namespace Nethermind.EthereumClassic.Config;

public interface IEtcValidationConfig : IConfig
{
    [ConfigItem(
        Description = "Also verify the Etchash proof-of-work seals of blocks that do not come from header sync " +
                      "with a peer: the blocks a processing Era1 import validates, and the bodies downloaded below " +
                      "the sync pivot during a fast/snap sync, which are trusted because their headers chain back to " +
                      "the configured Sync.PivotHash. Blocks synced from peers above the pivot and gossiped blocks " +
                      "always have their seal verified. Blocks an Era1 import inserts without processing are not " +
                      "covered. Enable this for a fully independent re-validation (state + PoW), e.g. a consensus " +
                      "replay from Era1 files. Slower: it hashes every such header, which makes the bodies phase of " +
                      "a fast/snap sync dramatically slower.",
        DefaultValue = "false")]
    bool ForceSealCheck { get; set; }
}
