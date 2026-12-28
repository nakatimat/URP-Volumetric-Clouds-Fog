using System.Collections.Generic;
using UnityEngine;

namespace Fog
{
    /// <summary>One ball that moved since the fog last looked.</summary>
    public struct FogStir
    {
        public Vector3 from;
        public Vector3 to;
        public float radius;
        public float push;
    }

    /// <summary>Anything that stirs the interactive fog: it hands over its balls every time the fog asks.</summary>
    public interface IFogStirrer
    {
        void AddStirs(List<FogStir> stirs);
    }

    /// <summary>The stirrers that are switched on.</summary>
    public static class FogStirrers
    {
        private static readonly List<IFogStirrer> s_active = new List<IFogStirrer>();

        public static void Add(IFogStirrer stirrer) => s_active.Add(stirrer);
        public static void Remove(IFogStirrer stirrer) => s_active.Remove(stirrer);

        public static void Collect(List<FogStir> stirs)
        {
            stirs.Clear();
            for (int i = 0; i < s_active.Count; i++) { s_active[i].AddStirs(stirs); }
        }
    }
}
