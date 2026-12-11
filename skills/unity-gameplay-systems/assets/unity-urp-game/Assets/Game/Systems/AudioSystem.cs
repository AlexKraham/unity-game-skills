using System;
using UnityEngine;

namespace Game.Systems
{
    /// <summary>
    /// Placeholder audio made in code: one rising chirp, pitched per pickup.
    /// Replace the clip with generated or authored sound and route it through an
    /// AudioMixer once the game has real audio.
    /// </summary>
    public sealed class AudioSystem : IDisposable
    {
        readonly AudioSource m_Source;
        readonly AudioClip m_PickupClip;

        public AudioSystem(Transform parent)
        {
            var go = new GameObject("Audio", typeof(AudioSource));
            go.transform.SetParent(parent, false);
            m_Source = go.GetComponent<AudioSource>();
            m_Source.playOnAwake = false;
            m_Source.spatialBlend = 0f;
            m_PickupClip = BakeChirp();
        }

        public void Pickup(int index)
        {
            m_Source.pitch = 1f + index * 0.06f;
            m_Source.PlayOneShot(m_PickupClip, 0.6f);
        }

        // A triangle wave sweeping 320 Hz to 680 Hz with a fast attack and a short tail.
        static AudioClip BakeChirp()
        {
            const int sampleRate = 44100;
            const float duration = 0.2f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            var samples = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float frequency = 320f * Mathf.Pow(680f / 320f, Mathf.Clamp01(t / 0.12f));
                phase += frequency / sampleRate;
                float wave = 4f * Mathf.Abs(phase - Mathf.Floor(phase + 0.5f)) - 1f;
                float envelope = t < 0.02f ? t / 0.02f : Mathf.Clamp01(1f - (t - 0.02f) / 0.16f);
                samples[i] = wave * envelope * envelope * 0.35f;
            }
            AudioClip clip = AudioClip.Create("PickupChirp", count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(m_PickupClip);
        }
    }
}
