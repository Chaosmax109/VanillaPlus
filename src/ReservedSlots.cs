using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VanillaPlus
{
    /// <summary>
    /// Appends fixed extra entries to PlayerControllerB.ItemSlots. The count never changes,
    /// so slot numbers are identical for everyone; disabled slots are simply never filled.
    /// </summary>
    internal static class ReservedSlots
    {
        internal static readonly string[] Names = { "Flashlight", "Walkie", "Spray paint", "Weapon", "Ammo", "Key" };
        internal const int UtilitySlot = 50;
        internal static int Base = 4;

        internal static int Count { get { return Names.Length; } }
        internal static bool Enabled(int i) { return Plugin.Slots && Net.Active && Cfg.SlotEnabled[i].Value; }
        internal static bool IsReserved(int slot) { return slot >= Base && slot < Base + Count; }

        internal static GrabbableObject Get(PlayerControllerB p, int i)
        {
            int s = Base + i;
            return s < p.ItemSlots.Length ? p.ItemSlots[s] : null;
        }

        private static bool Fits(GrabbableObject item, int slot)
        {
            if (item.itemProperties == null || item.itemProperties.twoHanded) return false;
            if (Cfg.Matches(item, Cfg.SlotExtra[slot].Value)) return true;
            switch (slot)
            {
                case 0: return item is FlashlightItem && Cfg.Norm(item.itemProperties.itemName) != "laserpointer";
                case 1: return item is WalkieTalkie;
                case 2: return item is SprayPaintItem;
                case 3: return item is Shovel || item is KnifeItem || item is ShotgunItem || item is PatcherTool;
                case 4: return item is GunAmmo;
                case 5: return item is KeyItem;
            }
            return false;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Awake"), HarmonyPostfix]
        private static void Extend(PlayerControllerB __instance)
        {
            Base = __instance.ItemSlots.Length;
            __instance.ItemSlots = new GrabbableObject[Base + Count];
        }

        [HarmonyPatch(typeof(PlayerControllerB), "FirstEmptyItemSlot"), HarmonyPostfix]
        private static void PickSlot(PlayerControllerB __instance, GrabbableObject __0, ref int __result)
        {
            if (__0 != null)
            {
                for (int i = 0; i < Count; i++)
                {
                    if (Enabled(i) && Get(__instance, i) == null && Fits(__0, i))
                    {
                        __result = Base + i;
                        return;
                    }
                }
            }
            if (!IsReserved(__result)) return;
            // Vanilla only found one of our slots: look for a normal one instead.
            __result = -1;
            for (int i = 0; i < Base; i++)
            {
                if (__instance.ItemSlots[i] == null) { __result = i; return; }
            }
        }

        // Runs on every client with the same input, so scrolling stays in sync.
        [HarmonyPatch(typeof(PlayerControllerB), "NextItemSlot"), HarmonyPrefix]
        private static bool Scroll(PlayerControllerB __instance, bool __0, ref int __result)
        {
            int cur = __instance.currentItemSlot;
            if (cur >= Base) __result = __0 ? 0 : Base - 1;
            else __result = __0 ? (cur + 1) % Base : (cur + Base - 1) % Base;
            return false;
        }
    }

    /// <summary>Small icons in a row right of the hotbar. Only filled slots are visible.</summary>
    internal static class SlotHud
    {
        private static CanvasGroup[] holders;
        private static TextMeshProUGUI[] labels;
        private static Vector3 origin;
        private static float step;
        private static int shownMask = -1;

        [HarmonyPatch(typeof(HUDManager), "Start"), HarmonyPostfix]
        private static void Build(HUDManager __instance)
        {
            int b = ReservedSlots.Base, n = ReservedSlots.Count;
            Image srcFrame = __instance.itemSlotIconFrames[b - 1], srcIcon = __instance.itemSlotIcons[b - 1];
            Transform row = srcFrame.transform.parent;
            step = Vector3.Distance(__instance.itemSlotIconFrames[0].transform.localPosition, __instance.itemSlotIconFrames[1].transform.localPosition);
            origin = srcFrame.transform.localPosition;
            if (__instance.itemOnlySlotIconFrame != null)
            {
                // Start right of the utility slot if that is the last one in the row.
                Vector3 util = row.InverseTransformPoint(__instance.itemOnlySlotIconFrame.transform.position);
                if (util.x > origin.x && util.x < origin.x + step * 3f) origin.x = util.x;
            }
            holders = new CanvasGroup[n];
            labels = new TextMeshProUGUI[n];

            Image[] allFrames = new Image[b + n], allIcons = new Image[b + n];
            for (int i = 0; i < b; i++)
            {
                allFrames[i] = __instance.itemSlotIconFrames[i];
                allIcons[i] = __instance.itemSlotIcons[i];
            }
            for (int i = 0; i < n; i++)
            {
                // The holder carries size, position and visibility, so the frame's own
                // animator can neither undo them nor lose its state while hidden.
                GameObject h = new GameObject("VPS_" + ReservedSlots.Names[i], typeof(RectTransform));
                h.layer = srcFrame.gameObject.layer;
                h.transform.SetParent(row, false);
                holders[i] = h.AddComponent<CanvasGroup>();
                holders[i].alpha = 0f;
                holders[i].blocksRaycasts = false;

                GameObject g = Object.Instantiate(srcFrame.gameObject, h.transform);
                RectTransform rt = g.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                g.transform.localPosition = Vector3.zero;
                Image icon = FindCopy(srcFrame.transform, srcIcon.transform, g.transform);
                if (icon == null)
                {
                    // Icon is not a child of its frame: copy it separately.
                    GameObject ig = Object.Instantiate(srcIcon.gameObject, h.transform);
                    ig.transform.localPosition = Vector3.zero;
                    icon = ig.GetComponent<Image>();
                }
                icon.sprite = null;
                icon.enabled = false;
                allFrames[b + i] = g.GetComponent<Image>();
                allIcons[b + i] = icon;

                TextMeshProUGUI t = Hud.NewText("Key", h.transform, __instance.weightCounter, step * 0.3f);
                t.alignment = TextAlignmentOptions.Center;
                t.rectTransform.sizeDelta = new Vector2(step * 2f, step * 0.5f);
                t.transform.localPosition = new Vector3(0f, step * 0.65f, 0f); // above the frame
                labels[i] = t;
            }
            __instance.itemSlotIconFrames = allFrames;
            __instance.itemSlotIcons = allIcons;
            Layout();
        }

        private static Image FindCopy(Transform root, Transform child, Transform copyRoot)
        {
            Stack<int> path = new Stack<int>();
            for (Transform t = child; t != root; t = t.parent)
            {
                if (t == null) return null;
                path.Push(t.GetSiblingIndex());
            }
            Transform c = copyRoot;
            while (path.Count > 0) c = c.GetChild(path.Pop());
            return c.GetComponent<Image>();
        }

        /// <summary>Called every frame; only touches the HUD when a slot was filled or emptied.</summary>
        internal static void Tick(PlayerControllerB p)
        {
            int mask = 0;
            for (int i = 0; i < ReservedSlots.Count; i++)
                if (ReservedSlots.Enabled(i) && ReservedSlots.Get(p, i) != null) mask |= 1 << i;
            if (mask == shownMask) return;
            shownMask = mask;
            if (holders == null || holders[0] == null) return;
            int col = 0;
            float scale = Cfg.SlotHudScale.Value;
            for (int i = 0; i < holders.Length; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                holders[i].alpha = on ? Cfg.SlotHudAlpha.Value : 0f;
                if (!on) continue;
                holders[i].transform.localScale = Vector3.one * scale;
                holders[i].transform.localPosition = origin + step * new Vector3(
                    0.5f + scale * (0.5f + col) + Cfg.SlotHudX.Value,
                    (scale - 1f) * 0.5f + Cfg.SlotHudY.Value, 0f);
                labels[i].text = KeybindMenu.KeyName(Cfg.SlotKey[i].Value);
                col++;
            }
        }

        /// <summary>Forces a refresh on the next frame.</summary>
        internal static void Layout() { shownMask = -1; }

    }

    internal static class SlotHotkeys
    {
        private static int lastMain, lastReserved;
        private static bool entering, holding, wasCrouching;
        private static bool pinned; // toggle key: stay in the extra slots, scrolling only moves between them
        private static int going; // 1 = into the extra slots, -1 = back to the hotbar
        private static float goingUntil;
        private static float emptySince;
        private static int keySlot = -1, keyFrom;
        private static float keyDownAt, keyUpAt;
        private static bool keyReached;
        private static WalkieTalkie talking;

        internal static bool Pressed(Key k)
        {
            return k != Key.None && Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        }

        internal static bool Down(Key k)
        {
            return k != Key.None && Keyboard.current != null && Keyboard.current[k].isPressed;
        }

        internal static void Tick(PlayerControllerB p, bool canType)
        {
            if (!Plugin.Slots) return;
            // Release must work even if a menu was opened meanwhile.
            if (talking != null && (!canType || !Down(Cfg.WalkieTalk.Value) || talking.playerHeldBy != p))
            {
                if (talking.IsOwner) talking.UseItemOnClient(false);
                talking = null;
            }
            SlotHud.Tick(p);
            if (p.currentItemSlot < ReservedSlots.Base) lastMain = p.currentItemSlot;
            UndoAltGrCrouch(p, canType);
            if (!canType || ShipBuildModeManager.Instance == null || ShipBuildModeManager.Instance.InBuildMode) return;

            bool inside = ReservedSlots.IsReserved(p.currentItemSlot);
            // Left Alt: in the extra slots only while held. Switching has a short cooldown,
            // so both directions are retried until they worked.
            if (Pressed(Cfg.SlotHold.Value) && !inside) entering = holding = true;
            if (!Down(Cfg.SlotHold.Value)) entering = false;
            if (entering && (inside || Enter(p))) entering = false;
            else if (holding && !Down(Cfg.SlotHold.Value) && (!inside || Switch(p, lastMain))) holding = false;

            // Right Alt: stay there until the next press.
            if (Pressed(Cfg.SlotToggle.Value))
            {
                pinned = holding || !inside; // a hold turns into a permanent switch
                going = pinned ? 1 : -1;
                goingUntil = Time.time + 0.7f;
                holding = false;
            }
            // Retried for a moment, because switching has a short cooldown.
            if (going != 0 && ((going > 0) == inside || (going > 0 ? Enter(p) : Switch(p, lastMain)) || Time.time > goingUntil))
            {
                going = 0;
                inside = ReservedSlots.IsReserved(p.currentItemSlot);
            }
            if (going == 0 && !inside) pinned = false; // nothing in the extra slots, or the game switched by itself
            if (going != 0) return;
            LeaveEmptySlot(p);

            SlotKeys(p);
            if (Pressed(Cfg.FlashlightToggle.Value))
            {
                FlashlightItem f = Find<FlashlightItem>(p, 0);
                if (f != null) f.UseItemOnClient(true);
            }
            if (talking == null && Pressed(Cfg.WalkieTalk.Value))
            {
                WalkieTalkie w = Find<WalkieTalkie>(p, 1);
                if (w != null && !(w.insertedBattery != null && w.insertedBattery.empty))
                {
                    if (!w.isBeingUsed)
                    {
                        w.ItemInteractLeftRightOnClient(false); // power on first
                        w.currentUseCooldown = 0f;              // so talking works with the same key press
                    }
                    w.UseItemOnClient(true);
                    talking = w;
                }
            }
        }

        private static T Find<T>(PlayerControllerB p, int reserved) where T : GrabbableObject
        {
            T item = p.currentlyHeldObjectServer as T;
            if (item == null) item = ReservedSlots.Get(p, reserved) as T;
            if (item == null) item = p.ItemOnlySlot as T;
            for (int i = 0; item == null && i < p.ItemSlots.Length; i++) item = p.ItemSlots[i] as T;
            return item;
        }

        /// <summary>Same checks as the vanilla slot switch, synced with the vanilla RPC.</summary>
        private static bool Switch(PlayerControllerB p, int slot)
        {
            if (p.timeSinceSwitchingSlots < 0.3f || p.isGrabbingObjectAnimation || p.inSpecialInteractAnimation
                || p.throwingObject || p.twoHanded || p.activatingItem) return false;
            if ((p.jetpackControls || p.disablingJetpackControls) && p.currentlyHeldObjectServer != null
                && p.currentlyHeldObjectServer.itemProperties.itemId == 13) return false;

            if (ReservedSlots.IsReserved(slot)) lastReserved = slot - ReservedSlots.Base;
            ShipBuildModeManager.Instance.CancelBuildMode(true);
            p.playerBodyAnimator.SetBool("GrabValidated", false);
            p.SwitchToItemSlot(slot, null);
            p.SwitchToSlotServerRpc(slot);
            if (p.currentlyHeldObjectServer != null)
                p.currentlyHeldObjectServer.gameObject.GetComponent<AudioSource>().PlayOneShot(p.currentlyHeldObjectServer.itemProperties.grabSFX, 0.6f);
            p.timeSinceSwitchingSlots = 0f;
            return true;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool ModifiedScroll(PlayerControllerB __instance, InputAction.CallbackContext __0)
        {
            PlayerControllerB p = __instance;
            if (GameNetworkManager.Instance == null || p != GameNetworkManager.Instance.localPlayerController) return true;
            bool inside = ReservedSlots.IsReserved(p.currentItemSlot), hold = Down(Cfg.SlotHold.Value);
            if (SprayWheel.Open || !Hud.CanUseKeys(p) || (!inside && !hold && !pinned)) return true; // every prefix runs, also when another one stops the game
            if (!hold && !pinned)
            {
                Switch(p, lastMain); // scrolling always leads back to the hotbar
                return false;
            }
            int cur = inside ? p.currentItemSlot - ReservedSlots.Base : -1;
            int target = Next(p, cur, __0.ReadValue<float>() > 0f ? 1 : -1);
            if (target >= 0 && target != cur && Switch(p, ReservedSlots.Base + target)) entering = false;
            return false;
        }

        /// <summary>Tap a slot key: stay in that slot. Hold it: back to the previous slot on release.</summary>
        private static void SlotKeys(PlayerControllerB p)
        {
            for (int i = 0; i < ReservedSlots.Count; i++)
            {
                if (!Pressed(Cfg.SlotKey[i].Value)) continue;
                keySlot = -1;
                if (p.currentItemSlot == ReservedSlots.Base + i) Switch(p, lastMain);
                else if (Filled(p, i))
                {
                    keySlot = i;
                    keyFrom = p.currentItemSlot;
                    keyDownAt = Time.time;
                    keyReached = false;
                }
                break;
            }
            if (keySlot < 0) return;

            int slot = ReservedSlots.Base + keySlot;
            bool down = Down(Cfg.SlotKey[keySlot].Value);
            if (down) keyUpAt = Time.time;
            bool tap = keyUpAt - keyDownAt < 0.35f;
            if (!keyReached)
            {
                // Retried for a moment, because switching has a short cooldown.
                if (Filled(p, keySlot) && Switch(p, slot)) keyReached = true;
                else if (!down && Time.time - keyDownAt > 0.35f) keySlot = -1;
            }
            else if (!down)
            {
                bool back = ReservedSlots.IsReserved(keyFrom) && Filled(p, keyFrom - ReservedSlots.Base);
                if (tap || p.currentItemSlot != slot || Switch(p, back ? keyFrom : lastMain)) keySlot = -1;
            }
        }

        private static bool Enter(PlayerControllerB p)
        {
            int target = Filled(p, lastReserved) ? lastReserved : Next(p, -1, 1);
            return target >= 0 && Switch(p, ReservedSlots.Base + target);
        }

        /// <summary>Empty extra slots are invisible, so do not leave the player on one after a drop.</summary>
        private static void LeaveEmptySlot(PlayerControllerB p)
        {
            if (!ReservedSlots.IsReserved(p.currentItemSlot) || p.ItemSlots[p.currentItemSlot] != null
                || p.currentlyHeldObjectServer != null) emptySince = Time.time;
            else if (Time.time - emptySince > 0.4f)
            {
                int next = pinned ? Next(p, p.currentItemSlot - ReservedSlots.Base, 1) : -1;
                Switch(p, next >= 0 ? ReservedSlots.Base + next : lastMain);
            }
        }

        /// <summary>Windows sends Ctrl together with AltGr, which would make the player crouch.</summary>
        private static void UndoAltGrCrouch(PlayerControllerB p, bool canType)
        {
            if (canType && Cfg.SlotToggle.Value == Key.RightAlt && Pressed(Key.RightAlt) && Pressed(Key.LeftCtrl)
                && p.isCrouching != wasCrouching) p.Crouch(wasCrouching);
            wasCrouching = p.isCrouching;
        }

        private static bool Filled(PlayerControllerB p, int i)
        {
            return ReservedSlots.Enabled(i) && ReservedSlots.Get(p, i) != null;
        }

        /// <summary>Next filled reserved slot, -1 if there is none.</summary>
        private static int Next(PlayerControllerB p, int from, int dir)
        {
            int n = ReservedSlots.Count;
            if (from < 0 && dir < 0) from = n;
            for (int k = 1; k <= n; k++)
            {
                int i = ((from + dir * k) % n + n) % n;
                if (Filled(p, i)) return i;
            }
            return -1;
        }

        // Toggling a pocketed flashlight must light the helmet lamp, not the hidden item.
        [HarmonyPatch(typeof(FlashlightItem), "SwitchFlashlight"), HarmonyPostfix]
        private static void PocketedLight(FlashlightItem __instance, bool __0)
        {
            PlayerControllerB p = __instance.playerHeldBy;
            if (!__instance.isPocketed || p == null || !__instance.IsOwner) return;
            __instance.flashlightBulb.enabled = false;
            __instance.flashlightBulbGlow.enabled = false;
            if (!__0 && !__instance.usingPlayerHelmetLight) return;
            p.ChangeHelmetLight(__instance.flashlightTypeID, __0);
            __instance.usingPlayerHelmetLight = __0;
            if (__0) p.pocketedFlashlight = __instance;
        }

        [HarmonyPatch(typeof(WalkieTalkie), "SwitchWalkieTalkieOn"), HarmonyPostfix]
        private static void PocketedWalkie(WalkieTalkie __instance)
        {
            if (__instance.isPocketed) __instance.walkieTalkieLight.enabled = false;
        }
    }
}
