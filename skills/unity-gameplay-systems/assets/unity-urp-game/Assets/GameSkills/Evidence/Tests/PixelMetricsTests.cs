using NUnit.Framework;
using UnityEngine;

namespace GameSkills.Evidence.Tests
{
    public sealed class PixelMetricsTests
    {
        [Test]
        public void FlatImageIsBlank()
        {
            var pixels = new Color32[320 * 180];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(20, 20, 20, 255);

            Assert.IsFalse(PixelMetrics.IsNonBlank(pixels, 320, 180, out int variance, out int buckets));
            Assert.AreEqual(0, variance);
            Assert.AreEqual(1, buckets);

            PixelMetrics metrics = PixelMetrics.Compute(pixels, 320, 180);
            Assert.AreEqual(0, metrics.colorEntropyBits);
            Assert.AreEqual(1, metrics.dominantColorShare);
            Assert.AreEqual(0, metrics.edgeDensity);
            Assert.AreEqual(0, metrics.luminanceContrast);
        }

        [Test]
        public void SplitImageHasOneBitOfEntropyAndFullContrast()
        {
            const int width = 320;
            const int height = 180;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    byte v = x < width / 2 ? (byte)0 : (byte)255;
                    pixels[y * width + x] = new Color32(v, v, v, 255);
                }
            }

            Assert.IsTrue(PixelMetrics.IsNonBlank(pixels, width, height, out _, out _));
            PixelMetrics metrics = PixelMetrics.Compute(pixels, width, height);
            Assert.AreEqual(1, metrics.colorEntropyBits);
            Assert.AreEqual(0.5, metrics.dominantColorShare);
            Assert.AreEqual(255, metrics.luminanceContrast, 0.2);
            Assert.Greater(metrics.edgeDensity, 0);
            Assert.Less(metrics.edgeDensity, 0.02);
        }

        [Test]
        public void JsonWriterWritesNullsNestingAndEscapes()
        {
            var json = new JsonWriter();
            json.BeginObject().Field("state", (string)null).Field("text", "a\"b\n");
            json.Name("rows").BeginArray().BeginObject().Field("ok", true).Field("n", 3L).EndObject().EndArray();
            json.Name("empty").BeginArray().EndArray();
            json.EndObject();

            string compact = json.ToString().Replace("\n", "").Replace(" ", "");
            Assert.AreEqual("{\"state\":null,\"text\":\"a\\\"b\\n\",\"rows\":[{\"ok\":true,\"n\":3}],\"empty\":[]}", compact);
        }
    }
}
