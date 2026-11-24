using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace PaimonPiercings
{
    /// <summary>
    /// The nipple jewellery of Paimon (the djinn of Magi): a gold ring through each nipple and a gold chain from it to a gold
    /// armlet with a ruby. Only a visual: nothing is held, blocked or saved
    /// (a taut chain draws her breast, as it is drawn). The models are made in code (Logic/Jewels.cs).
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BasePlugin
    {
        public const string PluginGuid = "FlanderDev.SFM.PaimonPiercings";
        public const string PluginName = "PaimonPiercings";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Logger;
        // public: tunable live with the bridge (game set)
        public static ConfigEntry<bool> Worn;
        public static ConfigEntry<KeyCode> ToggleKey;
        public static ConfigEntry<string> Gold, Ruby;
        public static ConfigEntry<float> Shine, Outline, ArmletSize, ArmletPosition, CrestAngle, RingSize, DepthCm, ChainLength, Damping, Gravity, MaxStretchCm, MaxAngle, Elongation, MaxElongation;
        public static ConfigEntry<int> DebugDisable;

        public override void Load()
        {
            Logger = Log;
            Worn = Config.Bind("General", "Worn", false,
                "She wears the jewellery (applies live). In game: Inventory > Costume > General (Upper Body) > Paimon's Nipple Chains, or the toggle key.");
            ToggleKey = Config.Bind("General", "ToggleKey", KeyCode.F7, "Key that puts the jewellery on and takes it off (None = no key).");
            Gold = Config.Bind("Look", "Gold", "F0B93A", "Colour of the metal (RRGGBB; applies live).");
            Ruby = Config.Bind("Look", "Ruby", "E0306E", "Colour of the armlets' stones (RRGGBB; applies live).");
            Shine = Config.Bind("Look", "Shine", 1.5f, new ConfigDescription("Brightness of the metal (applies live).", new AcceptableValueRange<float>(0.5f, 3f)));
            Outline = Config.Bind("Look", "Outline", 0.4f, new ConfigDescription("Width of the dark outline (0 = none; applies live).", new AcceptableValueRange<float>(0f, 2f)));
            ArmletSize = Config.Bind("Look", "ArmletSize", 1f, new ConfigDescription(
                "Height of the armlets and size of their details (1 = as drawn, for the thickness of her arm; applies live).", new AcceptableValueRange<float>(0.5f, 1.5f)));
            ArmletPosition = Config.Bind("Look", "ArmletPosition", 0.61f, new ConfigDescription(
                "Where the armlets' middles sit on her upper arms (0 = shoulder, 1 = elbow; applies live).", new AcceptableValueRange<float>(0.3f, 0.8f)));
            CrestAngle = Config.Bind("Look", "CrestAngle", 0f, new ConfigDescription(
                "Where the armlets' crests with the stones face (degrees; 0 = outwards, 90 = forwards; applies live).", new AcceptableValueRange<float>(-90f, 180f)));
            RingSize = Config.Bind("Look", "RingSize", 1f, new ConfigDescription(
                "Size of the nipple rings (follows her nipple size setting; applies live).", new AcceptableValueRange<float>(0.3f, 3f)));
            DepthCm = Config.Bind("Look", "DepthCm", 0.22f, new ConfigDescription(
                "How far behind the nipple's tip the rings go through it (cm, scales with the nipple; applies live).", new AcceptableValueRange<float>(0f, 2f)));
            ChainLength = Config.Bind("Chains", "Length", 0.59f, new ConfigDescription(
                "Length of the chains as a share of the longest way they could need (nipple to collar bone to shoulder to armlet; applies live). It does not " +
                "change with her pose: raised arms pull on her breasts.", new AcceptableValueRange<float>(0.35f, 1.2f)));
            Damping = Config.Bind("Chains", "Damping", 1.5f, new ConfigDescription(
                "How quickly a swing dies down (share of the speed lost per second; applies live).", new AcceptableValueRange<float>(0f, 20f)));
            Gravity = Config.Bind("Chains", "Gravity", 1f, new ConfigDescription("Gravity on the chains relative to the real one (applies live).", new AcceptableValueRange<float>(0f, 3f)));
            MaxStretchCm = Config.Bind("Breasts", "MaxStretchCm", 15f, new ConfigDescription(
                "How far a taut chain draws a nipple out at most (cm at height 1, scaled with her height; 0 = breasts are not pulled; applies live). " +
                "Beyond that the beads are drawn apart.", new AcceptableValueRange<float>(0f, 25f)));
            MaxAngle = Config.Bind("Breasts", "MaxAngle", 80f, new ConfigDescription("How far a breast turns towards its chain at most (degrees).", new AcceptableValueRange<float>(0f, 80f)));
            Elongation = Config.Bind("Breasts", "Elongation", 1.5f, new ConfigDescription(
                "How much a taut chain that pulls outwards lengthens the breast (1 = as far as it pulls, 0 = the breast is only turned).",
                new AcceptableValueRange<float>(0f, 4f)));
            MaxElongation = Config.Bind("Breasts", "MaxElongation", 0.5f, new ConfigDescription(
                "How far a breast is stretched at most (0.5 = to 1.5 times its length).", new AcceptableValueRange<float>(0f, 1.5f)));
            DebugDisable = Config.Bind("Debug", "Disable", 0, "Bit mask for tests (live): 1 = no collisions, 2 = round armlets, 4 = no chains, 8 = ignore clothes, 16 = breasts not pulled.");

            Models.Start();
            try { CostumeItem.Apply(new Harmony(PluginGuid)); }
            catch (Exception e) { Logger.LogError("costume menu hooks failed, the jewellery is put on with the key or the config only: " + e); }
            ClassInjector.RegisterTypeInIl2Cpp<JewelController>();
            AddComponent<JewelController>();
            Logger.LogInfo("[SFM-ACCEPT] load: " + PluginName + " " + PluginVersion + " ready (" + (Worn.Value ? "worn" : "off") + ", key " + ToggleKey.Value + ")");
        }
    }
}
