using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameSkills.Vfx
{
    /// <summary>
    /// Deterministic easing curves and envelopes. Every function is a pure function of its inputs, so an effect
    /// evaluated at the same age gives the same frame under pause, scrub, hitstop and screenshot capture.
    /// </summary>
    public static class VfxEase
    {
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Maps x from [inMin, inMax] to [0, 1], clamped. A zero-width range becomes a step.</summary>
        public static float Remap(float x, float inMin, float inMax)
        {
            if (inMax == inMin) return x >= inMax ? 1f : 0f;
            return Clamp01((x - inMin) / (inMax - inMin));
        }

        public static float Smoothstep(float e0, float e1, float x)
        {
            float t = Remap(x, e0, e1);
            return t * t * (3f - 2f * t);
        }

        public static float InQuad(float t)
        {
            float c = Clamp01(t);
            return c * c;
        }

        public static float OutQuad(float t)
        {
            float c = 1f - Clamp01(t);
            return 1f - c * c;
        }

        public static float InCubic(float t)
        {
            float c = Clamp01(t);
            return c * c * c;
        }

        public static float OutCubic(float t)
        {
            float c = 1f - Clamp01(t);
            return 1f - c * c * c;
        }

        public static float OutExpo(float t)
        {
            float c = Clamp01(t);
            return c >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * c);
        }

        public static float InExpo(float t)
        {
            float c = Clamp01(t);
            return c <= 0f ? 0f : Mathf.Pow(2f, 10f * c - 10f);
        }

        /// <summary>Overshoots past 1 before settling. Use for bursts that snap open.</summary>
        public static float OutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float x = Clamp01(t) - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        /// <summary>Attack, hold, decay envelope in [0, 1] over the window [start, end].</summary>
        public static float PulseEnvelope(float t, float start, float peakStart, float peakEnd, float end)
        {
            if (t <= start || t >= end) return 0f;
            if (t < peakStart) return Smoothstep(start, peakStart, t);
            if (t <= peakEnd) return 1f;
            return 1f - Smoothstep(peakEnd, end, t);
        }

        /// <summary>True on the one step in which time passes <paramref name="at"/> going forwards.</summary>
        public static bool Crossed(float at, float prevTime, float currTime) => prevTime < at && currTime >= at;
    }

    /// <summary>
    /// Seeded random stream for VFX trajectories, lightning and shard layouts. A value type: copy it to fork a
    /// stream, pass it by ref to advance one. Seed it from the game's seed (an int drawn from the game's own
    /// seeded generator), never from UnityEngine.Random or the clock.
    /// </summary>
    public struct VfxRandom
    {
        uint m_State;

        public VfxRandom(int seed)
        {
            m_State = Scramble(unchecked((uint)seed));
        }

        /// <summary>Derives an independent seed, e.g. per effect instance or per 24 fps lightning frame.</summary>
        public static int Combine(int seed, int salt)
        {
            unchecked
            {
                return (int)Scramble((uint)seed * 0x9E3779B9u + (uint)salt);
            }
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float Next01()
        {
            unchecked
            {
                m_State = m_State * 1664525u + 1013904223u;
            }
            return (m_State >> 8) * (1f / 16777216f);
        }

        /// <summary>Uniform float in [-1, 1).</summary>
        public float NextSigned() => Next01() * 2f - 1f;

        public float Range(float min, float max) => min + (max - min) * Next01();

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            int span = maxExclusive - minInclusive;
            int pick = (int)(Next01() * span);
            return minInclusive + (pick >= span ? span - 1 : pick);
        }

        /// <summary>Uniform direction on the unit sphere.</summary>
        public Vector3 NextDirection()
        {
            float z = NextSigned();
            float a = Next01() * (Mathf.PI * 2f);
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(Mathf.Cos(a) * r, z, Mathf.Sin(a) * r);
        }

        // Consecutive seeds (frame counters, instance ids) must not give correlated streams.
        static uint Scramble(uint s)
        {
            unchecked
            {
                s ^= s >> 16;
                s *= 0x7FEB352Du;
                s ^= s >> 15;
                s *= 0x846CA68Bu;
                s ^= s >> 16;
                return s;
            }
        }
    }

    /// <summary>The five beats of a signature effect, in order.</summary>
    public enum VfxBeat
    {
        Anticipation = 0,
        Telegraph = 1,
        Climax = 2,
        Sustain = 3,
        Aftermath = 4,
    }

    /// <summary>What an effect looks like at one age. Returned by <see cref="VfxTimeline.EvaluateAt"/>.</summary>
    public readonly struct VfxSample
    {
        /// <summary>Effect age in seconds, clamped to [0, Duration].</summary>
        public readonly float Time;
        /// <summary>Age over the whole effect, 0 to 1.</summary>
        public readonly float Normalized;
        public readonly VfxBeat Beat;
        /// <summary>Progress inside the current beat, 0 to 1.</summary>
        public readonly float BeatProgress;
        /// <summary>Master intensity: 0 at rest, about 1 during the payload, PeakIntensity on the punch.</summary>
        public readonly float Intensity;
        /// <summary>True from the punch frame onwards.</summary>
        public readonly bool Released;
        /// <summary>True once the age has reached Duration. Park pooled lights and post channels at zero.</summary>
        public readonly bool Finished;

        public VfxSample(float time, float normalized, VfxBeat beat, float beatProgress, float intensity,
            bool released, bool finished)
        {
            Time = time;
            Normalized = normalized;
            Beat = beat;
            BeatProgress = beatProgress;
            Intensity = intensity;
            Released = released;
            Finished = finished;
        }
    }

    /// <summary>
    /// Five-beat choreography: anticipation, telegraph, pre-impact hold and climax, sustained payload, cooling
    /// aftermath. Holds the beat markers and a master intensity curve; lights, bloom, post channels and audio
    /// read the same curve so they stay locked together.
    /// </summary>
    public sealed class VfxTimeline
    {
        const int k_BeatCount = 5;

        // m_Start[i] is the start of beat i; m_Start[5] is the total duration.
        readonly float[] m_Start = new float[k_BeatCount + 1];

        /// <summary>Stillness before the punch, in seconds (50 to 110 ms reads best).</summary>
        public float HoldSeconds = 0.08f;
        /// <summary>How long the punch stays at peak, in seconds (one to three frames).</summary>
        public float PunchSeconds = 0.05f;
        /// <summary>Peak HDR multiplier on the punch (2.5 to 3).</summary>
        public float PeakIntensity = 2.75f;
        /// <summary>Intensity the anticipation builds to and the telegraph holds.</summary>
        public float TelegraphIntensity = 0.55f;

        /// <summary>Beat lengths in seconds.</summary>
        public VfxTimeline(float anticipation, float telegraph, float climax, float sustain, float aftermath)
        {
            m_Start[0] = 0f;
            m_Start[1] = m_Start[0] + Mathf.Max(0f, anticipation);
            m_Start[2] = m_Start[1] + Mathf.Max(0f, telegraph);
            m_Start[3] = m_Start[2] + Mathf.Max(0f, climax);
            m_Start[4] = m_Start[3] + Mathf.Max(0f, sustain);
            m_Start[5] = m_Start[4] + Mathf.Max(0f, aftermath);
        }

        /// <summary>Splits a total duration by beat shares. The shares are normalised, so they need not sum to 1.</summary>
        public static VfxTimeline FromShares(float duration, float anticipation = 0.2f, float telegraph = 0.15f,
            float climax = 0.08f, float sustain = 0.37f, float aftermath = 0.2f)
        {
            float sum = Mathf.Max(1e-4f, anticipation + telegraph + climax + sustain + aftermath);
            float k = Mathf.Max(0f, duration) / sum;
            return new VfxTimeline(anticipation * k, telegraph * k, climax * k, sustain * k, aftermath * k);
        }

        public float Duration => m_Start[k_BeatCount];

        public float StartOf(VfxBeat beat) => m_Start[(int)beat];

        public float EndOf(VfxBeat beat) => m_Start[(int)beat + 1];

        public float DurationOf(VfxBeat beat) => m_Start[(int)beat + 1] - m_Start[(int)beat];

        /// <summary>The moment the hold ends and the effect releases. Fire the impact frame, shockwave and hitstop here.</summary>
        public float PunchTime => m_Start[(int)VfxBeat.Climax] + HoldLength;

        float HoldLength => Mathf.Min(Mathf.Max(0f, HoldSeconds), DurationOf(VfxBeat.Climax) * 0.6f);

        public VfxBeat BeatAt(float time)
        {
            for (int i = k_BeatCount - 1; i > 0; i--)
            {
                if (time >= m_Start[i] && m_Start[i + 1] > m_Start[i]) return (VfxBeat)i;
            }
            return VfxBeat.Anticipation;
        }

        /// <summary>Progress through one beat at the given age, clamped to [0, 1].</summary>
        public float Progress(VfxBeat beat, float time)
        {
            return VfxEase.Remap(time, m_Start[(int)beat], m_Start[(int)beat + 1]);
        }

        /// <summary>True on the one step in which the effect enters the beat.</summary>
        public bool Entered(VfxBeat beat, float prevTime, float currTime)
        {
            return VfxEase.Crossed(m_Start[(int)beat], prevTime, currTime);
        }

        /// <summary>True on the one step in which the effect releases.</summary>
        public bool Punched(float prevTime, float currTime) => VfxEase.Crossed(PunchTime, prevTime, currTime);

        /// <summary>Master intensity at an effect age. Zero before the start and from Duration onwards.</summary>
        public float IntensityAt(float time)
        {
            if (time < 0f || time >= Duration) return 0f;

            VfxBeat beat = BeatAt(time);
            float p = Progress(beat, time);
            switch (beat)
            {
                case VfxBeat.Anticipation:
                    return TelegraphIntensity * VfxEase.InCubic(p);

                case VfxBeat.Telegraph:
                    return TelegraphIntensity * (1f + 0.15f * p);

                case VfxBeat.Climax:
                {
                    float local = time - m_Start[(int)VfxBeat.Climax];
                    float hold = HoldLength;
                    if (local < hold)
                    {
                        // Implosion dip: the stillness that makes the release read as a hit.
                        float dip = VfxEase.OutCubic(local / Mathf.Max(1e-4f, hold));
                        return VfxEase.Lerp(TelegraphIntensity * 1.15f, 0.05f, dip);
                    }

                    float afterHold = local - hold;
                    float punch = Mathf.Max(0f, PunchSeconds);
                    if (afterHold < punch) return PeakIntensity;

                    float settleLength = Mathf.Max(1e-4f, DurationOf(VfxBeat.Climax) - hold - punch);
                    return VfxEase.Lerp(PeakIntensity, 1f, VfxEase.OutCubic((afterHold - punch) / settleLength));
                }

                case VfxBeat.Sustain:
                    return 1f;

                default:
                {
                    // Asymmetric decay: fast at first, long tail, exactly zero at the end.
                    float c = 1f - p;
                    return c * c;
                }
            }
        }

        /// <summary>Everything a layer needs at one effect age. Pure: call it at any age, in any order.</summary>
        public VfxSample EvaluateAt(float time)
        {
            float duration = Duration;
            float clamped = Mathf.Clamp(time, 0f, duration);
            VfxBeat beat = BeatAt(clamped);
            return new VfxSample(
                clamped,
                duration > 0f ? clamped / duration : 1f,
                beat,
                Progress(beat, clamped),
                IntensityAt(time),
                time >= PunchTime,
                time >= duration);
        }
    }

    /// <summary>
    /// Accumulated effect time. The game advances it with its own delta, so pause, hitstop and slow motion scale
    /// it and nothing in the kit reads the engine clock.
    /// </summary>
    public sealed class VfxClock
    {
        /// <summary>Effect age in seconds.</summary>
        public float Time { get; private set; }
        /// <summary>Effect age before the last Advance.</summary>
        public float Previous { get; private set; }
        /// <summary>Frozen while true. Set it from the screenshot pause hook.</summary>
        public bool Paused;
        /// <summary>Multiplier on the incoming delta: below 1 for slow motion, 0 during hitstop.</summary>
        public float TimeScale = 1f;
        /// <summary>True for the step after a Scrub or Restart. Stop one-shot audio and reset trails when set.</summary>
        public bool Jumped { get; private set; }

        public void Advance(float deltaTime)
        {
            Previous = Time;
            Jumped = false;
            if (Paused) return;
            Time += Mathf.Max(0f, deltaTime) * Mathf.Max(0f, TimeScale);
        }

        /// <summary>Jumps to an age without crossing the cues in between.</summary>
        public void Scrub(float time)
        {
            Time = Mathf.Max(0f, time);
            Previous = Time;
            Jumped = true;
        }

        public void Restart() => Scrub(0f);
    }

    /// <summary>A one-shot marker on an effect timeline: an audio cue, a light flash, a post trigger.</summary>
    [Serializable]
    public struct VfxCue
    {
        public string Id;
        /// <summary>Seconds from effect start.</summary>
        public float At;
        public float Volume;
        public float PitchJitter;

        public VfxCue(string id, float at, float volume = 1f, float pitchJitter = 0f)
        {
            Id = id;
            At = at;
            Volume = volume;
            PitchJitter = pitchJitter;
        }
    }

    public static class VfxCues
    {
        /// <summary>
        /// Fills <paramref name="results"/> with the cues crossed between two effect times and returns how many.
        /// Returns none when time stood still, ran backwards or jumped further than <paramref name="maxStep"/>,
        /// so pause, reverse scrub and large jumps never fire or stack cues. Allocates nothing: pass a list the
        /// caller keeps.
        /// </summary>
        public static int CollectCrossed(IReadOnlyList<VfxCue> cues, float prevTime, float currTime,
            List<VfxCue> results, float maxStep = 0.25f)
        {
            results.Clear();
            if (cues == null || currTime <= prevTime || currTime - prevTime > maxStep) return 0;

            for (int i = 0; i < cues.Count; i++)
            {
                VfxCue cue = cues[i];
                if (prevTime < cue.At && currTime >= cue.At) results.Add(cue);
            }
            return results.Count;
        }
    }
}
