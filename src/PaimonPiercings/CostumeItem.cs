using System;
using System.Collections.Generic;
using ExposureUnnoticed2.Master.Cosplay;
using ExposureUnnoticed2.Object3D.Player.Scripts;
using ExposureUnnoticed2.Object3D.Player.Scripts.Costume;
using ExposureUnnoticed2.ObjectUI.InventoryPanel;
using ExposureUnnoticed2.ObjectUI.PcMenuPanel.OnlineShopPanel;
using ExposureUnnoticed2.Scripts.Base;
using ExposureUnnoticed2.Scripts.InGame;
using ExposureUnnoticed2.Scripts.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace PaimonPiercings
{
    /// <summary>
    /// The jewellery as an item of the game's costume menu (Inventory > Costume > General (Upper Body)): a record appended to the
    /// series, always owned; whether it is worn is the mod's config. Nothing of it is written to the save. The same way as
    /// NipplePiercings' items (L3 there; its lessons apply: the record's ShrinkTypes must not be null, ids past the slot's own
    /// objects must never reach CosplayController), and beside them: only this item's own ids are answered.
    /// </summary>
    internal static class CostumeItem
    {
        private const CosplayType Series = CosplayType.GeneralUpperBody;
        private const string NameKey = "m_paimonpiercings", DescriptionKey = "m_paimonpiercings_desc";

        private static RCosplayParts _record;
        private static int _id = -1, _uid = int.MinValue;
        public static string Status = "not added"; // diagnostics

        public static void Apply(Harmony harmony)
        {
            var me = typeof(CostumeItem);
            void Prefix(System.Reflection.MethodBase target, string name) => harmony.Patch(target, prefix: new HarmonyMethod(me, name));
            Prefix(AccessTools.Method(typeof(MCosplay), nameof(MCosplay.GetParts)), nameof(GetPartsPrefix));
            Prefix(AccessTools.Method(typeof(GameStateFacade), nameof(GameStateFacade.IsBringCosplayParts)), nameof(IsBringPrefix));
            Prefix(AccessTools.Method(typeof(GameStateFacade), nameof(GameStateFacade.IsEquipCosplayParts)), nameof(IsEquipPrefix));
            Prefix(AccessTools.Method(typeof(GameStateFacade), nameof(GameStateFacade.SetActiveCosplayParts)), nameof(SetActivePrefix));
            Prefix(AccessTools.Method(typeof(GameStateFacade), nameof(GameStateFacade.GetCosplayPartsOptionData)), nameof(OptionDataPrefix));
            Prefix(AccessTools.Method(typeof(PlayerCosplayManager), nameof(PlayerCosplayManager.SetCosplayActive)), nameof(SetCosplayActivePrefix));
            Prefix(AccessTools.Method(typeof(CosplayController), nameof(CosplayController.SetActiveParts)), nameof(SetActivePartsPrefix));
            Prefix(AccessTools.Method(typeof(CosplayController), nameof(CosplayController.IsActiveParts)), nameof(IsActivePartsPrefix));
            Prefix(AccessTools.Method(typeof(InventoryPanelCosplayView), nameof(InventoryPanelCosplayView.ChangeSeries)), nameof(SyncPrefix));
            Prefix(AccessTools.Method(typeof(InventoryPanelView), nameof(InventoryPanelView.CalcEquipCount)), nameof(SyncPrefix));
            // The game gives a loaded slot (or a new game) enhancement entries only for the records it has at that moment, and the
            // save never holds the item's: if it was appended after the load, it has none. Added when the item is appended (TryAdd),
            // right after each load and before the stage's costume setup (EnsureEntries).
            harmony.Patch(AccessTools.Method(typeof(SaveManager), nameof(SaveManager.Load)), postfix: new HarmonyMethod(me, nameof(EnsurePrefix)));
            harmony.Patch(AccessTools.Method(typeof(PlayerCosplayManager), nameof(PlayerCosplayManager.SetupCostumeFromGameState)),
                          prefix: new HarmonyMethod(me, nameof(EnsurePrefix)), postfix: new HarmonyMethod(me, nameof(SyncPrefix)));
            Plugin.Worn.SettingChanged += (_, _) => Sync();
            harmony.Patch(AccessTools.Method(typeof(SaveManager), nameof(SaveManager.Save)),
                          prefix: new HarmonyMethod(me, nameof(SavePrefix)), postfix: new HarmonyMethod(me, nameof(SavePostfix)));
            harmony.Patch(AccessTools.Method(typeof(Localizer), nameof(Localizer.Trans), new[] { typeof(string) }),
                          postfix: new HarmonyMethod(me, nameof(TransPostfix)));
        }

        /// <summary>Append the item once the game's master data is loaded; true once it is there.</summary>
        public static bool TryAdd()
        {
            if (_id >= 0) return true;
            var series = MCosplay.dict ?? InitializeAtTitle();
            if (series == null || !series.ContainsKey(Series)) return false;
            RCosplay record = series[Series];
            var parts = record.PartsRecords;
            if (parts == null || parts.Length == 0) return false;
            RCosplayParts template = null;
            foreach (var p in parts) if (p != null && p.NameKey == "m_cosplay_general_upper_nip_piasu") template = p;
            var grown = new Il2CppReferenceArray<RCosplayParts>(parts.Length + 1);
            for (int i = 0; i < parts.Length; i++) grown[i] = parts[i];
            var item = ScriptableObject.CreateInstance<RCosplayParts>();
            item.name = "PaimonPiercings";
            item.hideFlags = HideFlags.DontUnloadUnusedAsset;
            item.Id = parts.Length;
            item.ParentCosplayType = Series;
            item.CostumeCategory = template != null ? template.CostumeCategory : ExposureUnnoticed2.Master.Costume.CostumeCategory.Default;
            item.NameKey = NameKey;
            item.DescriptionKey = DescriptionKey;
            item.IsNotSell = true;
            item.Price = 0;
            item.ReleaseRank = 0;
            item.CanChangeColor = false;
            item.IsShowCustomizeButton = false;
            item.ShrinkTypes = new Il2CppStructArray<ShrinkType>(0);
            if (template != null) item.MinBreastSize = template.MinBreastSize;
            grown[parts.Length] = item;
            record.PartsRecords = grown;
            _record = item;
            _uid = item.UniqueId;
            _id = item.Id;
            Status = "id " + _id + " (unique " + _uid + ")";
            Plugin.Logger.LogInfo("[SFM-ACCEPT] costume: item " + Status + (template == null ? "; the game's nipple piercing record was not found" : ""));
            // Also adds the enhancement entries, for a slot loaded already (the title skipped, or initialising the list there failed).
            Sync();
            return true;
        }

        private static bool _initTried;
        private const string CosplayLoaderGuid = "com.TetoraFetora.SFMCosplayLoaderMod";

        /// <summary>
        /// The game's costume list (<c>MCosplay.dict</c>) is lazy: without Cosplay Loader it stayed null at the title and was made only
        /// during the first load, so the item came after it and the load gave it no entries. Initialised once when the title menu is up,
        /// as Cosplay Loader's injection there does, the item is appended before any load and the game makes its entries itself
        /// (NipplePiercings and the FMF session, 2026-11-26). Not with Cosplay Loader installed: it initialises the list itself, and
        /// initialising it first appended the item before its outfits (observed) - its outfits keep their ids in the save, so one in
        /// this series would get another id than its save has.
        /// </summary>
        private static Il2CppSystem.Collections.Generic.Dictionary<CosplayType, RCosplay> InitializeAtTitle()
        {
            if (_initTried || TitleSceneView.Instance == null) return null;
            _initTried = true;
            if (BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(CosplayLoaderGuid)) return null;
            try
            {
                MCosplay.CheckInitialize();
                Plugin.Logger.LogInfo("[SFM-ACCEPT] costume: the game's costume list initialised at the title (" +
                                      (MCosplay.dict == null ? "still empty" : MCosplay.dict.Count + " series") + ")");
            }
            catch (Exception e) { Plugin.Logger.LogWarning("costume: the game's costume list could not be initialised at the title, the item comes after the load: " + e.Message); }
            return MCosplay.dict;
        }

        /// <summary>The worn state (config) into the game's equipped table, which the inventory reads directly.</summary>
        private static void Sync()
        {
            try
            {
                var dict = GameState.GameStateData?.PlayerCosplayPartsDict;
                if (dict == null || _id < 0) return;
                EnsureEntries();
                dict[_uid] = Shown;
            }
            catch (Exception e) { Fail("costume: equipped table", e); }
        }

        private static bool _shopHidden;

        /// <summary>
        /// Whether the jewellery is on her now: worn (config), unless the Online Shop took it off. The shop keeps a copy of the
        /// series' equipped entries (<c>OnlineShopPanelView.playerCosplayPartsDictCache</c>), takes every item of the series off for
        /// its previews (on opening and on each tab) and writes the copy back when it closes. Its take-off reached <see cref="Wear"/>
        /// and set <c>Worn = false</c> in the config, so the jewellery was gone after the shop (and every <c>selftest --game</c>
        /// changed the dev copy's config). While the shop is open, a take-off only hides it (observed 2026-11-26).
        /// </summary>
        public static bool Shown
        {
            get
            {
                if (!_shopHidden) return Plugin.Worn.Value;
                if (ShopOpen) return false;
                _shopHidden = false; // the shop has closed: worn again by the config, also in the equipped table
                Sync();
                return Plugin.Worn.Value;
            }
        }

        private static bool ShopOpen => OnlineShopPanelView.Instance != null;

        private static void SyncPrefix() => Sync();

        /// <summary>
        /// The item has the enhancement entries the game keeps for each record (<c>CosplayPartsReinforceEffectDict</c>: the game's
        /// default, 3 ints; <c>CosplayReinforceLockState</c>: 4 bools). The game makes them on a load (or a new game) only for the records
        /// it has then, and the save never holds them (<see cref="SavePrefix"/>): an item appended after the load had none, and
        /// <c>RCosplayParts.EffectIds</c> threw KeyNotFoundException with the item worn at the stage start - she stayed outside the map
        /// and the game's exposure check threw every frame (without Cosplay Loader; observed 2026-11-26). A safety net beside
        /// <see cref="InitializeAtTitle"/>: run when the item is appended, after every load, before the stage's costume setup and
        /// whenever the item is written into the equipped table (<see cref="Sync"/>). L3 2026-11-26: a save with the item worn loads at
        /// the closet with 0 exceptions (before: outside the map, 170 per 120 frames).
        /// </summary>
        private static void EnsureEntries()
        {
            var data = GameState.GameStateData;
            if (data == null || _id < 0) return;
            int added = 0;
            var effects = data.CosplayPartsReinforceEffectDict;
            if (effects != null && !effects.ContainsKey(_uid))
            {
                var defaults = GameStateFacade.CreateDefaultReinforceEffectCosplayParts();
                effects[_uid] = defaults != null && defaults.ContainsKey(_uid) ? defaults[_uid] : new Il2CppStructArray<int>(3);
                added++;
            }
            var locks = data.CosplayReinforceLockState;
            if (locks != null && !locks.ContainsKey(_uid))
            {
                int length = 4; // the game's entries have 4 (observed); taken from one of them
                foreach (var kv in locks) { if (kv.Value != null) length = kv.Value.Length; break; }
                locks[_uid] = new Il2CppStructArray<bool>(length);
                added++;
            }
            if (added > 0) Plugin.Logger.LogInfo("[SFM-ACCEPT] costume: " + added + " enhancement entries of the item added");
        }

        private static void EnsurePrefix()
        {
            try { EnsureEntries(); }
            catch (Exception e) { Fail("costume: enhancement entries", e); }
        }

        // --- hooks (each fails open: on an exception the game's own code runs) -------------------------------------------------

        private static bool GetPartsPrefix(int uniqueId, ref RCosplayParts __result)
        {
            if (uniqueId != _uid) return true;
            __result = _record;
            return false;
        }

        private static bool IsBringPrefix(int uniqueId, ref bool __result)
        {
            if (uniqueId != _uid) return true;
            __result = true; // always in her wardrobe, never bought, never saved
            return false;
        }

        private static bool IsEquipPrefix(int uniqueId, ref bool __result)
        {
            if (uniqueId != _uid) return true;
            __result = Shown;
            return false;
        }

        private static bool SetActivePrefix(int uniqueId, bool isActive)
        {
            if (uniqueId != _uid) return true;
            Wear(isActive);
            return false;
        }

        private static void Wear(bool on)
        {
            try
            {
                if (ShopOpen)
                {
                    // The shop's previews (Shown): not the player's choice, so the config stays as it is.
                    _shopHidden = !on;
                    Sync();
                    Plugin.Logger.LogInfo("[SFM-ACCEPT] costume: " + (on ? "shown again" : "hidden") + " by the Online Shop (worn stays " + Plugin.Worn.Value + ")");
                    return;
                }
                _shopHidden = false;
                Plugin.Worn.Value = on;
                Sync();
                Plugin.Logger.LogInfo("[SFM-ACCEPT] costume: " + (on ? "equipped" : "taken off"));
            }
            catch (Exception e) { Fail("costume: equip", e); }
        }

        private static bool OptionDataPrefix(int uniqueId, ref CosplayPartsOptionData __result)
        {
            if (uniqueId != _uid) return true;
            __result = new CosplayPartsOptionData(uniqueId);
            return false;
        }

        /// <summary>The equip motion ends here: for this item the game has no body object to switch.</summary>
        private static bool SetCosplayActivePrefix(CosplayType type, int id, bool isActive)
        {
            if (type != Series || _id < 0 || id != _id) return true;
            Wear(isActive);
            return false;
        }

        private static bool Beyond(CosplayController controller, int id)
        {
            if (_id < 0 || id != _id) return false;
            var parts = controller == null ? null : controller.parts;
            return parts == null || id >= parts.Length || parts[id] == null;
        }

        private static bool SetActivePartsPrefix(CosplayController __instance, int id) => !Beyond(__instance, id);

        private static bool IsActivePartsPrefix(CosplayController __instance, int id, ref bool __result)
        {
            if (!Beyond(__instance, id)) return true;
            __result = false;
            return false;
        }

        // --- the save never holds the item: its entries are taken out just before the game writes and put back after ------------

        private static Action _putBack;

        private static void SavePrefix()
        {
            _putBack = null;
            try
            {
                var data = GameState.GameStateData;
                if (data == null || _id < 0) return;
                var effects = data.CosplayPartsReinforceEffectDict;
                if (effects != null && effects.ContainsKey(_uid)) { var v = effects[_uid]; effects.Remove(_uid); _putBack += () => effects[_uid] = v; }
                var locks = data.CosplayReinforceLockState;
                if (locks != null && locks.ContainsKey(_uid)) { var v = locks[_uid]; locks.Remove(_uid); _putBack += () => locks[_uid] = v; }
                var owned = data.PlayerCosplayPartsDict;
                if (owned != null && owned.ContainsKey(_uid)) { var v = owned[_uid]; owned.Remove(_uid); _putBack += () => owned[_uid] = v; }
                var options = data.CosplayPartsOptionDataDict;
                if (options != null && options.ContainsKey(_uid)) { var v = options[_uid]; options.Remove(_uid); _putBack += () => options[_uid] = v; }
                Plugin.Logger.LogInfo("[SFM-ACCEPT] save: " + (_putBack == null ? 0 : _putBack.GetInvocationList().Length) + " entries of the item kept out of the save");
            }
            catch (Exception e) { Fail("keeping the item out of the save", e); }
        }

        private static void SavePostfix()
        {
            try { _putBack?.Invoke(); }
            catch (Exception e) { Fail("restoring the item after saving", e); }
            _putBack = null;
        }

        private static void TransPostfix(string key, ref string __result)
        {
            if (key == NameKey) __result = "Paimon's Nipple Chains";
            else if (key == DescriptionKey) __result = "Gold nipple rings, chained to ruby armlets. Fit for a djinn.";
        }

        private static readonly HashSet<string> _failed = new HashSet<string>();

        private static void Fail(string what, Exception e)
        {
            if (_failed.Add(what)) Plugin.Logger.LogError(what + " failed: " + e);
        }
    }
}
