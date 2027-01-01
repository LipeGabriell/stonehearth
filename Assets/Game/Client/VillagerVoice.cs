using System.Collections.Generic;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Each villager's little voice: not words, a babble of short sung syllables in a voice of
    /// their own (how high, how bright, how quick, how much it wavers), made here from simple waves,
    /// as the creatures of a cartoon game chirp. Eight syllables a voice are made the first time it
    /// speaks and kept; a line is a run of them, a few a second, from where the villager stands.
    /// </summary>
    public static class VillagerVoice
    {
        const int Rate = 22050;
        const int Syllables = 8;
        /// <summary>Voices kept made (the oldest goes past this).</summary>
        const int Kept = 64;

        /// <summary>A voice's character, from its seed: everyone sounds like themself.</summary>
        public struct Voice
        {
            public float Pitch;      // Hz of the middle note
            public float Bright;     // 0 soft (round wave) .. 1 bright (thin pulse)
            public float Syllable;   // seconds a syllable lasts
            public float Waver;      // vibrato depth
            public float Breath;     // share of syllables with a little consonant at the start
        }

        public static Voice Of(uint seed, bool child = false)
        {
            uint h = Hash(seed);
            var v = new Voice
            {
                Pitch = 210f + (h % 230u),
                Bright = ((h >> 8) % 100u) / 100f,
                Syllable = 0.075f + ((h >> 16) % 40u) / 1000f,
                Waver = 0.01f + ((h >> 22) % 30u) / 1000f,
                Breath = 0.2f + ((h >> 27) % 6u) / 10f,
            };
            if (child) { v.Pitch *= 1.35f; v.Syllable *= 0.85f; }
            return v;
        }

        static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x;
        }

        static readonly Dictionary<uint, AudioClip[]> s_clips = new Dictionary<uint, AudioClip[]>();
        static readonly Queue<uint> s_order = new Queue<uint>();

        /// <summary>The voice's syllables (made once).</summary>
        public static AudioClip[] SyllablesOf(uint seed, bool child = false)
        {
            uint key = seed * 2u + (child ? 1u : 0u);
            if (s_clips.TryGetValue(key, out AudioClip[] clips)) return clips;
            Voice voice = Of(seed, child);
            clips = new AudioClip[Syllables];
            for (int i = 0; i < Syllables; i++)
            {
                float[] data = Syllable(voice, Hash(seed + (uint)i * 7919u), i);
                clips[i] = AudioClip.Create("voice", data.Length, 1, Rate, false);
                clips[i].SetData(data, 0);
            }
            s_clips[key] = clips;
            s_order.Enqueue(key);
            if (s_order.Count > Kept)
            {
                uint old = s_order.Dequeue();
                if (s_clips.TryGetValue(old, out AudioClip[] gone)) foreach (AudioClip c in gone) Object.Destroy(c);
                s_clips.Remove(old);
            }
            return clips;
        }

        /// <summary>One sung syllable: a note of the voice's scale sliding a little, its wave between
        /// round and thin, a quick start and a soft end, sometimes a breath of a consonant first.</summary>
        public static float[] Syllable(in Voice voice, uint h, int index)
        {
            float[] scale = { 1f, 1.125f, 1.25f, 1.5f, 1.667f, 0.889f, 0.75f, 1.333f };
            float note = voice.Pitch * scale[index % scale.Length];
            float slide = ((h % 200u) / 1000f - 0.1f);             // -10% .. +10% over the syllable
            int n = (int)(voice.Syllable * Rate);
            var data = new float[n];
            bool consonant = (h >> 9) % 100u < voice.Breath * 100f;
            int burst = consonant ? Rate / 90 : 0;
            float phase = 0f, low = 0f;
            uint noise = h | 1u;
            float cut = 0.12f + 0.35f * voice.Bright;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float f = note * (1f + slide * t) * (1f + voice.Waver * Mathf.Sin(i * 6.2832f * 6f / Rate));
                phase += f / Rate;
                phase -= Mathf.Floor(phase);
                // Between a soft triangle and a thin pulse.
                float tri = 1f - 4f * Mathf.Abs(phase - 0.5f);
                float pulse = phase < 0.25f + 0.25f * (1f - voice.Bright) ? 1f : -1f;
                float wave = Mathf.Lerp(tri, pulse, voice.Bright * 0.7f);
                low += (wave - low) * cut;
                float env = Mathf.Min(1f, i / (Rate * 0.006f)) * Mathf.Min(1f, (n - i) / (Rate * 0.03f));
                float sample = low * env;
                if (i < burst)
                {
                    noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
                    sample = sample * (i / (float)burst) + ((noise & 0xFFFF) / 32768f - 1f) * 0.35f * (1f - i / (float)burst);
                }
                data[i] = sample * 0.6f;
            }
            return data;
        }

        struct Pending { public float At; public AudioSource Source; public AudioClip Clip; public float Volume; }
        static readonly List<Pending> s_pending = new List<Pending>();
        static readonly List<AudioSource> s_sources = new List<AudioSource>();
        static int s_next;
        static GameObject s_host;

        /// <summary>Say a line: syllables of this voice, one after another, from here.</summary>
        public static void Say(uint seed, bool child, Vector3 at, int syllables, float volume = 0.45f)
        {
            if (syllables <= 0) return;
            AudioClip[] clips = SyllablesOf(seed, child);
            AudioSource source = Source();
            source.transform.position = at;
            Voice voice = Of(seed, child);
            float t = Time.unscaledTime;
            uint h = Hash(seed ^ (uint)(t * 1000f));
            for (int i = 0; i < syllables; i++)
            {
                h = Hash(h + 1u);
                s_pending.Add(new Pending { At = t + i * voice.Syllable * 1.05f, Source = source, Clip = clips[h % (uint)clips.Length], Volume = volume });
            }
        }

        /// <summary>Plays what is due (called every frame by the balloons).</summary>
        public static void Update()
        {
            float now = Time.unscaledTime;
            for (int i = s_pending.Count - 1; i >= 0; i--)
            {
                Pending p = s_pending[i];
                if (p.At > now) continue;
                if (p.Source != null) p.Source.PlayOneShot(p.Clip, p.Volume * Sounds.Volume * GameSettings.AmbienceVolume);
                s_pending.RemoveAt(i);
            }
        }

        static AudioSource Source()
        {
            if (s_host == null)
            {
                s_host = new GameObject("Villager voices");
                Object.DontDestroyOnLoad(s_host);
                s_sources.Clear();
                s_pending.Clear();
            }
            if (s_sources.Count < 8)
            {
                var go = new GameObject("voice");
                go.transform.SetParent(s_host.transform);
                AudioSource s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 6f;
                s.maxDistance = 55f;
                s.dopplerLevel = 0f;
                s_sources.Add(s);
                return s;
            }
            s_next = (s_next + 1) % s_sources.Count;
            return s_sources[s_next];
        }
    }
}
