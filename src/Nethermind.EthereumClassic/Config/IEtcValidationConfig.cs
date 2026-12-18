// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Config;

namespace Nethermind.EthereumClassic.Config;

public interface IEtcValidationConfig : IConfig
{
    [ConfigItem(
        Description = "Also verify the Etchash proof-of-work seals of blocks that do not come from header sync " +
                      "with a peer. A processing Era1 import checks each block's uncles but not the block's own " +
                      "seal; bodies downloaded below the sync pivot during a fast/snap sync are trusted because " +
                      "their headers chain back to the configured Sync.PivotHash, and their uncles are not " +
                      "validated. With this set, both get the block's seal verified, and the bodies their uncles' " +
                      "seals too. Blocks synced from peers above the pivot and gossiped blocks always have both " +
                      "verified. Blocks an Era1 import inserts without processing are not covered. Enable this for " +
                      "a fully independent re-validation (state + PoW), e.g. a consensus replay from Era1 files. " +
                      "Slower: it hashes every such header and uncle, which makes the bodies phase of a fast/snap " +
                      "sync dramatically slower.",
        DefaultValue = "false")]
    bool ForceSealCheck { get; set; }
}
