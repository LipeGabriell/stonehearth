using System;
using Unity.Collections;
using Unity.Entities;

namespace Hearth
{
    /// <summary>
    /// As consultas ao mundo, feitas uma vez e guardadas. Antes, cada função montava e jogava fora a sua a cada
    /// pergunta ("quem são os aldeões?"), de dezenas a centenas por quadro.
    ///
    ///     using var q = Lookup.Of&lt;Villager, VillagerBody&gt;(em);
    ///     using (var q = Lookup.Without&lt;Travelling&gt;.With&lt;Raider&gt;(em)) ...
    ///
    /// O `using` pode ficar: aqui ele não desfaz nada. A consulta vale enquanto o mundo existir; em outro mundo
    /// (carregar um jogo, um teste) é feita de novo. Para uma forma que não está aqui, guarde a consulta no sistema.
    /// </summary>
    public static class Lookup
    {
        public static SharedQuery Of<A>(EntityManager em) =>
            Slot<A, None, None, None, None, None>.Get(em, 1);
        public static SharedQuery Of<A, B>(EntityManager em) =>
            Slot<A, B, None, None, None, None>.Get(em, 2);
        public static SharedQuery Of<A, B, C>(EntityManager em) =>
            Slot<A, B, C, None, None, None>.Get(em, 3);
        public static SharedQuery Of<A, B, C, D>(EntityManager em) =>
            Slot<A, B, C, D, None, None>.Get(em, 4);

        /// <summary>Os que têm isto e não têm <typeparamref name="X"/>.</summary>
        public static class Without<X>
        {
            public static SharedQuery With<A>(EntityManager em) =>
                Slot<A, None, None, None, None, X>.Get(em, 1, true);
            public static SharedQuery With<A, B>(EntityManager em) =>
                Slot<A, B, None, None, None, X>.Get(em, 2, true);
        }

        struct None { }

        static class Slot<A, B, C, D, E, X>
        {
            static ulong s_world = ulong.MaxValue;
            static EntityQuery s_query;

            public static SharedQuery Get(EntityManager em, int count, bool without = false)
            {
                ulong world = em.WorldUnmanaged.SequenceNumber;
                if (world == s_world) return new SharedQuery(s_query);
                var all = new ComponentType[count + (without ? 1 : 0)];
                Type[] types = { typeof(A), typeof(B), typeof(C), typeof(D), typeof(E) };
                for (int i = 0; i < count; i++) all[i] = types[i];
                if (without) all[count] = ComponentType.Exclude(TypeManager.GetTypeIndex(typeof(X)));
                s_query = em.CreateEntityQuery(all);
                s_world = world;
                return new SharedQuery(s_query);
            }
        }
    }

    /// <summary>Uma consulta guardada (<see cref="Lookup"/>): responde como a EntityQuery, e quem a usa não a desfaz.</summary>
    public readonly struct SharedQuery : IDisposable
    {
        readonly EntityQuery _query;
        internal SharedQuery(EntityQuery query) => _query = query;

        public bool IsEmpty => _query.IsEmpty;
        public int CalculateEntityCount() => _query.CalculateEntityCount();
        public Entity GetSingletonEntity() => _query.GetSingletonEntity();
        public T GetSingleton<T>() where T : unmanaged, IComponentData => _query.GetSingleton<T>();
        public void SetSingleton<T>(T value) where T : unmanaged, IComponentData => _query.SetSingleton(value);
        public NativeArray<Entity> ToEntityArray(Allocator allocator) => _query.ToEntityArray(allocator);
        public NativeArray<T> ToComponentDataArray<T>(Allocator allocator) where T : unmanaged, IComponentData => _query.ToComponentDataArray<T>(allocator);
        public static implicit operator EntityQuery(SharedQuery kept) => kept._query;

        /// <summary>De propósito, nada: a consulta é de todos.</summary>
        public void Dispose() { }
    }
}
