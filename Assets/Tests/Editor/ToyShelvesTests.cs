using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using NUnit.Framework;
using UnityEditor;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class ToyShelvesTests
    {
        private static readonly ToyCategory[] FiveToys =
        {
            ToyCategory.Classic, ToyCategory.Classic, ToyCategory.Music, ToyCategory.Space, ToyCategory.Space
        };

        [Test]
        public void Shelves_FollowTheBuildOrder_AndCountWhatStands()
        {
            var shelves = new ToyShelves(FiveToys);

            Assert.That(shelves.All.Count, Is.EqualTo(3));
            Assert.That(shelves.All[2].Category, Is.EqualTo(ToyCategory.Space));
            Assert.That(shelves.All[2].Toys, Is.EqualTo(new[] { 3, 4 }));
            Assert.That(shelves.All[0].CountBuilt(1), Is.EqualTo(1));
            Assert.That(shelves.All[2].CountBuilt(4), Is.EqualTo(1));
            Assert.That(shelves.ToyCount, Is.EqualTo(5));
        }

        [TestCase(0, null, ToyCategory.Classic)]
        [TestCase(1, null, ToyCategory.Classic)]
        [TestCase(2, ToyCategory.Classic, ToyCategory.Music)]
        [TestCase(3, ToyCategory.Music, ToyCategory.Space)]
        [TestCase(4, null, ToyCategory.Space)]
        [TestCase(5, ToyCategory.Space, null)]
        public void LastToyOfAShelf_FillsIt_AndTheNextShelfFollows(int built, ToyCategory? filled, ToyCategory? current)
        {
            var shelves = new ToyShelves(FiveToys);

            Assert.That(shelves.FindJustFilled(built)?.Category, Is.EqualTo(filled));
            Assert.That(shelves.FindCurrent(built)?.Category, Is.EqualTo(current));
        }

        [Test]
        public void ToyAddedToAFullShelfLater_FillsItAgainOnlyWhenItIsBuilt()
        {
            var shelves = new ToyShelves(new[] { ToyCategory.Classic, ToyCategory.Music, ToyCategory.Classic });

            Assert.That(shelves.FindJustFilled(1), Is.Null);
            Assert.That(shelves.FindJustFilled(2).Category, Is.EqualTo(ToyCategory.Music));
            Assert.That(shelves.FindJustFilled(3).Category, Is.EqualTo(ToyCategory.Classic));
        }

        [Test]
        public void EveryShippedToy_HasAThumbnail_AndEveryShelfAName()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>("Assets/Config/BuildStructureCatalog.asset");
            var config = AssetDatabase.LoadAssetAtPath<ToyShopConfig>("Assets/Config/Presentation/ToyShopConfig.asset");
            for (int toy = 0; toy < catalog.Count; toy++)
                Assert.That(catalog.GetThumbnail(toy), Is.Not.Null, catalog.GetName(toy) + " has no thumbnail.");
            foreach (ToyShelf shelf in catalog.CreateShelves().All)
                Assert.That(config.GetName(shelf.Category), Is.Not.Empty);
        }
    }
}
