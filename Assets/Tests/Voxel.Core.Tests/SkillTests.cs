using System.IO;
using NUnit.Framework;

namespace Voxel.Core.Tests
{
    public class SkillTests
    {
        // A skill shaped like Felling: 4 points a tier, three single upgrades at tier 1, one in five
        // steps (step n at tier n), one with options, a chained one and a hidden one.
        private static SkillDefinition Felling()
        {
            var tiers = new TierDefinition[SkillDefinition.TierCount];
            float[] quotas = { 100f, 250f, 500f, 1000f, 2000f };
            for (int t = 0; t < tiers.Length; t++) tiers[t] = new TierDefinition { Name = "T" + (t + 1), XpQuota = quotas[t], Upgrades = new UpgradeDefinition[0] };

            var steps = new UpgradeStep[5];
            for (int s = 0; s < steps.Length; s++)
            {
                steps[s] = new UpgradeStep { Tier = s + 1, Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.TimePercent, Context = "fell", Value = 5 * (s + 1) } } };
            }

            tiers[0].Upgrades = new[]
            {
                Single("autoBuck", SkillBonusKind.Interaction, SkillInteractions.AutoBuck, 0),
                Single("autoPrune", SkillBonusKind.Interaction, SkillInteractions.AutoPrune, 0),
                new UpgradeDefinition { Id = "speed", Steps = steps },
                new UpgradeDefinition
                {
                    Id = "style",
                    Choices = new[]
                    {
                        new UpgradeChoice { Id = "a", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldPercent, Context = "fell", Value = 10 } } },
                        new UpgradeChoice { Id = "b", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.CaloriePercent, Context = "fell", Value = 10 } } },
                        new UpgradeChoice { Id = "c" }
                    },
                    MaxChoices = 2
                },
                new UpgradeDefinition { Id = "expert", Hidden = true }
            };

            tiers[1].Upgrades = new[]
            {
                new UpgradeDefinition
                {
                    Id = "yield",
                    Requires = new[] { "autoBuck" },
                    Steps = new[] { new UpgradeStep { Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldPercent, Context = "fell:Oak", Formula = "10 * tier" } } } }
                },
                new UpgradeDefinition
                {
                    Id = "betterYield",
                    Replaces = "yield",
                    Steps = new[] { new UpgradeStep { Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldPercent, Context = "fell", Value = 50 } } } }
                }
            };

            return new SkillDefinition
            {
                Id = "felling",
                Name = "Felling",
                Unlocks = new[] { new SkillUnlock { Context = "fell", Tool = Items.Axe } },
                XpContexts = new[] { "fell" },
                PointsPerTier = 4,
                Tiers = tiers
            }.Seal();
        }

        private static UpgradeDefinition Single(string id, SkillBonusKind kind, string context, double value) => new UpgradeDefinition
        {
            Id = id,
            Steps = new[] { new UpgradeStep { Bonuses = new[] { new SkillBonus { Kind = kind, Context = context, Value = value } } } }
        };

        private static SkillCatalog CatalogOf(SkillDefinition skill) => new SkillCatalog(new[] { skill });

        [Test]
        public void Contexts_MatchThemselvesAndWhatLiesUnder()
        {
            Assert.IsTrue(SkillContext.Matches("fell", "fell"));
            Assert.IsTrue(SkillContext.Matches("fell", "fell:Oak:prune"));
            Assert.IsTrue(SkillContext.Matches("fell:Oak", "fell:Oak:buck"));
            Assert.IsFalse(SkillContext.Matches("fell", "felling"));
            Assert.IsFalse(SkillContext.Matches("fell:Oak", "fell:Birch"));
            Assert.IsFalse(SkillContext.Matches("", "fell"));
            Assert.AreEqual("mine:Granite", SkillContext.OfBlockHit(Blocks.Stone));
            Assert.AreEqual("dig:Dirt", SkillContext.OfBlockHit(Blocks.Dirt));
        }

        [Test]
        public void ASkill_UnlocksWithItsTool_AndLearnsFromCalories()
        {
            SkillDefinition skill = Felling();
            SkillCatalog catalog = CatalogOf(skill);
            var state = new SkillState();

            Assert.IsFalse(SkillRules.Practise(catalog, state, "fell:Oak", 10f, Items.Shovel), "the wrong tool unlocks nothing");
            Assert.IsFalse(SkillRules.Practise(catalog, state, "mine:Granite", 10f, Items.Axe));
            Assert.IsTrue(SkillRules.Practise(catalog, state, "fell:Oak", 10f, Items.Axe));

            state.TryGet("felling", out SkillProgress progress);
            Assert.IsTrue(progress.Unlocked);
            Assert.AreEqual(10f, progress.Xp, 1e-4f, "the unlocking hit counts already");

            SkillRules.Practise(catalog, state, "fell:Oak:prune", 5f, Items.Axe);
            SkillRules.Practise(catalog, state, "dig:stump:Oak", 50f, Items.Shovel);
            Assert.AreEqual(15f, progress.Xp, 1e-4f, "only its own actions teach it");
        }

        // Hunting: a bow shot unlocks and teaches it; its damage, draw and carcass bonuses apply to every
        // animal, shot and carcass, and to nothing else.
        [Test]
        public void Hunting_UnlocksWithABowShot_AndItsBonusesReachItsActions()
        {
            var tiers = new TierDefinition[SkillDefinition.TierCount];
            for (int t = 0; t < tiers.Length; t++) tiers[t] = new TierDefinition { Name = "T" + (t + 1), XpQuota = 100f, Upgrades = new UpgradeDefinition[0] };
            tiers[0].Upgrades = new[]
            {
                Single("damage", SkillBonusKind.DamagePercent, SkillContext.Hunt, 25),
                Single("drawSpeed", SkillBonusKind.TimePercent, SkillContext.Hunt, 10),
                Single("carcassWeight", SkillBonusKind.WeightPercent, SkillContext.Carcass, 20),
                Single("scout", SkillBonusKind.Interaction, SkillInteractions.Scout, 0)
            };
            SkillDefinition skill = new SkillDefinition
            {
                Id = "hunting",
                Name = "Hunting",
                Unlocks = new[] { new SkillUnlock { Context = SkillContext.Hunt, Tool = Items.Bow } },
                XpContexts = new[] { SkillContext.Hunt },
                PointsPerTier = 8,
                Tiers = tiers
            }.Seal();
            SkillCatalog catalog = CatalogOf(skill);
            var state = new SkillState();
            string shot = SkillContext.Of(SkillContext.Hunt, SkillContext.Shoot);

            Assert.IsFalse(SkillRules.Practise(catalog, state, shot, 2f, Items.Axe), "a shot needs the bow");
            Assert.IsTrue(SkillRules.Practise(catalog, state, shot, 100f, Items.Bow));
            state.TryGet("hunting", out SkillProgress progress);
            Assert.IsTrue(progress.Unlocked);
            foreach (string upgrade in new[] { "damage", "drawSpeed", "carcassWeight", "scout" })
            {
                Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, upgrade), upgrade);
            }

            Assert.AreEqual(25, SkillBonuses.Total(catalog, state, SkillBonusKind.DamagePercent, SkillContext.Of(SkillContext.Hunt, "Deer")), 1e-9);
            Assert.AreEqual(10, SkillBonuses.Total(catalog, state, SkillBonusKind.TimePercent, shot), 1e-9);
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.TimePercent, "fell:Oak"), 1e-9, "not felling");
            Assert.AreEqual(20, SkillBonuses.Total(catalog, state, SkillBonusKind.WeightPercent, SkillContext.Carcass), 1e-9);
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.WeightPercent, SkillContext.Wood), 1e-9, "not wood");
            Assert.IsTrue(SkillBonuses.Has(catalog, state, SkillBonusKind.Interaction, SkillInteractions.Scout));
            Assert.IsFalse(SkillBonuses.Has(catalog, state, SkillBonusKind.Interaction, SkillInteractions.Tracker));
        }

        // Farming: sowing a crop unlocks it, tilling and harvesting teach it; its specialist gives one
        // more crop of its own family only; its chances add up; an upgrade still to come is shown but
        // never bought.
        [Test]
        public void Farming_UnlocksBySowing_ItsSpecialistKeepsToItsFamily_AndLockedUpgradesAreRefused()
        {
            var tiers = new TierDefinition[SkillDefinition.TierCount];
            for (int t = 0; t < tiers.Length; t++) tiers[t] = new TierDefinition { Name = "T" + (t + 1), XpQuota = 100f, Upgrades = new UpgradeDefinition[0] };
            tiers[0].Upgrades = new[]
            {
                Single("yield", SkillBonusKind.YieldPercent, SkillContext.Of(SkillContext.Farm, SkillContext.Harvest), 10),
                Single("seeds", SkillBonusKind.ChancePercent, SkillContext.Of(SkillContext.Farm, SkillContext.Seeds), 15),
                Single("calories", SkillBonusKind.CaloriePercent, SkillContext.Farm, 20),
                new UpgradeDefinition
                {
                    Id = "specialist",
                    MaxChoices = 1,
                    Choices = new[]
                    {
                        new UpgradeChoice { Id = "cereal", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldFlat, Context = "farm:harvest:cereal", Value = 1 } } },
                        new UpgradeChoice { Id = "fruit", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldFlat, Context = "farm:harvest:fruit", Value = 1 } } }
                    }
                },
                new UpgradeDefinition { Id = "selection", Locked = true, Cost = 0 }
            };
            SkillDefinition skill = new SkillDefinition
            {
                Id = "farming",
                Name = "Farming",
                Unlocks = new[] { new SkillUnlock { Context = SkillContext.Of(SkillContext.Farm, SkillContext.Sow) } },
                XpContexts = new[] { SkillContext.Farm },
                PointsPerTier = 8,
                Tiers = tiers
            }.Seal();
            CollectionAssert.IsEmpty(SkillCatalog.Validate(new[] { skill }), "a locked upgrade needs no steps");

            SkillCatalog catalog = CatalogOf(skill);
            var state = new SkillState();
            string wheat = SkillContext.OfCrop(SkillContext.Harvest, CropSpecies.Wheat, "Wheat");
            string apple = SkillContext.OfCrop(SkillContext.Harvest, CropSpecies.AppleTree, "AppleTree");
            Assert.AreEqual("farm:harvest:cereal:Wheat", wheat);

            Assert.IsFalse(SkillRules.Practise(catalog, state, SkillContext.Till, 2f, Items.Hoe), "tilling does not unlock it");
            Assert.IsTrue(SkillRules.Practise(catalog, state, SkillContext.OfCrop(SkillContext.Sow, CropSpecies.Wheat, "Wheat"), 1f, Items.None));
            state.TryGet("farming", out SkillProgress progress);
            SkillRules.Practise(catalog, state, SkillContext.Till, 2f, Items.Hoe);
            SkillRules.Practise(catalog, state, wheat, 97f, Items.Scythe);
            Assert.AreEqual(100f, progress.Xp, 1e-4f, "sowing, tilling and harvesting teach it");

            foreach (string upgrade in new[] { "yield", "seeds", "calories" })
            {
                Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, upgrade), upgrade);
            }

            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "specialist", 0));
            Assert.AreEqual(SkillRefusal.Complete, SkillRules.CanBuy(skill, progress, "specialist", 1), "one specialty only");
            Assert.AreEqual(SkillRefusal.Locked, SkillRules.CanBuy(skill, progress, "selection"), "shown but not available yet");
            Assert.AreEqual(SkillRefusal.Locked, SkillRules.Buy(skill, progress, "selection"));

            Assert.AreEqual(10, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, wheat), 1e-9);
            Assert.AreEqual(1, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldFlat, wheat), 1e-9, "a cereal");
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldFlat, apple), 1e-9, "not a fruit");
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, SkillContext.OfCrop(SkillContext.Seeds, CropSpecies.Wheat, "Wheat")), 1e-9, "the yield is not the seeds'");
            Assert.AreEqual(15, SkillBonuses.Total(catalog, state, SkillBonusKind.ChancePercent, SkillContext.OfCrop(SkillContext.Seeds, CropSpecies.Wheat, "Wheat")), 1e-9);
            Assert.AreEqual(20, SkillBonuses.Total(catalog, state, SkillBonusKind.CaloriePercent, SkillContext.Till), 1e-9, "tilling is farming");
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.ChancePercent, SkillContext.KeepTilled), 1e-9);
        }

        [Test]
        public void Mining_UnlocksWithAPickaxe_ItsYieldIsTheRubbles_AndItsSpecialistsNeedIt()
        {
            var tiers = new TierDefinition[SkillDefinition.TierCount];
            for (int t = 0; t < tiers.Length; t++) tiers[t] = new TierDefinition { Name = "T" + (t + 1), XpQuota = 50f, Upgrades = new UpgradeDefinition[0] };
            tiers[0].Upgrades = new[]
            {
                Single("yield", SkillBonusKind.YieldPercent, SkillContext.Mine, 25),
                Single("rubbleWeight", SkillBonusKind.WeightPercent, SkillContext.Rubble, 25)
            };
            tiers[1].Upgrades = new[]
            {
                new UpgradeDefinition
                {
                    Id = "specialist",
                    MaxChoices = 1,
                    Requires = new[] { "yield" },
                    Choices = new[]
                    {
                        new UpgradeChoice { Id = "rubble", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldPercent, Context = SkillContext.Mine, Value = 50 } } },
                        new UpgradeChoice { Id = "ore", Bonuses = new[] { new SkillBonus { Kind = SkillBonusKind.YieldPercent, Context = SkillContext.Ore, Value = 50 } } }
                    }
                },
                Single("autoPickup", SkillBonusKind.Interaction, SkillInteractions.AutoPickup, 0)
            };
            SkillDefinition skill = new SkillDefinition
            {
                Id = "mining",
                Name = "Mining",
                Unlocks = new[] { new SkillUnlock { Context = SkillContext.Mine, Tool = Items.Pickaxe } },
                XpContexts = new[] { SkillContext.Mine },
                PointsPerTier = 8,
                Tiers = tiers
            }.Seal();

            SkillCatalog catalog = CatalogOf(skill);
            var state = new SkillState();
            string granite = SkillContext.OfBlockHit(Blocks.Stone);
            string ironOre = SkillContext.Of(SkillContext.Ore, Ores.NameOf(OreKind.Iron));
            Assert.AreEqual("mine:Granite", granite);

            Assert.IsFalse(SkillRules.Practise(catalog, state, SkillContext.OfBlockHit(Blocks.Dirt), 1f, Items.Shovel), "digging is not mining");
            Assert.IsTrue(SkillRules.Practise(catalog, state, granite, 60f, Items.Pickaxe));
            state.TryGet("mining", out SkillProgress progress);
            SkillRules.Practise(catalog, state, granite, 60f, Items.Pickaxe);

            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "rubbleWeight"));
            Assert.AreNotEqual(SkillRefusal.None, SkillRules.CanBuy(skill, progress, "specialist", 1), "the specialists need the yield");
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "yield"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "specialist", 1));

            Assert.AreEqual(25, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, granite), 1e-9, "the ore specialist leaves the rubble alone");
            Assert.AreEqual(50, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, ironOre), 1e-9);
            Assert.AreEqual(25, SkillBonuses.Total(catalog, state, SkillBonusKind.WeightPercent, SkillContext.Rubble), 1e-9);
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.WeightPercent, SkillContext.Wood), 1e-9);
            Assert.AreEqual(4, SkillBonuses.Yield(3, 25, 0, 0.0), "3.75 pieces: a fourth with that chance");
            Assert.AreEqual(3, SkillBonuses.Yield(3, 25, 0, 0.9));
        }

        [Test]
        public void Points_ComeAQuarterAtATime_AndTiersOpenByQuota()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true };

            Assert.AreEqual(1, SkillRules.OpenTiers(skill, progress));
            Assert.AreEqual(0, SkillRules.PointsEarned(skill, progress));

            progress.Xp = 24.9f;
            Assert.AreEqual(0, SkillRules.PointsEarned(skill, progress));
            progress.Xp = 25f;
            Assert.AreEqual(1, SkillRules.PointsEarned(skill, progress), "a quarter of 100 kcal: one point of four");
            progress.Xp = 99f;
            Assert.AreEqual(3, SkillRules.PointsEarned(skill, progress));
            Assert.AreEqual(1, SkillRules.OpenTiers(skill, progress));

            progress.Xp = 100f;
            Assert.AreEqual(2, SkillRules.OpenTiers(skill, progress));
            Assert.AreEqual(4, SkillRules.PointsEarned(skill, progress));
            progress.Xp = 100f + 125f;
            Assert.AreEqual(6, SkillRules.PointsEarned(skill, progress), "half of tier 2");

            progress.Xp = skill.MaxXp;
            Assert.AreEqual(5, SkillRules.OpenTiers(skill, progress));
            Assert.AreEqual(20, SkillRules.PointsEarned(skill, progress), "20 points in all");
            Assert.AreEqual(0, SkillRules.OpenTiers(skill, new SkillProgress()), "a locked skill has no tier");
        }

        [Test]
        public void StagedUpgrades_TakeOneStepPerTier()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true, Xp = 50f };

            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "speed"));
            Assert.AreEqual(SkillRefusal.TierClosed, SkillRules.CanBuy(skill, progress, "speed"), "step 2 needs tier 2");

            progress.Xp = 100f + 250f;
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "speed"));
            Assert.AreEqual(2, progress.Of("speed").Steps);
            Assert.AreEqual(2, SkillRules.PointsSpent(skill, progress));
        }

        [Test]
        public void Buying_IsRefusedWithoutPoints_OrForAHiddenOrUnknownUpgrade()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true, Xp = 25f };

            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "autoPrune"));
            Assert.AreEqual(SkillRefusal.Complete, SkillRules.CanBuy(skill, progress, "autoPrune"));
            Assert.AreEqual(SkillRefusal.NotEnoughPoints, SkillRules.CanBuy(skill, progress, "autoBuck"));
            Assert.AreEqual(SkillRefusal.Hidden, SkillRules.CanBuy(skill, progress, "expert"));
            Assert.AreEqual(SkillRefusal.UnknownUpgrade, SkillRules.CanBuy(skill, progress, "nothing"));
            Assert.AreEqual(SkillRefusal.SkillLocked, SkillRules.CanBuy(skill, new SkillProgress(), "autoBuck"));
        }

        [Test]
        public void Requirements_AndChains_AreChecked()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true, Xp = skill.MaxXp };

            Assert.AreEqual(SkillRefusal.RequiresMissing, SkillRules.CanBuy(skill, progress, "yield"));
            Assert.AreEqual(SkillRefusal.ReplacesMissing, SkillRules.CanBuy(skill, progress, "betterYield"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "autoBuck"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "yield"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "betterYield"));
        }

        [Test]
        public void Choices_AreBoughtOneAtATime_UpToTheirLimit()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true, Xp = skill.MaxXp };

            Assert.AreEqual(SkillRefusal.NoChoice, SkillRules.CanBuy(skill, progress, "style"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "style", 1));
            Assert.AreEqual(SkillRefusal.ChoiceTaken, SkillRules.CanBuy(skill, progress, "style", 1));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "style", 0));
            Assert.AreEqual(SkillRefusal.Complete, SkillRules.CanBuy(skill, progress, "style", 2), "two options at most");
            Assert.IsTrue(SkillRules.IsComplete(skill.Tiers[0].Upgrades[3], progress.Of("style")));
        }

        [Test]
        public void Bonuses_UseTheLastStep_AddUp_AndAChainReplaces()
        {
            SkillDefinition skill = Felling();
            SkillCatalog catalog = CatalogOf(skill);
            var state = new SkillState();
            SkillProgress progress = state.Get("felling");
            progress.Unlocked = true;
            progress.Xp = skill.MaxXp;

            SkillRules.Buy(skill, progress, "speed");
            SkillRules.Buy(skill, progress, "speed");
            SkillRules.Buy(skill, progress, "speed");
            Assert.AreEqual(15, SkillBonuses.Total(catalog, state, SkillBonusKind.TimePercent, "fell:Oak:prune"), 1e-9, "the third step's 15 %, not 5 + 10 + 15");
            Assert.AreEqual(0, SkillBonuses.Total(catalog, state, SkillBonusKind.TimePercent, "mine:Granite"), 1e-9);

            SkillRules.Buy(skill, progress, "autoBuck");
            SkillRules.Buy(skill, progress, "yield");
            SkillRules.Buy(skill, progress, "style", 0);
            Assert.AreEqual(10 + 20, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, "fell:Oak"), 1e-9, "the option's 10 % and the formula's 10 × tier 2");
            Assert.AreEqual(10, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, "fell:Birch"), 1e-9);
            Assert.IsTrue(SkillBonuses.Has(catalog, state, SkillBonusKind.Interaction, SkillInteractions.AutoBuck));
            Assert.IsFalse(SkillBonuses.Has(catalog, state, SkillBonusKind.Interaction, SkillInteractions.AutoPrune));

            SkillRules.Buy(skill, progress, "betterYield");
            Assert.AreEqual(10 + 50, SkillBonuses.Total(catalog, state, SkillBonusKind.YieldPercent, "fell:Oak"), 1e-9, "the chained upgrade takes the place of the one it replaces");
        }

        // The /skill xp command: experience given unlocks the skill and stops at its maximum; taken,
        // it takes back what it no longer opens or pays for, the highest tier first, and never goes
        // under 0. /skill reset forgets the skill.
        [Test]
        public void ExperienceGivenAndTaken_TakesBackWhatItNoLongerPaysFor()
        {
            SkillDefinition skill = Felling();
            var state = new SkillState();
            SkillProgress progress = state.Get("felling");

            Assert.IsTrue(SkillRules.AddXp(skill, progress, 100f));
            Assert.IsTrue(progress.Unlocked, "a gain unlocks it");
            Assert.AreEqual(2, SkillRules.OpenTiers(skill, progress));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "autoBuck"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "speed"));
            Assert.AreEqual(SkillRefusal.None, SkillRules.Buy(skill, progress, "yield"), "tier 2, requires autoBuck");
            Assert.AreEqual(3, SkillRules.PointsSpent(skill, progress));

            Assert.IsTrue(SkillRules.AddXp(skill, progress, -60f));
            Assert.AreEqual(40f, progress.Xp, 1e-4f);
            Assert.AreEqual(1, SkillRules.OpenTiers(skill, progress));
            Assert.IsFalse(progress.Of("yield").Any, "its tier is closed again");
            Assert.IsFalse(progress.Of("speed").Any, "one point left: the last upgrade of the tier goes first");
            Assert.IsTrue(progress.Of("autoBuck").Any);
            Assert.AreEqual(0, SkillRules.PointsLeft(skill, progress));

            Assert.IsTrue(SkillRules.AddXp(skill, progress, -1000f));
            Assert.AreEqual(0f, progress.Xp);
            Assert.IsTrue(progress.Unlocked, "taking experience does not lock it");
            Assert.AreEqual(0, progress.Upgrades.Count);

            SkillRules.AddXp(skill, progress, 1e9f);
            Assert.AreEqual(skill.MaxXp, progress.Xp, 1e-3f, "no more than the skill holds");
            Assert.IsFalse(SkillRules.AddXp(skill, progress, 10f), "already full: nothing changes");

            Assert.IsTrue(state.Remove("felling"));
            Assert.IsFalse(state.TryGet("felling", out _));
            Assert.IsFalse(state.Remove("felling"));
        }

        // An upgrade whose requirement was taken back goes with it.
        [Test]
        public void AnUpgrade_GoesWithWhatItRequires()
        {
            SkillDefinition skill = Felling();
            var progress = new SkillProgress { Unlocked = true, Xp = skill.MaxXp };
            SkillRules.Buy(skill, progress, "autoBuck");
            SkillRules.Buy(skill, progress, "yield");
            progress.Upgrades.Remove("autoBuck");

            Assert.IsTrue(SkillRules.TrimToExperience(skill, progress));
            Assert.IsFalse(progress.Of("yield").Any);
        }

        [Test]
        public void Bonuses_ApplyWithFloors()
        {
            Assert.AreEqual(8, SkillBonuses.Hits(8, 5), "8 × 0.95 = 7.6, rounded up");
            Assert.AreEqual(6, SkillBonuses.Hits(8, 25));
            Assert.AreEqual(1, SkillBonuses.Hits(8, 99), "never under a tenth, nor one hit");
            Assert.AreEqual(1, SkillBonuses.Hits(1, 50));
            Assert.AreEqual(0.75, SkillBonuses.Factor(25), 1e-9);
            Assert.AreEqual(0.1, SkillBonuses.Factor(200), 1e-9);
            Assert.AreEqual(4, SkillBonuses.Yield(4, 0, 0, 0.99));
            Assert.AreEqual(4, SkillBonuses.Yield(4, 10, 0, 0.5), "4.4: one more with a chance of 0.4");
            Assert.AreEqual(5, SkillBonuses.Yield(4, 10, 0, 0.3));
            Assert.AreEqual(6, SkillBonuses.Yield(4, 0, 2, 0.9));
            Assert.AreEqual(5f, SkillBonuses.Seconds(10f, 50, 0), 1e-5f);
            Assert.AreEqual(1f, SkillBonuses.Seconds(10f, 50, 20), 1e-5f);
        }

        [Test]
        public void TheState_SurvivesASaveAndReload()
        {
            var state = new SkillState();
            SkillProgress progress = state.Get("felling");
            progress.Unlocked = true;
            progress.Xp = 321.5f;
            progress.Upgrades["speed"] = new UpgradeProgress { Steps = 3 };
            progress.Upgrades["style"] = new UpgradeProgress { Choices = 5 };
            state.Get("unknown").Xp = 4f;

            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) state.Write(writer);
            stream.Position = 0;
            var loaded = new SkillState();
            using (var reader = new BinaryReader(stream)) loaded.Read(reader);

            Assert.IsTrue(loaded.TryGet("felling", out SkillProgress read));
            Assert.IsTrue(read.Unlocked);
            Assert.AreEqual(321.5f, read.Xp);
            Assert.AreEqual(3, read.Of("speed").Steps);
            Assert.AreEqual(2, read.Of("style").ChoiceCount);
            Assert.IsTrue(loaded.TryGet("unknown", out _), "ids no skill has are kept");
        }

        [Test]
        public void PlayerSkills_AreSavedWithThePlayer()
        {
            var store = new PlayerStore();
            PlayerState state = store.GetOrAdd("player");
            SkillProgress progress = state.Skills.Get("felling");
            progress.Unlocked = true;
            progress.Xp = 42f;

            var stream = new MemoryStream();
            store.Write(stream);
            stream.Position = 0;
            PlayerStore loaded = PlayerStore.Read(stream);

            Assert.IsTrue(loaded.GetOrAdd("player").Skills.TryGet("felling", out SkillProgress read));
            Assert.AreEqual(42f, read.Xp);
        }

        [Test]
        public void Validation_FindsWhatIsWrong()
        {
            Assert.IsEmpty(SkillCatalog.Validate(new[] { Felling() }));

            SkillDefinition broken = Felling();
            broken.Tiers[0].Upgrades[2].Requires = new[] { "yield" };
            broken.Tiers[1].Upgrades[0].Steps[0].Bonuses[0].Formula = "10 * (tier";
            var problems = SkillCatalog.Validate(new[] { broken, Felling() });
            Assert.AreEqual(3, problems.Count, string.Join("\n", problems));
        }
    }
}
