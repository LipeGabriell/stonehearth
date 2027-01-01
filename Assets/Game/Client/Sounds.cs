using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>Short sounds from Resources/Sounds (Kenney CC0 packs), played quietly: the village should sound calm.</summary>
    public static class Sounds
    {
        public static float Volume = 0.6f;
        public static float EffectsVolume = 1f;
        public static float InterfaceVolume = 1f;
        static AudioSource s_ui;
        static readonly Dictionary<string, AudioClip> s_clips = new Dictionary<string, AudioClip>();

        static AudioClip Clip(string name)
        {
            if (!s_clips.TryGetValue(name, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("Sounds/" + name);
                s_clips[name] = clip;
            }
            return clip;
        }

        /// <summary>A two-dimensional interface sound.</summary>
        public static void Ui(string name, float volume = 0.5f)
        {
            AudioClip clip = Clip(name);
            if (clip == null) return;
            if (s_ui == null)
            {
                var go = new GameObject("Interface sounds");
                Object.DontDestroyOnLoad(go);
                s_ui = go.AddComponent<AudioSource>();
                s_ui.spatialBlend = 0f;
                s_ui.playOnAwake = false;
            }
            s_ui.PlayOneShot(clip, volume * Volume * InterfaceVolume);
        }

        /// <summary>A sound in the world: one of name_0..name_2 at random, quieter with distance.</summary>
        public static void At(string name, Vector3 position, float volume = 0.35f)
        {
            AudioClip clip = Clip(name + "_" + UnityEngine.Random.Range(0, 3));
            if (clip == null) return;
            AudioSource.PlayClipAtPoint(clip, position, volume * Volume * EffectsVolume);
        }
    }

    /// <summary>
    /// The sounds of a working village: axes on wood, picks on stone, planks being laid, pots in
    /// the kitchen, hoes in the field; plus gentle chimes for news in the diary.
    /// </summary>
    public class VillageSounds : MonoBehaviour
    {
        public Camera Camera;
        readonly Dictionary<Entity, float> _next = new Dictionary<Entity, float>();
        /// <summary>Quantas linhas o diário já tinha recebido na última olhada (ColonyLog.Posted; -1: ainda não se sabe).</summary>
        int _lastPosted = -1;

        static string SoundFor(EntityManager em, in VillagerTask task)
        {
            switch (task.Kind)
            {
                case TaskKind.Chop: return "chop";
                case TaskKind.Mine: return "mine";
                case TaskKind.Build:
                case TaskKind.Scaffold:
                case TaskKind.TakeDown:
                case TaskKind.BuildFire:
                case TaskKind.BuildObject: return "build";
                case TaskKind.Till:
                case TaskKind.Plant:
                case TaskKind.Harvest:
                case TaskKind.Forage: return "farm";
                case TaskKind.Craft:
                    if (em.Exists(task.Entity) && em.HasComponent<MechanicalPart>(task.Entity))
                    {
                        PartKind station = em.GetComponentData<MechanicalPart>(task.Entity).Kind;
                        if (station == PartKind.Oven || station == PartKind.Millstone) return "cook";
                    }
                    return "craft";
                default: return null;
            }
        }

        void Update()
        {
            if (!GameBootstrap.Playing || Camera == null) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            EntityManager em = world.EntityManager;
            float scale = em.GetComponentData<Hearth.Voxels.Construction.ColonyClock>(Hearth.Voxels.Construction.Colony.Ensure(em)).TimeScale;
            if (scale <= 0f) return;

            using (var q = em.CreateEntityQuery(typeof(VillagerBody), typeof(VillagerTask)))
            using (var entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity v in entities)
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    if (!body.Working) continue;
                    string sound = SoundFor(em, em.GetComponentData<VillagerTask>(v));
                    if (sound == null) continue;
                    Vector3 at = (Vector3)(float3)body.Position + Vector3.up;
                    if (Vector3.Distance(at, Camera.transform.position) > 70f) continue;
                    _next.TryGetValue(v, out float next);
                    if (Time.time < next) continue;
                    _next[v] = Time.time + UnityEngine.Random.Range(0.55f, 0.8f); // tempo de jogo: já vem na velocidade
                    Sounds.At(sound, at);
                }
            }

            // News in the diary.
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Hearth.Voxels.Construction.Colony.Ensure(em));
            if (log.Length == 0) return;
            if (_lastPosted < 0) { _lastPosted = ColonyLog.Posted; return; }
            if (ColonyLog.Posted == _lastPosted) return;
            _lastPosted = ColonyLog.Posted;
            (string clip, float volume) = NewsSound(log[log.Length - 1].Cue);
            Sounds.Ui(clip, volume);
        }

        /// <summary>O som de uma notícia, pelo sinal que veio com ela (o texto é só para ler).</summary>
        public static (string Clip, float Volume) NewsSound(MessageCue cue) => cue switch
        {
            MessageCue.GoalMet => ("goal", 0.45f),
            MessageCue.Trader => ("coins", 0.5f),
            MessageCue.Refused => ("error", 0.4f),
            _ => ("message", 0.3f),
        };
    }
}
