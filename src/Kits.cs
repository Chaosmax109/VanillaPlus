using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Several shop items with one order in the terminal, cheaper than one by one.</summary>
    internal static class Kits
    {
        internal const int Count = 3;
        private const int Most = 48; // items on the way; the dropship itself has no limit
        private static readonly Regex command = new Regex(@"^(buy |purchase )?kits?([1-9])?(?: (\d{1,2}|all))?$", RegexOptions.IgnoreCase);
        private static TerminalNode page, order, done;
        private static int chosen, amount;

        internal static string Word(int i) { return i == 0 ? "kit" : "kit" + (i + 1); }

        private static bool On { get { return Net.Active && Cfg.KitsEnabled.Value; } }

        // ---------------------------------------------------------------- contents and price

        /// <summary>Places of the kit's items in the shop's list.</summary>
        private static List<int> Contents(Terminal t, int kit)
        {
            List<int> found = new List<int>();
            foreach (string part in Cfg.KitItems[kit].Value.Split(new[] { ',' }))
            {
                string n = Cfg.Norm(part);
                if (n.Length == 0) continue;
                int at = Array.FindIndex(t.buyableItemsList, delegate(Item i) { return Same(i, n); });
                if (at >= 0) found.Add(at);
            }
            return found;
        }

        private static bool Same(Item i, string n)
        {
            if (i == null) return false;
            if (n == Cfg.Norm(i.itemName) || n == Cfg.Norm(i.name)) return true;
            // Our own goods are copies with another name.
            GrabbableObject g = i.spawnPrefab == null ? null : i.spawnPrefab.GetComponent<GrabbableObject>();
            return g != null && g.itemProperties != null && (n == Cfg.Norm(g.itemProperties.itemName) || n == Cfg.Norm(g.itemProperties.name));
        }

        /// <summary>Today's prices, sales included.</summary>
        private static int Single(Terminal t, List<int> items)
        {
            return items.Sum(delegate(int i) { return (int)(t.buyableItemsList[i].creditsWorth * (t.itemSalesPercentages[i] / 100f)); });
        }

        private static int Price(Terminal t, List<int> items)
        {
            return Mathf.FloorToInt(Single(t, items) * (1f - Cfg.KitDiscount.Value / 100f) + 0.001f);
        }

        private static string Names(Terminal t, List<int> items)
        {
            return string.Join(", ", items.Select(delegate(int i) { return t.buyableItemsList[i].itemName; }).ToArray());
        }

        // ---------------------------------------------------------------- commands

        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPrefix]
        private static bool Parse(Terminal __instance, ref TerminalNode __result)
        {
            Terminal t = __instance;
            if (!On || (t.currentNode != null && t.currentNode.overrideOptions)) return true;
            string all = t.screenText.text;
            string typed = all.Substring(Mathf.Clamp(all.Length - t.textAdded, 0, all.Length)).Trim();
            Match m = command.Match(typed);
            if (!m.Success) return true;
            Nodes(t);
            int kit = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) - 1 : 0;
            __result = !m.Groups[1].Success && !m.Groups[2].Success && !m.Groups[3].Success ? List(t) : Ask(t, kit, m.Groups[3].Value);
            return false;
        }

        private static TerminalNode Page(string text)
        {
            page.displayText = text + "\n\n";
            return page;
        }

        private static TerminalNode List(Terminal t)
        {
            string s = "";
            for (int i = 0; i < Count; i++)
            {
                List<int> items = Contents(t, i);
                if (items.Count == 0) continue;
                s += Cfg.KitName[i].Value + "  //  Price: $" + Price(t, items) + " instead of $" + Single(t, items) + "\n  "
                    + Names(t, items) + "\n  Order: buy " + Word(i) + "\n\n";
            }
            return Page(s.Length == 0 ? "There are no kits for sale." : s + "Add a number for more than one, or 'all' for one per player.\nFor example: buy kit all");
        }

        private static TerminalNode Ask(Terminal t, int kit, string count)
        {
            List<int> items = kit < Count ? Contents(t, kit) : new List<int>();
            if (items.Count == 0) return Page("There is no such kit. Type 'kit' for a list.");
            chosen = kit;
            amount = count.Length == 0 ? 1 : count.ToLowerInvariant() == "all" ? Players() : Mathf.Max(1, int.Parse(count));
            string problem = Problem(t, items);
            if (problem != null) return Page(problem);
            order.displayText = "You have requested to order " + amount + "x " + Cfg.KitName[kit].Value + ".\nEach contains: " + Names(t, items)
                + "\n\nTotal cost: $" + Price(t, items) * amount + "  (one by one: $" + Single(t, items) * amount + ")\n\nPlease CONFIRM or DENY.\n\n";
            return order;
        }

        private static int Players()
        {
            return Mathf.Max(1, StartOfRound.Instance.allPlayerScripts.Count(delegate(GameNetcodeStuff.PlayerControllerB p) { return p.isPlayerControlled || p.isPlayerDead; }));
        }

        private static string Problem(Terminal t, List<int> items)
        {
            if (t.useCreditsCooldown) return "One moment, the last order is still being processed.";
            int room = Most - t.numberOfItemsInDropship;
            if (items.Count * amount > room) return "The dropship cannot carry that many. There is room for " + Mathf.Max(0, room / items.Count) + " more of this kit.";
            int cost = Price(t, items) * amount;
            return cost > t.groupCredits ? "You could not afford these items!\nYour balance is $" + t.groupCredits + ". Total cost is $" + cost + "." : null;
        }

        // The game itself finds out whether "confirm" was typed on our page.
        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPostfix]
        private static void Confirmed(Terminal __instance, ref TerminalNode __result)
        {
            if (done == null || __result != done) return;
            Terminal t = __instance;
            List<int> items = Contents(t, chosen);
            string problem = items.Count == 0 || !On ? "This kit is not for sale any more." : Problem(t, items);
            if (problem != null) { __result = Page(problem); return; }
            Buy(t, items);
            done.displayText = "Ordered " + amount + "x " + Cfg.KitName[chosen].Value + ". Your new balance is $" + t.groupCredits
                + ".\n\nThe dropship will deliver them to your location.\n\n";
            t.terminalAudio.PlayOneShot(t.syncedAudios[0]); // the sound of every purchase
        }

        private static void Buy(Terminal t, List<int> kit)
        {
            List<int> all = new List<int>();
            for (int i = 0; i < amount; i++) all.AddRange(kit);
            int credits = t.groupCredits - Price(t, kit) * amount, total = t.numberOfItemsInDropship + all.Count;
            t.groupCredits = credits;
            t.numberOfItemsInDropship = total;
            if (t.IsServer)
            {
                t.orderedItemsFromTerminal.AddRange(all);
                t.SyncGroupCreditsClientRpc(credits, total);
                return;
            }
            t.useCreditsCooldown = true; // until the host answered, as with every order
            for (int i = 0; i < all.Count; i += 12) // the host refuses more than 12 at once
                t.BuyItemsServerRpc(all.Skip(i).Take(12).ToArray(), credits, total);
        }

        // ---------------------------------------------------------------- pages

        private static TerminalNode Node(string name)
        {
            TerminalNode n = ScriptableObject.CreateInstance<TerminalNode>();
            n.name = name;
            n.hideFlags = HideFlags.HideAndDontSave;
            n.clearPreviousText = true;
            n.maxCharactersToType = 35;
            n.terminalEvent = "";
            return n;
        }

        private static void Nodes(Terminal t)
        {
            if (page == null)
            {
                page = Node("VPS_Kits");
                order = Node("VPS_KitOrder");
                done = Node("VPS_KitDone");
                order.overrideOptions = true;
            }
            // Taken from an order of the game: its words for yes and no, and its page for no.
            CompatibleNoun[] options = t.terminalNodes.allKeywords.Where(delegate(TerminalKeyword k) { return k != null && k.word == "buy" && k.compatibleNouns != null; })
                .SelectMany(delegate(TerminalKeyword k) { return k.compatibleNouns; })
                .Where(delegate(CompatibleNoun c) { return c != null && c.result != null && c.result.buyItemIndex >= 0 && c.result.terminalOptions != null; })
                .Select(delegate(CompatibleNoun c) { return c.result.terminalOptions; }).First();
            order.terminalOptions = options.Select(delegate(CompatibleNoun o) { return new CompatibleNoun(o.noun, o.noun.word == "confirm" ? done : o.result); }).ToArray();
        }

        /// <summary>Lists the kits in the store.</summary>
        [HarmonyPatch(typeof(Terminal), "TextPostProcess"), HarmonyPrefix]
        private static void Store(Terminal __instance, ref string __0)
        {
            const string list = "[buyableItemsList]";
            if (!On || __0 == null || !__0.Contains(list)) return;
            string s = "";
            for (int i = 0; i < Count; i++)
            {
                List<int> items = Contents(__instance, i);
                if (items.Count > 0) s += "\n* " + Cfg.KitName[i].Value + " (" + Word(i) + ")  //  Price: $" + Price(__instance, items);
            }
            __0 = __0.Replace(list, list + s);
        }
    }
}
