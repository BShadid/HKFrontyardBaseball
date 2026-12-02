using System;

namespace FrontyardBaseball
{
    /// <summary>
    /// What clearing each level earns, once per save file. Nothing fancy: a
    /// relic apiece, for Lemm. In a Randomizer save with the checks on, each
    /// clear is an item check instead (RandoRewards.cs), and these three
    /// relics join the item pool.
    /// </summary>
    internal static class Rewards
    {
        public sealed class Reward
        {
            public string Item;              // as the player sees it
            public string PlayerDataCount;   // the relic count to add to
            public string PlayerDataFound;   // what makes it show in the inventory
            public string RandoItem;         // the Randomizer's name for it
            public string RandoLocation;     // the item check's name
        }

        /// <summary>Level 1's reward first.</summary>
        public static readonly Reward[] ForLevel =
        {
            new Reward
            {
                Item = "Wanderer's Journal", PlayerDataCount = "trinket1", PlayerDataFound = "foundTrinket1",
                RandoItem = "Wanderer's_Journal", RandoLocation = "Frontyard_Baseball-Greenpath",
            },
            new Reward
            {
                Item = "King's Idol", PlayerDataCount = "trinket3", PlayerDataFound = "foundTrinket3",
                RandoItem = "King's_Idol", RandoLocation = "Frontyard_Baseball-Godhome",
            },
            new Reward
            {
                Item = "Arcane Egg", PlayerDataCount = "trinket4", PlayerDataFound = "foundTrinket4",
                RandoItem = "Arcane_Egg", RandoLocation = "Frontyard_Baseball-Path_of_Pain",
            },
        };

        /// <summary>
        /// Set when the Randomizer and ItemChanger are installed. For a level:
        /// null if this save has no item check for it (not a Randomizer save,
        /// or the checks were off), otherwise whether it's been obtained.
        /// </summary>
        public static Func<int, bool?> RandomizedState;

        /// <summary>Set alongside RandomizedState: gives a level's item check
        /// (if not obtained yet), or returns false if this save has none.</summary>
        public static Func<int, bool> GiveRandomized;
    }

    /// <summary>Saved with each save file: how far it's got in the derby, and
    /// which level rewards it's had.</summary>
    public class FrontyardSaveData
    {
        /// <summary>How many of the three levels this save has cleared (0 to 3);
        /// the next one up is open.</summary>
        public int LevelsCleared;

        public bool GreenpathRewardGiven;
        public bool GodhomeRewardGiven;
        public bool PathOfPainRewardGiven;
    }
}
