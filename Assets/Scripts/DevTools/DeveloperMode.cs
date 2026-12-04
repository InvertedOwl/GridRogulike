using UnityEngine;

namespace DevTools
{
    /// <summary>
    /// Developer mode speeds up playtesting: a run starts with the developer deck and lots of health and
    /// money, and you get lots of steps every turn. Turn it on or off with the devmode console command.
    /// The setting is saved on this computer, and it's always off outside the editor and development builds.
    /// </summary>
    public static class DeveloperMode
    {
        public const int StartingMoney = 1000;
        public const float StartingPlayerHealth = 1000f;
        public const int StepsPerTurn = 1000;

        private const string PrefKey = "DevTools.DeveloperMode";

        public static bool Enabled
        {
            get => Debug.isDebugBuild && PlayerPrefs.GetInt(PrefKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
    }
}
