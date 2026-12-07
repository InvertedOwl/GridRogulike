using System;
using UnityEngine;

namespace DevTools
{
    /// <summary>
    /// Which version this is, and whether it's the editor or a build. The version is the project's
    /// (Player Settings > Player > Version). While a player builds, Assets/Editor/BuildStamper.cs writes
    /// the build date into Resources/BuildInfo.json. BuildStamp shows it all on screen.
    /// </summary>
    public static class BuildInfo
    {
        public const string ResourceName = "BuildInfo";

        [Serializable]
        public sealed class Stamp
        {
            public string built = "";
        }

        /// <summary>For example "v1.0 · Editor" or "v1.0 · Built 2026-12-04 16:52".</summary>
        public static string Describe()
        {
            string version = "v" + Application.version;
            if (Application.isEditor)
                return version + " · Editor";

            string built = LoadBuildDate();
            return string.IsNullOrEmpty(built) ? version + " · Built" : $"{version} · Built {built}";
        }

        /// <summary>When this player was built, or null if it wasn't stamped (builds made before stamps).</summary>
        public static string LoadBuildDate()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourceName);
            if (asset == null)
                return null;

            try
            {
                return JsonUtility.FromJson<Stamp>(asset.text)?.built;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
