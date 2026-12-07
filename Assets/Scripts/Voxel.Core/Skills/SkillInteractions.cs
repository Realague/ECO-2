namespace Voxel.Core
{
    // The interactions skills give (SkillBonusKind.Interaction): what the game checks for by name.
    public static class SkillInteractions
    {
        // Felling: a tree felled by the holder lies down already bucked into logs (once its branches
        // are off), already pruned, and leaves no stump.
        public const string AutoBuck = "felling.autoBuck";
        public const string AutoPrune = "felling.autoPrune";
        public const string AutoStump = "felling.autoStump";

        // Hunting: an arrow in the head deals three times its damage instead of twice (Headshot); the
        // arrow's drawn flight stops on the animal it would hit (Aim); animals run off from the holder
        // only within half the usual distance (Stealth); the animal aimed at or last hit shows through
        // everything (Tracker); the maps show the animals (Scout).
        public const string Headshot = "hunting.headshot";
        public const string Aim = "hunting.aim";
        public const string Stealth = "hunting.stealth";
        public const string Tracker = "hunting.tracker";
        public const string Scout = "hunting.scout";

        // Farming: the holder crafts seeds from crops (MakeSeeds, Recipes.Seeds); the map shows the
        // climate's humidity (Humidity) and the soil's nutrients (Fertility); the aiming label says how
        // far a plant has grown and ripened (GrowthStage).
        public const string MakeSeeds = "farming.makeSeeds";
        public const string Humidity = "farming.humidity";
        public const string Fertility = "farming.fertility";
        public const string GrowthStage = "farming.growthStage";

        // Mining: the rubble the holder breaks goes straight into their bag, what fits (AutoPickup);
        // with a pickaxe in hand they see the ores of the chunk they stand in (Prospect).
        public const string AutoPickup = "mining.autoPickup";
        public const string Prospect = "mining.prospect";
    }
}
