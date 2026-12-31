using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    internal static class Teleporters
    {
        private const int UtilityBit = 30;
        private static bool beamingUp;          // inside the beam-up coroutine
        private static int inversePlayer = -1;  // player currently sent out by the inverse teleporter
        private static int forcedMask = -1;     // keep-mask decided by the teleported player

        // ---------- cooldowns ----------
        [HarmonyPatch(typeof(ShipTeleporter), "Awake"), HarmonyPrefix]
        private static void Spawned(ShipTeleporter __instance) { SetCooldown(__instance); }

        private static void SetCooldown(ShipTeleporter t)
        {
            if (!Net.Active) return;
            t.cooldownAmount = t.isInverseTeleporter ? Cfg.InverseCooldown.Value : Cfg.TeleCooldown.Value;
            t.cooldownTime = Mathf.Min(t.cooldownTime, t.cooldownAmount);
        }

        internal static void Apply()
        {
            if (!Plugin.Teleporter) return;
            foreach (ShipTeleporter t in UnityEngine.Object.FindObjectsOfType<ShipTeleporter>()) SetCooldown(t);
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand"), HarmonyPostfix]
        private static void NewDay()
        {
            if (!Net.Active || !Cfg.TeleReset.Value) return;
            foreach (ShipTeleporter t in UnityEngine.Object.FindObjectsOfType<ShipTeleporter>()) t.cooldownTime = 0f;
        }

        // ---------- which items stay ----------
        private static bool Keeps(GrabbableObject item, bool inverse)
        {
            if (item == null) return false;
            if ((inverse ? Cfg.InverseItems : Cfg.TeleItems).Value == ItemBehaviour.Keep)
                return !Cfg.Matches(item, (inverse ? Cfg.InverseDrop : Cfg.TeleDrop).Value);
            return Cfg.Matches(item, (inverse ? Cfg.InverseKeep : Cfg.TeleKeep).Value);
        }

        private static int Mask(PlayerControllerB p, bool inverse)
        {
            int mask = 0;
            for (int i = 0; i < p.ItemSlots.Length && i < UtilityBit; i++)
                if (Keeps(p.ItemSlots[i], inverse)) mask |= 1 << i;
            if (Keeps(p.ItemOnlySlot, inverse)) mask |= 1 << UtilityBit;
            return mask;
        }

        // ---------- context ----------
        internal static bool PatchCoroutine(Harmony h)
        {
            try
            {
                MethodInfo m = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ShipTeleporter), "beamUpPlayer"));
                h.Patch(m, prefix: new HarmonyMethod(typeof(Teleporters), "BeamStep"),
                    finalizer: new HarmonyMethod(typeof(Teleporters), "BeamStepEnd"), ilmanipulator: null);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Teleporter item keeping could not be patched: " + e);
                return true; // cooldowns still work
            }
        }

        private static void BeamStep() { beamingUp = true; }
        private static void BeamStepEnd() { beamingUp = false; }

        [HarmonyPatch(typeof(ShipTeleporter), "TeleportPlayerOutWithInverseTeleporter"), HarmonyPrefix]
        private static void InverseStart(int __0) { inversePlayer = __0; }

        [HarmonyPatch(typeof(ShipTeleporter), "TeleportPlayerOutWithInverseTeleporter"), HarmonyFinalizer]
        private static void InverseEnd() { inversePlayer = -1; }

        // Beam-up: only the teleported player calls this. The decision is sent along,
        // so nobody has to guess what was kept.
        [HarmonyPatch(typeof(PlayerControllerB), "DropAllHeldItemsAndSync"), HarmonyPrefix]
        private static bool BeamDrop(PlayerControllerB __instance, Vector3 __0, Vector3 __1, Vector3 __2, Vector3 __3, Vector3 __4)
        {
            PlayerControllerB p = __instance;
            if (!beamingUp || !Net.Active || p.isPlayerDead) return true;
            int mask = Mask(p, false);
            if (mask == 0) return true;
            bool inShip = p.isInHangarShipRoom, inElevator = p.isInElevator;
            Drop(p, mask, false, false, default(Vector3), default(Vector3), default(Vector3), default(Vector3), default(Vector3));
            Net.Share("T" + ((int)p.playerClientId).ToString(CultureInfo.InvariantCulture) + "|" + mask.ToString(CultureInfo.InvariantCulture)
                + "|" + (inShip ? "1" : "0") + "|" + (inElevator ? "1" : "0") + "|" + Net.Str(__0) + "|" + Net.Str(__1)
                + "|" + Net.Str(__2) + "|" + Net.Str(__3) + "|" + Net.Str(__4));
            return false;
        }

        internal static bool ReceiveDrop(string[] a, ulong sender, bool verify)
        {
            int id = int.Parse(a[0], CultureInfo.InvariantCulture), mask = int.Parse(a[1], CultureInfo.InvariantCulture);
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            if (id < 0 || id >= all.Length || mask <= 0 || (verify && all[id].OwnerClientId != sender)) return false;
            if (all[id].isPlayerDead) return true;
            Drop(all[id], mask, a[2] == "1", a[3] == "1", Net.Vec(a, 4), Net.Vec(a, 7), Net.Vec(a, 10), Net.Vec(a, 13), Net.Vec(a, 16));
            return true;
        }

        private static void Drop(PlayerControllerB p, int mask, bool inShip, bool inElevator, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e)
        {
            forcedMask = mask;
            try { p.DropAllHeldItems(true, false, inShip, inElevator, a, b, c, d, e); }
            finally { forcedMask = -1; }
        }

        // ---------- partial drop ----------
        private class Kept
        {
            public GrabbableObject[] Slots;
            public GrabbableObject Utility;
            public bool Inverse;
        }

        // Hides kept items from vanilla while it drops everything else...
        [HarmonyPatch(typeof(PlayerControllerB), "DropAllHeldItems"), HarmonyPrefix]
        private static void HideKept(PlayerControllerB __instance, bool __1, out Kept __state)
        {
            PlayerControllerB p = __instance;
            __state = null;
            if (__1 || !Net.Active || p.isPlayerDead) return;
            bool inverse = forcedMask < 0;
            if (inverse && inversePlayer != (int)p.playerClientId) return;
            int mask = inverse ? Mask(p, true) : forcedMask;
            if (mask == 0) return;

            Kept k = new Kept();
            k.Inverse = inverse;
            k.Slots = new GrabbableObject[p.ItemSlots.Length];
            for (int i = 0; i < k.Slots.Length && i < UtilityBit; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                k.Slots[i] = p.ItemSlots[i];
                p.ItemSlots[i] = null;
            }
            if ((mask & (1 << UtilityBit)) != 0)
            {
                k.Utility = p.ItemOnlySlot;
                p.ItemOnlySlot = null;
            }
            __state = k;
        }

        // ...and puts them back afterwards, because vanilla resets hands, weight and HUD.
        [HarmonyPatch(typeof(PlayerControllerB), "DropAllHeldItems"), HarmonyPostfix]
        private static void RestoreKept(PlayerControllerB __instance, Kept __state)
        {
            if (__state == null) return;
            PlayerControllerB p = __instance;
            float weight = 1f;
            for (int i = 0; i < __state.Slots.Length; i++)
            {
                GrabbableObject item = __state.Slots[i];
                if (item == null) continue;
                p.ItemSlots[i] = item;
                weight += Restore(p, item, __state.Inverse);
                if (p.IsOwner) HUDManager.Instance.itemSlotIcons[i].enabled = true;
            }
            if (__state.Utility != null)
            {
                p.ItemOnlySlot = __state.Utility;
                weight += Restore(p, __state.Utility, __state.Inverse);
                if (p.IsOwner) HUDManager.Instance.itemOnlySlotIcon.enabled = true;
            }
            p.carryWeight = Mathf.Clamp(weight, 1f, 10f);

            int cur = p.currentItemSlot;
            GrabbableObject held = cur == ReservedSlots.UtilitySlot ? p.ItemOnlySlot : p.ItemSlots[cur];
            if (held != null) p.SwitchToItemSlot(cur, null); // take it back into the hand
            StartOfRound.Instance.SendChangedWeightEvent();
        }

        private static float Restore(PlayerControllerB p, GrabbableObject item, bool inverse)
        {
            item.isInFactory = inverse;
            p.SetItemInElevator(!inverse, !inverse, item);
            return item.itemProperties.weight - 1f;
        }
    }
}
