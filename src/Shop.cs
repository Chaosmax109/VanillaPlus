using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Extra goods in the terminal's shop.</summary>
    internal static class Shop
    {
        internal static readonly ShopItem
            Shells = new ShopItem("shells", "Shells", delegate(GameObject g) { return g.GetComponent<GunAmmo>() != null; }),
            Shotgun = new ShopItem("shotgun", "Shotgun", delegate(GameObject g) { return g.GetComponent<ShotgunItem>() != null; });

        // Terminal keywords are assets that survive a lobby change, the item list does not.
        [HarmonyPatch(typeof(Terminal), "Awake"), HarmonyPostfix]
        private static void Fresh(Terminal __instance)
        {
            Shells.RemoveKeyword(__instance);
            Shotgun.RemoveKeyword(__instance);
        }

        /// <summary>"buy shotgun shells" means the shells; the game only looks at the first word it knows.</summary>
        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPostfix]
        private static void Shotgunshells(Terminal __instance, ref TerminalNode __result)
        {
            if (__result == null || __result.buyItemIndex < 0 || Shells.Request == null || !__instance.buyableItemsList.Contains(Shells.Item)) return;
            string all = __instance.screenText.text;
            int typed = Mathf.Clamp(__instance.textAdded, 0, all.Length);
            if (all.Substring(all.Length - typed).ToLowerInvariant().Contains("shell")) __result = Shells.Request;
        }

        internal static void Apply()
        {
            if (!Plugin.Shop) return;
            Terminal t = Object.FindObjectOfType<Terminal>();
            if (t == null) return;
            // Always in the same order: an order is sent as the position in this list.
            List<Item> l = t.buyableItemsList.Where(delegate(Item i) { return i == null || i != Shells.Item && i != Shotgun.Item; }).ToList();
            if (Plugin.Shells && Cfg.ShellsEnabled.Value && Shells.Ready(t, Cfg.ShellPrice.Value)) l.Add(Shells.Item);
            if (Cfg.GunEnabled.Value && Shotgun.Ready(t, Cfg.GunPrice.Value)) l.Add(Shotgun.Item);
            if (!l.SequenceEqual(t.buyableItemsList))
            {
                t.buyableItemsList = l.ToArray();
                // Sales are indexed by item and derived from the shared seed: rebuild them the vanilla way.
                t.InitializeItemSalesPercentages();
                t.SetItemSales();
            }
            Shells.Link(t);
            Shotgun.Link(t);
        }
    }

    internal class ShopItem
    {
        private readonly string word, name;
        private readonly System.Predicate<GameObject> wanted;
        private TerminalKeyword noun;
        private TerminalNode request, confirm;
        internal Item Item;
        internal TerminalNode Request { get { return request; } }

        internal ShopItem(string word, string name, System.Predicate<GameObject> wanted)
        {
            this.word = word;
            this.name = name;
            this.wanted = wanted;
        }

        internal bool Ready(Terminal t, int price)
        {
            if (Item == null && !Create(t)) return false;
            Item.creditsWorth = Mathf.Max(0, price);
            return true;
        }

        /// <summary>Makes the terminal understand the word exactly while the item is on sale.</summary>
        internal void Link(Terminal t)
        {
            int index = Item == null ? -1 : System.Array.IndexOf(t.buyableItemsList, Item);
            if (index < 0) { RemoveKeyword(t); return; }
            request.buyItemIndex = confirm.buyItemIndex = index;
            AddKeyword(t);
        }

        private bool Create(Terminal t)
        {
            Item found = StartOfRound.Instance.allItemsList.itemsList.FirstOrDefault(delegate(Item i)
            {
                return i != null && i.spawnPrefab != null && wanted(i.spawnPrefab);
            });
            TerminalKeyword buy = Buy(t);
            CompatibleNoun template = buy == null ? null : buy.compatibleNouns.FirstOrDefault(delegate(CompatibleNoun c)
            {
                return c != null && c.noun != null && c.result != null && c.result.buyItemIndex >= 0 && c.result.terminalOptions != null
                    && c.result.terminalOptions.Any(delegate(CompatibleNoun o) { return o.result != null && o.result.buyItemIndex == c.result.buyItemIndex; });
            });
            if (found == null || template == null)
            {
                Plugin.Log.LogError("Shop: " + name + " or terminal template not found.");
                return false;
            }

            // A copy, so the name and price of the one found on moons stay untouched.
            Item = Object.Instantiate(found);
            Item.name = "VPS_" + name;
            Item.itemName = name;
            Item.highestSalePercentage = 50;

            noun = Object.Instantiate(template.noun);
            noun.name = "VPS_Word" + name;
            noun.word = word;
            noun.defaultVerb = buy;

            request = Object.Instantiate(template.result);
            request.name = "VPS_Buy" + name;
            request.displayText = "You have requested to order " + name + ". Amount: [variableAmount].\nTotal cost of items: [totalCost].\n\nPlease CONFIRM or DENY.\n\n";
            CompatibleNoun[] options = template.result.terminalOptions;
            request.terminalOptions = new CompatibleNoun[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                TerminalNode r = options[i].result;
                if (r != null && r.buyItemIndex == template.result.buyItemIndex)
                {
                    confirm = r = Object.Instantiate(r);
                    confirm.name = "VPS_Confirm" + name;
                    confirm.displayText = "Ordered [variableAmount] " + name + ". Your new balance is [playerCredits].\n\nThe dropship will deliver them to your location.\n\n";
                }
                request.terminalOptions[i] = new CompatibleNoun(options[i].noun, r);
            }
            foreach (Object o in new Object[] { Item, noun, request, confirm })
            {
                Object.DontDestroyOnLoad(o);
                o.hideFlags = HideFlags.HideAndDontSave;
            }
            return true;
        }

        private static TerminalKeyword Buy(Terminal t)
        {
            return t.terminalNodes.allKeywords.FirstOrDefault(delegate(TerminalKeyword k) { return k != null && k.isVerb && k.word == "buy"; });
        }

        private void AddKeyword(Terminal t)
        {
            if (!t.terminalNodes.allKeywords.Contains(noun))
                t.terminalNodes.allKeywords = t.terminalNodes.allKeywords.Concat(new[] { noun }).ToArray();
            TerminalKeyword buy = Buy(t);
            if (!buy.compatibleNouns.Any(delegate(CompatibleNoun c) { return c.noun == noun; }))
                buy.compatibleNouns = buy.compatibleNouns.Concat(new[] { new CompatibleNoun(noun, request) }).ToArray();
        }

        internal void RemoveKeyword(Terminal t)
        {
            if (noun == null) return;
            t.terminalNodes.allKeywords = t.terminalNodes.allKeywords.Where(delegate(TerminalKeyword k) { return k != noun; }).ToArray();
            TerminalKeyword buy = Buy(t);
            if (buy != null) buy.compatibleNouns = buy.compatibleNouns.Where(delegate(CompatibleNoun c) { return c.noun != noun; }).ToArray();
        }
    }
}
