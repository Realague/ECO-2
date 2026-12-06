using System;

namespace Voxel.Core
{
    // What working the land gives, before and with the Farming skill (EcosystemSync applies them on
    // the server, drawing with its own random numbers, never the simulation's).
    public static class FarmingRules
    {
        // The chance that each seed a crop gives (harvested, or cut or dug down) is viable: crops
        // rarely give seeds; Farming's "Seed gathering" adds to it. Trees and wild plants are not
        // concerned.
        public const float BaseSeedChance = 0.2f;

        // The chance that tilled soil stays tilled once a player pulls a crop up from it: none, it
        // turns back to dirt; Farming's "Harvester" gives one.
        public const float BaseKeepTilledChance = 0f;

        // How many of these seeds are viable, each drawn on its own (roll gives 0 to 1).
        public static int ViableSeeds(int seeds, float chance, Func<float> roll)
        {
            if (seeds <= 0 || chance <= 0f) return 0;
            if (chance >= 1f) return seeds;

            int viable = 0;
            for (int i = 0; i < seeds; i++)
            {
                if (roll() < chance) viable++;
            }

            return viable;
        }

        // Whether tilled soil stays tilled after a crop was pulled up from it.
        public static bool KeepsTilled(float chance, float roll) => chance > 0f && roll < chance;
    }
}
