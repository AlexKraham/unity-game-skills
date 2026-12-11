using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameSkills.Evidence
{
    /// <summary>
    /// Objective pixel statistics of a capture, cited as measured evidence in the
    /// visual scorecard. Computed on a coarse grid so the cost stays trivial.
    /// </summary>
    [Serializable]
    public struct PixelMetrics
    {
        public int colorBuckets;
        public double colorEntropyBits;
        public double edgeDensity;
        public double luminanceMean;
        public double luminanceP5;
        public double luminanceP95;
        public double luminanceContrast;
        public double dominantColorShare;
        public double nonBackgroundShare;

        public const int GridColumns = 160;
        public const int GridRows = 90;
        public const double EdgeThreshold = 12.0;

        public static PixelMetrics Compute(Color32[] pixels, int width, int height)
        {
            if (pixels == null) throw new ArgumentNullException(nameof(pixels));
            if (width <= 0 || height <= 0 || pixels.Length < width * height)
                throw new ArgumentException("pixel buffer does not match the given size");

            int stepX = Math.Max(1, width / GridColumns);
            int stepY = Math.Max(1, height / GridRows);
            int cols = width / stepX;
            int rows = height / stepY;
            var luminance = new double[cols * rows];
            var buckets = new Dictionary<int, int>();
            int samples = 0;

            for (int gy = 0; gy < rows; gy++)
            {
                for (int gx = 0; gx < cols; gx++)
                {
                    Color32 c = pixels[gy * stepY * width + gx * stepX];
                    luminance[gy * cols + gx] = 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
                    int key = ((c.r >> 4) << 8) | ((c.g >> 4) << 4) | (c.b >> 4);
                    buckets.TryGetValue(key, out int count);
                    buckets[key] = count + 1;
                    samples++;
                }
            }

            var sorted = (double[])luminance.Clone();
            Array.Sort(sorted);
            double sum = 0;
            for (int i = 0; i < sorted.Length; i++) sum += sorted[i];
            double p5 = sorted[(int)(sorted.Length * 0.05)];
            double p95 = sorted[(int)(sorted.Length * 0.95)];

            double entropy = 0;
            int dominant = 0;
            foreach (int count in buckets.Values)
            {
                double p = (double)count / samples;
                entropy -= p * Math.Log(p, 2.0);
                if (count > dominant) dominant = count;
            }

            int edges = 0;
            int checkedCells = 0;
            for (int gy = 0; gy < rows - 1; gy++)
            {
                for (int gx = 0; gx < cols - 1; gx++)
                {
                    int i = gy * cols + gx;
                    double dx = Math.Abs(luminance[i] - luminance[i + 1]);
                    double dy = Math.Abs(luminance[i] - luminance[i + cols]);
                    if (Math.Max(dx, dy) > EdgeThreshold) edges++;
                    checkedCells++;
                }
            }

            return new PixelMetrics
            {
                colorBuckets = buckets.Count,
                colorEntropyBits = Math.Round(entropy, 2),
                edgeDensity = checkedCells > 0 ? Math.Round((double)edges / checkedCells, 3) : 0,
                luminanceMean = Math.Round(sum / sorted.Length, 1),
                luminanceP5 = Math.Round(p5, 1),
                luminanceP95 = Math.Round(p95, 1),
                luminanceContrast = Math.Round(p95 - p5, 1),
                dominantColorShare = Math.Round((double)dominant / samples, 3),
                nonBackgroundShare = Math.Round(1.0 - (double)dominant / samples, 3),
            };
        }

        /// <summary>
        /// The blank-frame test: a capture counts as drawn when its sampled pixels
        /// span more than a few levels or more than a few colour buckets.
        /// </summary>
        public static bool IsNonBlank(Color32[] pixels, int width, int height, out int variance, out int buckets)
        {
            int total = width * height;
            int stride = Math.Max(1, total / 4096);
            int min = 255;
            int max = 0;
            var colors = new HashSet<int>();
            for (int i = 0; i < total; i += stride)
            {
                Color32 c = pixels[i];
                min = Math.Min(min, Math.Min(c.r, Math.Min(c.g, c.b)));
                max = Math.Max(max, Math.Max(c.r, Math.Max(c.g, c.b)));
                colors.Add(((c.r >> 4) << 8) | ((c.g >> 4) << 4) | (c.b >> 4));
            }
            variance = max - min;
            buckets = colors.Count;
            return variance > 8 || buckets > 3;
        }
    }
}
