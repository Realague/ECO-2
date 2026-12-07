using System;
using System.Collections.Generic;

namespace Voxel.Core
{
    // What a player can carry: at most 40 blocks, all types together, and at most 30 kg of everything
    // else (wood, straw, seeds, crops, tools). An inventory already beyond a limit (a save from before
    // it) is kept as it is: it only cannot take more of that kind until it is back under.
    public static class CarryLimits
    {
        public const int MaxBlocks = 40;
        public const float MaxWeight = 30f;

        // What counts against the blocks' limit rather than the weight: blocks and ores. A torch and a
        // door are block types but weigh, like a tool; wood weighs too (ItemWeights), though it is kept
        // on stockpiles with the blocks (Items.GoesOnStockpile).
        public static bool CountsAsBlock(int item) => (Items.IsBlock(item) && item != Blocks.Torch && item != Blocks.Door) || Items.IsOre(item);

        // Rubble: what a pickaxe breaks (rocks, ice) and the ores they hold. A player's Mining skill
        // makes each count for less than a block (ItemWeights.RubbleFactor).
        public static bool IsRubble(int item) =>
            Items.IsOre(item) || (Items.IsBlock(item) && MiningRules.LeavesRubble((ushort)item));

        // How much of the blocks' limit an inventory takes: each block one, rubble its share.
        public static float BlockLoad(Inventory inventory, ItemWeights weights)
        {
            float load = 0f;
            foreach (KeyValuePair<int, int> entry in inventory.Entries)
            {
                if (CountsAsBlock(entry.Key)) load += entry.Value * (weights != null ? weights.BlockShareOf(entry.Key) : 1f);
            }

            return load;
        }

        public static int BlockCount(Inventory inventory)
        {
            int count = 0;
            foreach (KeyValuePair<int, int> entry in inventory.Entries)
            {
                if (CountsAsBlock(entry.Key)) count += entry.Value;
            }

            return count;
        }

        public static float Weight(Inventory inventory, ItemWeights weights)
        {
            float weight = 0f;
            foreach (KeyValuePair<int, int> entry in inventory.Entries)
            {
                if (!CountsAsBlock(entry.Key)) weight += weights.Of(entry.Key) * entry.Value;
            }

            return weight;
        }

        // How many more of an item the inventory can take.
        public static int Room(Inventory inventory, int item, ItemWeights weights)
        {
            if (CountsAsBlock(item))
            {
                // A hair of slack, as for weights: 80 halves fill 40 blocks exactly.
                float share = weights != null ? weights.BlockShareOf(item) : 1f;
                float freeBlocks = MaxBlocks - BlockLoad(inventory, weights) + 1e-3f;
                if (freeBlocks <= 0f) return 0;
                return share <= 0f ? int.MaxValue : (int)Math.Min(int.MaxValue, Math.Floor(freeBlocks / share));
            }

            float each = weights.Of(item);
            if (each <= 0f) return int.MaxValue;

            // A hair of slack, so that float sums (0.1 + 0.2...) do not refuse what exactly fits.
            float free = MaxWeight - Weight(inventory, weights) + 1e-4f;
            return free <= 0f ? 0 : (int)Math.Min(int.MaxValue, Math.Floor(free / each));
        }
    }
}
