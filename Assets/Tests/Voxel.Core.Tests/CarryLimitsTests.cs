using NUnit.Framework;

namespace Voxel.Core.Tests
{
    public class CarryLimitsTests
    {
        // Crop 0 weighs 0.2 kg, crop 1 one kg.
        private static readonly ItemWeights Weights = new ItemWeights(new[] { 0.2f, 1f });

        [Test]
        public void Blocks_AreCountedTogether_AndWeighNothing()
        {
            var inventory = new Inventory();
            inventory.Add(Blocks.Stone, 25);
            inventory.Add(Blocks.Dirt, 10);

            Assert.AreEqual(35, CarryLimits.BlockCount(inventory));
            Assert.AreEqual(0f, CarryLimits.Weight(inventory, Weights));
            Assert.AreEqual(5, CarryLimits.Room(inventory, Blocks.Sand, Weights), "40 blocks of any type");
        }

        [Test]
        public void Weight_IsShared_ByEverythingThatIsNotABlock()
        {
            var inventory = new Inventory();
            inventory.Add(Items.Produce(1), 20);
            inventory.Add(Items.Produce(0), 10);
            inventory.Add(Items.Seed(3), 100);

            Assert.AreEqual(20f + 2f + 1f, CarryLimits.Weight(inventory, Weights), 1e-4f);
            Assert.AreEqual(7, CarryLimits.Room(inventory, Items.Produce(1), Weights));
            Assert.AreEqual(35, CarryLimits.Room(inventory, Items.Produce(0), Weights), "7 kg of 0.2 kg crops");
            Assert.AreEqual(CarryLimits.MaxBlocks, CarryLimits.Room(inventory, Blocks.Stone, Weights), "blocks do not take weight");
        }

        [Test]
        public void Wood_IsWeighed_NotCountedWithBlocks()
        {
            int oak = Items.WoodOf(Items.OakSpecies);
            var inventory = new Inventory();
            inventory.Add(Blocks.Stone, 25);
            inventory.Add(oak, 10);

            Assert.IsFalse(CarryLimits.CountsAsBlock(oak));
            Assert.IsFalse(Items.IsBlock(oak), "it is still not a block to place");
            Assert.AreEqual(25, CarryLimits.BlockCount(inventory));
            Assert.AreEqual(10 * ItemWeights.DefaultWood, CarryLimits.Weight(inventory, Weights), 1e-4f, "a species the table does not know weighs the default");
            Assert.AreEqual(50, CarryLimits.Room(inventory, oak, Weights), "25 kg left at 0.5 kg");
            Assert.AreEqual(15, CarryLimits.Room(inventory, Blocks.Dirt, Weights), "wood leaves the 40 blocks alone");
        }

        [Test]
        public void Wood_WeighsByItsSpecies_AndLessWithAFactor()
        {
            var weights = new ItemWeights(new[] { 0.2f }, null, new[] { 0.8f, 0f });
            Assert.AreEqual(0.8f, weights.Of(Items.WoodOf(0)), 1e-6f);
            Assert.AreEqual(ItemWeights.DefaultWood, weights.Of(Items.WoodOf(1)), 1e-6f, "no weight set: the default");
            Assert.AreEqual(ItemWeights.DefaultWood, weights.Of(Items.WoodOf(5)), 1e-6f);

            ItemWeights lighter = weights.WithWoodFactor(0.75f);
            Assert.AreEqual(0.6f, lighter.Of(Items.WoodOf(0)), 1e-6f);
            Assert.AreEqual(0.2f, lighter.Of(Items.Produce(0)), 1e-6f, "only wood is lighter");
            Assert.AreSame(weights, weights.WithWoodFactor(1f));
        }

        // Hunting's carcass weight lightens carcasses only; a shot costs calories by its draw.
        [Test]
        public void ACarcassFactor_LightensCarcassesOnly_AndAShotCostsByItsDraw()
        {
            var weights = new ItemWeights(new[] { 0.2f }, new[] { 6f }, new[] { 0.8f });
            ItemWeights lighter = weights.WithFactors(1f, 0.5f);

            Assert.AreEqual(3f, lighter.Of(Items.Carcass(0)), 1e-6f);
            Assert.AreEqual(0.8f, lighter.Of(Items.WoodOf(0)), 1e-6f, "wood as it was");
            Assert.AreEqual(0.2f, lighter.Of(Items.Produce(0)), 1e-6f);
            Assert.AreEqual(0.5f, lighter.WithWoodFactor(0.5f).CarcassFactor, 1e-6f, "the other factor is kept");
            Assert.AreSame(weights, weights.WithFactors(1f, 1f));

            Assert.AreEqual(HungerRules.PerBowShot, HungerRules.PerShot(1f), 1e-6f);
            Assert.AreEqual(HungerRules.PerBowShot * 0.3f, HungerRules.PerShot(0f), 1e-6f, "never under a third");
        }

        // Farming's crop weight lightens crops only, and keeps the other factors.
        [Test]
        public void AProduceFactor_LightensCropsOnly()
        {
            var weights = new ItemWeights(new[] { 0.2f }, new[] { 6f }, new[] { 0.8f });
            ItemWeights lighter = weights.WithFactors(0.5f, 0.5f, 0.5f);

            Assert.AreEqual(0.1f, lighter.Of(Items.Produce(0)), 1e-6f);
            Assert.AreEqual(ItemWeights.Seed, lighter.Of(Items.Seed(0)), 1e-6f, "seeds as they were");
            Assert.AreEqual(ItemWeights.Straw, lighter.Of(Items.Straw), 1e-6f, "straw as it was");
            Assert.AreEqual(0.4f, lighter.Of(Items.WoodOf(0)), 1e-6f);
            Assert.AreEqual(0.5f, lighter.WithFactors(1f, 1f).ProduceFactor, 1e-6f, "the two-factor form keeps it");
            Assert.AreEqual(0.5f, lighter.WithWoodFactor(1f).ProduceFactor, 1e-6f);
            Assert.AreSame(weights, weights.WithFactors(1f, 1f, 1f));
        }

        [Test]
        public void ARubbleFactor_LetsMoreStoneAndOreBeCarried_ButNotOtherBlocks()
        {
            ItemWeights halves = Weights.WithFactors(1f, 1f, 1f, 0.5f);
            Assert.AreEqual(0.5f, halves.WithFactors(1f, 1f, 1f).RubbleFactor, 1e-6f, "the three-factor form keeps it");

            var inventory = new Inventory();
            Assert.AreEqual(80, CarryLimits.Room(inventory, Blocks.Stone, halves), "80 halves fill 40 blocks");
            Assert.AreEqual(80, CarryLimits.Room(inventory, Items.Ore(OreKind.Iron), halves), "ores are rubble too");
            Assert.AreEqual(80, CarryLimits.Room(inventory, Blocks.Ice, halves), "and ice, which a pickaxe breaks");
            Assert.AreEqual(40, CarryLimits.Room(inventory, Blocks.Dirt, halves), "a shovel's ground counts whole");
            Assert.AreEqual(40, CarryLimits.Room(inventory, Blocks.FirstPlanks, halves), "and construction blocks");

            inventory.Add(Blocks.Stone, 60);
            Assert.AreEqual(30f, CarryLimits.BlockLoad(inventory, halves), 1e-4f);
            Assert.AreEqual(60, CarryLimits.BlockCount(inventory), "the count is unchanged");
            Assert.AreEqual(10, CarryLimits.Room(inventory, Blocks.Dirt, halves));
            Assert.AreEqual(20, CarryLimits.Room(inventory, Items.Ore(OreKind.Coal), halves));

            inventory.Add(Blocks.Dirt, 10);
            Assert.AreEqual(0, CarryLimits.Room(inventory, Blocks.Stone, halves));
            Assert.AreEqual(0, CarryLimits.Room(inventory, Blocks.Stone, Weights), "without the skill it is already over");

            ItemWeights fifth = Weights.WithFactors(1f, 1f, 1f, 0.95f);
            Assert.AreEqual(42, CarryLimits.Room(new Inventory(), Blocks.Stone, fifth), "40 / 0.95");
        }

        [Test]
        public void Wood_StillGoesOnStockpiles()
        {
            int oak = Items.WoodOf(Items.OakSpecies);
            Assert.IsTrue(Items.GoesOnStockpile(oak));
            Assert.IsTrue(StorageRules.AcceptsInStockpile(oak));
            Assert.IsFalse(StorageRules.AcceptsInChest(oak));
            Assert.IsTrue(Items.GoesOnStockpile(Blocks.Stone));
            Assert.IsFalse(Items.GoesOnStockpile(Blocks.Torch));
            Assert.IsFalse(Items.GoesOnStockpile(Items.Axe));
        }

        // Ores count with the blocks and go on stockpiles; those saved in a chest before stay there.
        [Test]
        public void Ores_CountAsBlocks_AndGoOnStockpiles()
        {
            int iron = Items.Ore(OreKind.Iron);
            Assert.IsTrue(CarryLimits.CountsAsBlock(iron));
            Assert.IsTrue(StorageRules.AcceptsInStockpile(iron));
            Assert.IsFalse(StorageRules.AcceptsInChest(iron));
            Assert.IsTrue(StorageRules.KeptInChest(iron));
            Assert.IsFalse(StorageRules.KeptInChest(Blocks.Stone));

            var inventory = new Inventory();
            inventory.Add(Blocks.Stone, 30);
            inventory.Add(iron, 9);
            Assert.AreEqual(39, CarryLimits.BlockCount(inventory));
            Assert.AreEqual(1, CarryLimits.Room(inventory, Items.Ore(OreKind.Coal), Weights));
            Assert.AreEqual(1, CarryLimits.Room(inventory, Blocks.Dirt, Weights));
            Assert.AreEqual(0f, CarryLimits.Weight(inventory, Weights), "ores weigh nothing in the bag");
        }

        [Test]
        public void Room_ForWhatExactlyFits_IsNotRefused()
        {
            var inventory = new Inventory();
            inventory.Add(Items.Produce(0), 149);

            Assert.AreEqual(1, CarryLimits.Room(inventory, Items.Produce(0), Weights), "149 x 0.2 + 0.2 is 30 kg");
        }

        [Test]
        public void AnInventoryBeyondALimit_IsKept_ButTakesNoMore()
        {
            var inventory = new Inventory();
            inventory.Add(Blocks.Stone, 500);
            inventory.Add(Items.Produce(1), 31);

            Assert.AreEqual(0, CarryLimits.Room(inventory, Blocks.Dirt, Weights));
            Assert.AreEqual(0, CarryLimits.Room(inventory, Items.Straw, Weights));
            Assert.AreEqual(500, inventory.Count(Blocks.Stone));
        }
    }
}
