using System;
using System.Collections.Generic;
using ItemChanger;
using ItemChanger.Locations;
using RandomizerCore.Logic;
using RandomizerMod.RandomizerData;
using RandomizerMod.RC;
using RandomizerMod.Settings;

namespace FrontyardBaseball
{
    /// <summary>
    /// A level-clear item check, as an ItemChanger location. There's nothing to
    /// pick up in the world: the derby gives whatever the Randomizer put here
    /// when the level is cleared (and the bat is put down).
    /// </summary>
    public class BaseballLocation : AutoLocation
    {
        /// <summary>Which level's clear this is (1 to 3).</summary>
        public int Level;

        static readonly Dictionary<int, BaseballLocation> Loaded = new Dictionary<int, BaseballLocation>();

        protected override void OnLoad() => Loaded[Level] = this;

        protected override void OnUnload()
        {
            if (Loaded.TryGetValue(Level, out BaseballLocation loaded) && loaded == this) Loaded.Remove(Level);
        }

        /// <summary>The loaded check for a level, in this save, if it has one.</summary>
        public static BaseballLocation For(int level) =>
            Loaded.TryGetValue(level, out BaseballLocation location) ? location : null;
    }

    /// <summary>
    /// Randomizer 4 connection: the three level clears become item checks in
    /// Dirtmouth, and the three relic rewards join the item pool. Only touched
    /// when RandomizerMod and ItemChanger are both installed (see
    /// FrontyardMod.HookRandomizer), so the mod runs without them.
    /// </summary>
    internal static class RandoRewards
    {
        // Reachable once Dirtmouth is: from King's Pass, or up the well.
        const string Logic = "Town[left1] | Town[bot1]";
        const string Scene = "Town";

        static Func<bool> _enabled;
        static bool _hooked;

        public static void Hook(Func<bool> enabled)
        {
            _enabled = enabled;
            if (_hooked) return;
            _hooked = true;

            for (int level = 1; level <= Rewards.ForLevel.Length; level++)
                Finder.DefineCustomLocation(new BaseballLocation
                {
                    name = Rewards.ForLevel[level - 1].RandoLocation,
                    sceneName = Scene,
                    flingType = FlingType.DirectDeposit,
                    Level = level,
                });

            RCData.RuntimeLogicOverride.Subscribe(50f, DefineLogic);
            RequestBuilder.OnUpdate.Subscribe(-499f, DefineLocations);
            RequestBuilder.OnUpdate.Subscribe(0.5f, AddChecks);

            Rewards.RandomizedState = State;
            Rewards.GiveRandomized = Give;
        }

        static void DefineLogic(GenerationSettings gs, LogicManagerBuilder lmb)
        {
            if (!_enabled()) return;
            foreach (Rewards.Reward reward in Rewards.ForLevel)
                lmb.AddLogicDef(new RawLogicDef(reward.RandoLocation, Logic));
        }

        static void DefineLocations(RequestBuilder rb)
        {
            if (!_enabled()) return;
            foreach (Rewards.Reward reward in Rewards.ForLevel)
            {
                string name = reward.RandoLocation;
                rb.EditLocationRequest(name, info =>
                {
                    info.getLocationDef = () => new LocationDef
                    {
                        Name = name,
                        SceneName = Scene,
                        FlexibleCount = false,
                        AdditionalProgressionPenalty = false,
                    };
                });
            }
        }

        static void AddChecks(RequestBuilder rb)
        {
            if (!_enabled()) return;
            foreach (Rewards.Reward reward in Rewards.ForLevel)
            {
                rb.AddLocationByName(reward.RandoLocation);
                rb.AddItemByName(reward.RandoItem);
            }
        }

        static bool? State(int level)
        {
            BaseballLocation location = BaseballLocation.For(level);
            if (location == null || location.Placement == null) return null;
            return location.Placement.AllObtained();
        }

        static bool Give(int level)
        {
            BaseballLocation location = BaseballLocation.For(level);
            if (location == null || location.Placement == null) return false;
            if (!location.Placement.AllObtained()) location.GiveAll();
            return true;
        }
    }
}
