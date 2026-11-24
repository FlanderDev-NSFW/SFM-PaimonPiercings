using System;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace PaimonPiercings
{
    /// <summary>
    /// BreastPhysics' API (<c>BreastPhysics.BreastApi</c>), found at runtime: with that mod a taut chain holds the nipple in its
    /// simulation, so the breast gives, swings and rests like one. Without it the chains pull at nothing (the beads are drawn apart).
    /// </summary>
    internal static class BreastLink
    {
        public const string Guid = "FlanderDev.SFM.BreastPhysics";
        private const string Owner = "PaimonPiercings";

        private static Action<string, int, Vector3, float, Vector3> _hold;
        private static Action<string, int> _release;
        private static Func<int, float> _displacement, _stretch;
        private static bool _tried;

        public static bool Present => _hold != null;

        public static void Connect()
        {
            if (_tried) return;
            _tried = true;
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Guid, out var info) || info.Instance == null)
            {
                Plugin.Logger.LogInfo("[SFM-ACCEPT] breasts: BreastPhysics is not installed; taut chains do not pull");
                return;
            }
            try
            {
                Type api = info.Instance.GetType().Assembly.GetType("BreastPhysics.BreastApi", true);
                T Get<T>(string name) where T : Delegate => (T)api.GetMethod(name).CreateDelegate(typeof(T));
                _release = Get<Action<string, int>>("Release");
                _displacement = Get<Func<int, float>>("Displacement");
                _stretch = Get<Func<int, float>>("Stretch");
                _hold = Get<Action<string, int, Vector3, float, Vector3>>("Hold");
                Plugin.Logger.LogInfo("[SFM-ACCEPT] breasts: chains pull through BreastPhysics " + info.Metadata.Version);
            }
            catch (Exception e)
            {
                _hold = null;
                Plugin.Logger.LogWarning("BreastPhysics does not fit this version, taut chains do not pull: " + e.Message);
            }
        }

        public static void Hold(bool left, Vector3 point, float length, Vector3 at) => _hold?.Invoke(Owner, left ? 0 : 1, point, length, at);
        public static void Release(bool left) => _release?.Invoke(Owner, left ? 0 : 1);
        /// <summary>How far the nipple is from its resting place (m).</summary>
        public static float Displacement(bool left) => _hold == null ? 0f : _displacement(left ? 0 : 1);
        /// <summary>How much the breast, and what hangs on its bone, is drawn out (1 = not).</summary>
        public static float Stretch(bool left) => _hold == null ? 1f : _stretch(left ? 0 : 1);
    }
}
