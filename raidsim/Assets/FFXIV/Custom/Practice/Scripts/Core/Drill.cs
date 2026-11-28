using System;
using System.Collections.Generic;

namespace ffxivsim.Practice
{
    /// <summary>One entry of the practice menu (full run, a phase, or a single mechanic).</summary>
    public sealed class Drill
    {
        public string id, group, name;
        public Action<Sim> build;
        public Drill(string id, string group, string name, Action<Sim> build) { this.id = id; this.group = group; this.name = name; this.build = build; }
    }

    /// <summary>A fight that can be practised in its own scene.</summary>
    public sealed class PracticeFight
    {
        public string id;
        /// <summary>Japanese display name (fight dropdown, panel title).</summary>
        public string name;
        /// <summary>Scene asset path (Assets/...unity).</summary>
        public string scenePath;
        /// <summary>Sets arena, boss, waymarks and start positions on a fresh Sim.</summary>
        public Action<Sim> setup;
        public List<Drill> drills;
        /// <summary>Self-test negative control: a drill a player parked at the centre must fail.</summary>
        public string controlDrill;
    }

    public static class PracticeFights
    {
        public static readonly List<PracticeFight> All = new List<PracticeFight>
        {
            Enuo.EnuoFight.Def,
            Necron.NecronFight.Def,
        };

        public static PracticeFight Find(string id) => All.Find(f => f.id == id);
    }
}
