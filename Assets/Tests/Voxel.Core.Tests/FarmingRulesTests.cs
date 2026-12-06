using NUnit.Framework;

namespace Voxel.Core.Tests
{
    public class FarmingRulesTests
    {
        [Test]
        public void ViableSeeds_AreEachDrawnAtTheirChance()
        {
            Assert.AreEqual(0, FarmingRules.ViableSeeds(5, 0f, () => 0f), "no chance, no seed");
            Assert.AreEqual(5, FarmingRules.ViableSeeds(5, 1f, () => 0.99f), "a sure chance gives them all");
            Assert.AreEqual(0, FarmingRules.ViableSeeds(0, 0.5f, () => 0f));

            float[] rolls = { 0.1f, 0.3f, 0.19f, 0.5f };
            int next = 0;
            Assert.AreEqual(2, FarmingRules.ViableSeeds(4, FarmingRules.BaseSeedChance, () => rolls[next++]), "rolls under 0.2 are viable");
            Assert.AreEqual(4, next, "one roll per seed");

            // Over many seeds, about a fifth.
            var random = new System.Random(1);
            int viable = FarmingRules.ViableSeeds(10000, FarmingRules.BaseSeedChance, () => (float)random.NextDouble());
            Assert.AreEqual(2000, viable, 150);
        }

        [Test]
        public void TilledSoil_StaysTilledOnlyWithAChance()
        {
            Assert.IsFalse(FarmingRules.KeepsTilled(FarmingRules.BaseKeepTilledChance, 0f), "without the skill it turns back to dirt");
            Assert.IsTrue(FarmingRules.KeepsTilled(0.25f, 0.2f));
            Assert.IsFalse(FarmingRules.KeepsTilled(0.25f, 0.3f));
        }

        [Test]
        public void EveryCrop_HasAFamily_CottonAndCoffeeNone()
        {
            Assert.AreEqual(26, CropSpecies.Count);
            Assert.AreEqual(CropSpecies.Count, CropSpecies.Expected.Count, "every crop's asset name is checked");
            int cereals = 0, fruit = 0, vegetables = 0, others = 0;
            for (int species = CropSpecies.First; species <= CropSpecies.Last; species++)
            {
                Assert.IsTrue(CropSpecies.IsCrop(species));
                switch (CropSpecies.FamilyOf(species))
                {
                    case CropFamily.Cereal: cereals++; break;
                    case CropFamily.Fruit: fruit++; break;
                    case CropFamily.Vegetable: vegetables++; break;
                    default: others++; break;
                }
            }

            Assert.AreEqual(5, cereals);
            Assert.AreEqual(12, fruit);
            Assert.AreEqual(7, vegetables);
            Assert.AreEqual(2, others);
            Assert.AreEqual(CropFamily.Other, CropSpecies.FamilyOf(CropSpecies.Cotton));
            Assert.AreEqual(CropFamily.Other, CropSpecies.FamilyOf(CropSpecies.CoffeeShrub));
            Assert.AreEqual("cereal", CropSpecies.FamilyName(CropSpecies.Rice));
            Assert.AreEqual("fruit", CropSpecies.FamilyName(CropSpecies.AppleTree));
            Assert.AreEqual("vegetable", CropSpecies.FamilyName(CropSpecies.Mushroom));
            Assert.IsFalse(CropSpecies.IsCrop(0), "an oak is not a crop");
            Assert.IsFalse(CropSpecies.IsCrop(CropSpecies.Last + 1));
        }
    }
}
