using Game.Core;
using NUnit.Framework;

namespace Game.Tests
{
    public sealed class SeededRandomTests
    {
        [Test]
        public void MatchesTheReferenceMulberry32Sequence()
        {
            var random = new SeededRandom(1);
            Assert.AreEqual(2693262067u, random.NextUInt());
            Assert.AreEqual(11749833u, random.NextUInt());
            Assert.AreEqual(2265367787u, random.NextUInt());
            Assert.AreEqual(4213581821u, random.NextUInt());

            random.Reseed(12345);
            Assert.AreEqual(4207900869u, random.NextUInt());
            Assert.AreEqual(1317490944u, random.NextUInt());
        }

        [Test]
        public void SameSeedGivesTheSameValuesAndStaysInRange()
        {
            var a = new SeededRandom(42);
            var b = new SeededRandom(42);
            for (int i = 0; i < 2000; i++)
            {
                float value = a.NextFloat();
                Assert.AreEqual(value, b.NextFloat());
                Assert.GreaterOrEqual(value, 0f);
                Assert.Less(value, 1f);
            }
            for (int i = 0; i < 200; i++)
            {
                int roll = a.Range(3, 9);
                Assert.GreaterOrEqual(roll, 3);
                Assert.Less(roll, 9);
            }
        }
    }
}
