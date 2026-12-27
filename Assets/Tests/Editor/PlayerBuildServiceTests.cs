using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class PlayerBuildServiceTests
    {
        private sealed class MemoryBuildPersistence : IPlayerBuildPersistence
        {
            public PlayerBuildState State;
            public int Saves;
            public PlayerBuildState Load() => State;

            public void Save(PlayerBuildState state)
            {
                State = state;
                Saves++;
            }
        }

        private sealed class FakeMeta : IPlayerMetaService
        {
            public int WinStreak => 0;
            public int PiggyBankCoins => 0;
            public int CollectedBlocks { get; set; }
            public void RecordRetry(int levelNumber) { }
            public LevelRewardReceipt CompleteLevel(int levelNumber, int coinReward, int blockCount) => default;
            public void UpdateUnshownCoinReward(int coinReward) { }

            public bool TryTakeUnshownReceipt(out LevelRewardReceipt receipt)
            {
                receipt = default;
                return false;
            }
        }

        private readonly List<Object> created = new List<Object>();
        private BuildStructureCatalog catalog;
        private MemoryBuildPersistence persistence;
        private FakeMeta meta;
        private int coins;
        private PlayerBuildService service;

        [SetUp]
        public void SetUp()
        {
            coins = 0;
            persistence = new MemoryBuildPersistence();
            meta = new FakeMeta { CollectedBlocks = 10 };
            catalog = ScriptableObject.CreateInstance<BuildStructureCatalog>();
            created.Add(catalog);
            var data = new SerializedObject(catalog);
            SerializedProperty structures = data.FindProperty("structures");
            structures.arraySize = 2;
            for (int index = 0; index < 2; index++)
            {
                SerializedProperty structure = structures.GetArrayElementAtIndex(index);
                structure.FindPropertyRelative("picture").objectReferenceValue = SolidPicture(3, 2);
                structure.FindPropertyRelative("coinReward").intValue = 100 * (index + 1);
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            service = CreateService();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in created)
                Object.DestroyImmediate(item);
            created.Clear();
        }

        [Test]
        public void Place_SpendsBlocks_AndNeverMoreThanThereAre()
        {
            meta.CollectedBlocks = 4;

            Assert.That(service.Place(3, out bool finished), Is.EqualTo(3));
            Assert.That(finished, Is.False);
            Assert.That(service.BlockBalance, Is.EqualTo(1));
            Assert.That(service.Place(3, out finished), Is.EqualTo(1));
            Assert.That(finished, Is.False);
            Assert.That(service.PlacedBlocks, Is.EqualTo(4));
            Assert.That(service.CanBuild, Is.False);
            Assert.That(service.Place(3, out finished), Is.Zero);
        }

        [Test]
        public void LastBlock_PaysOnce_Saves_AndOpensTheNextStructure()
        {
            BuildPlan first = service.Current;

            Assert.That(service.Place(50, out bool finished), Is.EqualTo(6), "Blocks must not run over into the next structure.");
            Assert.That(finished, Is.True);
            Assert.That(coins, Is.EqualTo(100));
            Assert.That(service.Current, Is.Not.Null.And.Not.SameAs(first));
            Assert.That(service.PlacedBlocks, Is.Zero);
            Assert.That(service.BlockBalance, Is.EqualTo(4));
            Assert.That(persistence.State.structureIndex, Is.EqualTo(1));
            Assert.That(persistence.State.spentBlocks, Is.EqualTo(6));

            service.Save();
            Assert.That(persistence.Saves, Is.EqualTo(1), "Nothing changed since the structure was saved.");
        }

        [Test]
        public void Progress_SurvivesARestart()
        {
            service.Place(4, out _);
            Assert.That(persistence.Saves, Is.Zero, "Placing must not write on every block.");
            service.Save();
            service = CreateService();

            Assert.That(service.PlacedBlocks, Is.EqualTo(4));
            Assert.That(service.BlockBalance, Is.EqualTo(6));
        }

        [Test]
        public void AfterTheLastStructure_BlocksAreKept()
        {
            meta.CollectedBlocks = 20;
            service.Place(6, out _);
            service.Place(6, out _);

            Assert.That(coins, Is.EqualTo(300));
            Assert.That(service.IsEverythingBuilt, Is.True);
            Assert.That(service.CanBuild, Is.False);
            Assert.That(service.PlacedBlocks, Is.EqualTo(service.Current.Blocks.Count), "The last structure must stay finished.");
            Assert.That(service.Place(1, out bool finished), Is.Zero);
            Assert.That(finished, Is.False);
            Assert.That(CreateService().BlockBalance, Is.EqualTo(8));
        }

        [Test]
        public void StructureThatGotSmaller_CanStillBeFinished()
        {
            persistence.State = new PlayerBuildState { placedBlocks = 40, spentBlocks = 40 };
            meta.CollectedBlocks = 41;
            service = CreateService();

            Assert.That(service.Place(1, out bool finished), Is.EqualTo(1));
            Assert.That(finished, Is.True);
        }

        [Test]
        public void Plan_WideWall_RisesSectionBySection()
        {
            var pixels = new Color32[15 * 6];
            for (int index = 0; index < pixels.Length; index++)
                pixels[index] = Red;
            IReadOnlyList<BuildBlock> blocks = BuildPlan.FromPixels("Wall", 5, 15, pixels).Blocks;

            Assert.That(blocks.Count, Is.EqualTo(pixels.Length));
            AssertColumns(blocks, 0, 0, 4);
            AssertColumns(blocks, 30, 10, 14);
            AssertColumns(blocks, 60, 5, 9);
            Assert.That(blocks[5].Y, Is.EqualTo(1));
            Assert.That(blocks[5].X, Is.EqualTo(4), "The next block must be beside the last one.");
        }

        [Test]
        public void Plan_FinishesOnePartBeforeTheNext_AndKeepsDetailsWithTheirPart()
        {
            // A wall with a blue door and its yellow knob, then a red roof, and a cloud beside it.
            BuildPlan plan = Draw(
                "RRR.....",
                "RRR.....",
                "WWWWW..C",
                "WBBBW.CC",
                "WBBBW.CC",
                "WBYBW...",
                "WBBBW...");

            string order = string.Empty;
            foreach (BuildBlock block in plan.Blocks)
                order += Letter(block.Color);
            // The cloud is lower than the roof, but nothing holds it.
            Assert.That(order, Is.EqualTo("WWWWWWWWWWWWW" + "BBBBYBBBBBBB" + "RRRRRR" + "CCCCC"));
        }

        [Test]
        public void HoldPace_BuildsOnTheFirstTouch_AndSpeedsUp()
        {
            var pace = new HoldBuildPace(6f, 30f, 2f);
            pace.Begin();
            Assert.That(pace.Advance(0f), Is.EqualTo(1));

            int firstSecond = 0;
            int thirdSecond = 0;
            for (int frame = 0; frame < 180; frame++)
            {
                int blocks = pace.Advance(1f / 60f);
                if (frame < 60)
                    firstSecond += blocks;
                else if (frame >= 120)
                    thirdSecond += blocks;
            }

            Assert.That(firstSecond, Is.InRange(11, 13));
            Assert.That(thirdSecond, Is.InRange(29, 31));
        }

        [Test]
        public void Melody_ClimbsOnce_ThenWalksOverTheTopNotes()
        {
            var notes = new List<int>();
            for (int step = 0; step < 12; step++)
                notes.Add(BuildMelody.ResolveNote(step, 5, 3));

            Assert.That(notes, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 3, 2, 3, 4, 3, 2, 3 }));
        }

        [Test]
        public void Catalog_EveryStructureCanBeBuilt()
        {
            var shipped = AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>("Assets/Config/BuildStructureCatalog.asset");

            Assert.That(shipped.Count, Is.GreaterThan(0));
            for (int index = 0; index < shipped.Count; index++)
            {
                BuildPlan plan = shipped.CreatePlan(index);
                var places = new HashSet<Vector2Int>();
                foreach (BuildBlock block in plan.Blocks)
                    Assert.That(places.Add(new Vector2Int(block.X, block.Y)), Is.True, $"{plan.Name} has a block twice.");
                Assert.That(plan.Name, Is.Not.Empty);
                Assert.That(plan.Blocks.Count, Is.GreaterThan(20), plan.Name);
                Assert.That(plan.CoinReward, Is.GreaterThan(0), plan.Name);
            }
        }

        private static readonly Color32 Red = new Color32(230, 40, 40, 255);

        private static readonly Dictionary<char, Color32> Paints = new Dictionary<char, Color32>
        {
            ['.'] = new Color32(0, 0, 0, 0),
            ['R'] = Red,
            ['W'] = new Color32(200, 200, 200, 255),
            ['B'] = new Color32(0, 0, 255, 255),
            ['Y'] = new Color32(255, 255, 0, 255),
            ['C'] = new Color32(255, 255, 255, 255)
        };

        /// <param name="rows">From the top down, one letter for each block.</param>
        private static BuildPlan Draw(params string[] rows)
        {
            int width = rows[0].Length;
            var pixels = new Color32[width * rows.Length];
            for (int index = 0; index < pixels.Length; index++)
                pixels[index] = Paints[rows[rows.Length - 1 - index / width][index % width]];
            return BuildPlan.FromPixels("Test", 5, width, pixels);
        }

        private static char Letter(Color32 color)
        {
            foreach (KeyValuePair<char, Color32> paint in Paints)
            {
                if (paint.Value.Equals(color))
                    return paint.Key;
            }

            return '?';
        }

        /// <summary>The 30 blocks from this one on must fill exactly these columns.</summary>
        private static void AssertColumns(IReadOnlyList<BuildBlock> blocks, int first, int left, int right)
        {
            for (int index = first; index < first + 30; index++)
                Assert.That(blocks[index].X, Is.InRange(left, right), $"Block {index}");
        }

        private PlayerBuildService CreateService()
        {
            return new PlayerBuildService(catalog, meta, persistence, amount => coins += amount);
        }

        private Texture2D SolidPicture(int width, int height)
        {
            var picture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            created.Add(picture);
            var pixels = new Color32[width * height];
            for (int index = 0; index < pixels.Length; index++)
                pixels[index] = new Color32(200, 40, 40, 255);
            picture.SetPixels32(pixels);
            picture.Apply();
            return picture;
        }
    }
}
