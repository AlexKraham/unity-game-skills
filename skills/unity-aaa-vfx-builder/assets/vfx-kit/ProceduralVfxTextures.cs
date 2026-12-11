using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameSkills.Vfx
{
    /// <summary>
    /// The four shared VFX textures. Bake one set at load, hand it to every effect, dispose it on teardown.
    /// </summary>
    public sealed class VfxTextureSet : IDisposable
    {
        /// <summary>Seamless, Repeat. R domain-warped FBM, G 4:1 painterly streaks, B 8:1 shreds, A Voronoi ridges.</summary>
        public Texture2D Noise { get; }
        /// <summary>Seamless, Repeat. RG divergence-free velocity packed to [0, 1], B speed, A stream function.</summary>
        public Texture2D Flowmap { get; }
        /// <summary>Clamp. R top-lit shading, G coarse billow, B fine erosion, A soft silhouette.</summary>
        public Texture2D SmokePuff { get; }
        /// <summary>Clamp. RGBA four-point star: hot core, cross needles, radial fade.</summary>
        public Texture2D StarGlint { get; }

        public VfxTextureSet(Texture2D noise, Texture2D flowmap, Texture2D smokePuff, Texture2D starGlint)
        {
            Noise = noise;
            Flowmap = flowmap;
            SmokePuff = smokePuff;
            StarGlint = starGlint;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(Noise);
            CoreUtils.Destroy(Flowmap);
            CoreUtils.Destroy(SmokePuff);
            CoreUtils.Destroy(StarGlint);
        }
    }

    /// <summary>
    /// Bakes the shared procedural VFX textures on the CPU from a seed: no image files, no network, no
    /// UnityEngine.Random. Each bake writes straight into the texture's own pixel memory and then releases the
    /// CPU copy, so nothing is left for the garbage collector and nothing is allocated per frame. A full set
    /// takes tens of milliseconds; bake it during load, not during play.
    /// </summary>
    public static class ProceduralVfxTextures
    {
        /// <summary>Bakes the whole set. The mobile sizes stay at or under 256 pixels.</summary>
        public static VfxTextureSet Bake(int seed = 1, bool mobile = false)
        {
            return new VfxTextureSet(
                BakeNoiseAtlas(mobile ? 256 : 320, seed),
                BakeFlowmap(mobile ? 192 : 256, seed),
                BakeSmokePuff(mobile ? 192 : 256, seed),
                BakeStarGlint(128));
        }

        /// <summary>
        /// Seamless 4-channel noise atlas. R domain-warped organic FBM (erosion, vortex wisps, plasma),
        /// G 4:1 anisotropic painterly streaks, B 8:1 crisp energy shreds, A Voronoi caustic ridges (domes,
        /// cracks, shields).
        /// </summary>
        public static Texture2D BakeNoiseAtlas(int size = 320, int seed = 1)
        {
            int s = SeedOffset(seed);
            Texture2D tex = CreateTexture("VfxNoiseAtlas", size, TextureWrapMode.Repeat, 4);
            NativeArray<Color32> pixels = tex.GetPixelData<Color32>(0);
            float inv = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * inv;
                for (int x = 0; x < size; x++)
                {
                    float u = x * inv;
                    float wx = PeriodicFbm(u, v, 4, 4, 3, s + 11) - 0.5f;
                    float wy = PeriodicFbm(u, v, 4, 4, 3, s + 29) - 0.5f;

                    float r = PeriodicFbm(u + wx * 0.26f, v + wy * 0.26f, 5, 5, 4, s + 47);
                    float gWarp = (PeriodicFbm(u, v, 3, 8, 2, s + 71) - 0.5f) * 0.15f;
                    float g = PeriodicFbm(u + gWarp * 0.4f, v + gWarp * 0.15f, 3, 14, 4, s + 103);
                    float bRaw = PeriodicFbm(u, v + wy * 0.08f, 4, 24, 3, s + 157);
                    float b = (bRaw - 0.27f) * 2.15f;
                    float a = PeriodicVoronoiEdge(u + wx * 0.08f, v + wy * 0.08f, 7, 7, s + 211);

                    pixels[y * size + x] = new Color32(ToByte(r), ToByte(g), ToByte(b), ToByte(a));
                }
            }

            tex.Apply(true, true);
            return tex;
        }

        /// <summary>
        /// Seamless divergence-free 2D curl flowmap for 2-phase UV advection. RG signed velocity
        /// (dPsi/dy, -dPsi/dx) packed into [0, 1], B speed, A the stream function.
        /// </summary>
        public static Texture2D BakeFlowmap(int size = 256, int seed = 1)
        {
            int s = SeedOffset(seed);
            Texture2D tex = CreateTexture("VfxFlowmap", size, TextureWrapMode.Repeat, 1);
            NativeArray<Color32> pixels = tex.GetPixelData<Color32>(0);
            var psi = new NativeArray<float>(size * size, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            float inv = 1f / size;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    psi[y * size + x] = PeriodicFbm(x * inv, y * inv, 4, 4, 4, s + 521);
                }
            }

            float gain = size * 0.14f;
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dPsiDx = (psi[y * size + xp] - psi[y * size + xm]) * gain;
                    float dPsiDy = (psi[yp * size + x] - psi[ym * size + x]) * gain;

                    float vx = Mathf.Clamp(dPsiDy, -1f, 1f);
                    float vy = Mathf.Clamp(-dPsiDx, -1f, 1f);
                    float speed = Mathf.Sqrt(vx * vx + vy * vy);

                    pixels[y * size + x] = new Color32(
                        ToByte(vx * 0.5f + 0.5f),
                        ToByte(vy * 0.5f + 0.5f),
                        ToByte(speed),
                        ToByte(psi[y * size + x]));
                }
            }

            psi.Dispose();
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>
        /// Stylised painterly smoke puff. R top-lit shading (brighter towards V = 1), G coarse billow FBM,
        /// B fine erosion detail, A soft radial silhouette.
        /// </summary>
        public static Texture2D BakeSmokePuff(int size = 256, int seed = 1)
        {
            int s = SeedOffset(seed);
            Texture2D tex = CreateTexture("VfxSmokePuff", size, TextureWrapMode.Clamp, 1);
            NativeArray<Color32> pixels = tex.GetPixelData<Color32>(0);
            float inv = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * inv;
                float ny = v * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float u = x * inv;
                    float nx = u * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    float billow = PeriodicFbm(u, v, 4, 4, 4, s + 313);
                    float fine = PeriodicFbm(u, v, 8, 8, 3, s + 409);

                    float shape = (1f - r) * 1.18f + (billow - 0.48f) * 0.68f;
                    float topLit = 0.38f + (0.5f + ny * 0.48f) * 0.48f + (fine - 0.5f) * 0.42f;

                    pixels[y * size + x] = new Color32(ToByte(topLit), ToByte(billow), ToByte(fine), ToByte(shape));
                }
            }

            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Crisp four-point concave star glint for sparks, embers and motes. Not seeded: it has no noise.</summary>
        public static Texture2D BakeStarGlint(int size = 128)
        {
            Texture2D tex = CreateTexture("VfxStarGlint", size, TextureWrapMode.Clamp, 1);
            NativeArray<Color32> pixels = tex.GetPixelData<Color32>(0);
            float inv = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * inv * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ax = Mathf.Abs(nx);
                    float ay = Mathf.Abs(ny);

                    float core = Mathf.Exp(-r * r * 28f);
                    float spikeX = Mathf.Exp(-ay * 18f) * Mathf.Max(0f, 1f - ax * 1.04f);
                    float spikeY = Mathf.Exp(-ax * 18f) * Mathf.Max(0f, 1f - ay * 1.04f);
                    float spikes = Mathf.Pow(Mathf.Max(0.0001f, Mathf.Max(spikeX, spikeY)), 1.35f) * 0.92f;
                    float halo = Mathf.Exp(-r * r * 6.5f) * 0.32f * Mathf.Max(0f, 1f - r);
                    float edgeFade = Mathf.Clamp01((1f - r) * 4.5f);

                    byte value = ToByte((core + spikes + halo) * edgeFade);
                    pixels[y * size + x] = new Color32(value, value, value, value);
                }
            }

            tex.Apply(true, true);
            return tex;
        }

        // Linear (data, not colour), mipmapped, trilinear. Readable until Apply(true, true) uploads it.
        static Texture2D CreateTexture(string name, int size, TextureWrapMode wrap, int aniso)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Trilinear,
                anisoLevel = aniso,
            };
        }

        static int SeedOffset(int seed)
        {
            unchecked
            {
                return seed * 7919;
            }
        }

        static byte ToByte(float v)
        {
            return (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
        }

        static float Hash2(int ix, int iy, int seed)
        {
            unchecked
            {
                uint n = (uint)ix * 374761393u + (uint)iy * 668265263u + (uint)seed * 1442695041u;
                n = (n ^ (n >> 13)) * 1274126177u;
                n ^= n >> 16;
                return (n >> 8) * (1f / 16777216f);
            }
        }

        static int Wrap(int i, int period)
        {
            int m = i % period;
            return m < 0 ? m + period : m;
        }

        // Value noise whose lattice wraps every (px, py) cells, so the texture tiles with no seam.
        static float PeriodicNoise(float x, float y, int px, int py, int seed)
        {
            int fx = Mathf.FloorToInt(x);
            int fy = Mathf.FloorToInt(y);
            float tx = x - fx;
            float ty = y - fy;
            float ux = tx * tx * (3f - 2f * tx);
            float uy = ty * ty * (3f - 2f * ty);

            int x0 = Wrap(fx, px);
            int x1 = (x0 + 1) % px;
            int y0 = Wrap(fy, py);
            int y1 = (y0 + 1) % py;

            float a = Hash2(x0, y0, seed);
            float b = Hash2(x1, y0, seed);
            float c = Hash2(x0, y1, seed);
            float d = Hash2(x1, y1, seed);

            return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
        }

        // The period doubles with the frequency at every octave, which keeps each octave seamless.
        static float PeriodicFbm(float u, float v, int basePx, int basePy, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int px = basePx;
            int py = basePy;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * PeriodicNoise(u * px, v * py, px, py, seed + o * 31);
                norm += amp;
                amp *= 0.5f;
                px *= 2;
                py *= 2;
            }
            return sum / norm;
        }

        // 1 on the ridge between the two nearest cells, falling to 0 inside a cell.
        static float PeriodicVoronoiEdge(float u, float v, int px, int py, int seed)
        {
            float x = u * px;
            float y = v * py;
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);

            float d1 = 10f;
            float d2 = 10f;
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int cx = Wrap(ix + ox, px);
                    int cy = Wrap(iy + oy, py);
                    float dx = ix + ox + Hash2(cx, cy, seed) - x;
                    float dy = iy + oy + Hash2(cx, cy, seed + 17) - y;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist < d1)
                    {
                        d2 = d1;
                        d1 = dist;
                    }
                    else if (dist < d2)
                    {
                        d2 = dist;
                    }
                }
            }
            return Mathf.Clamp01(1f - (d2 - d1) * 2.5f);
        }
    }
}
