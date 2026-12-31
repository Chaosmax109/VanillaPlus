using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Terminal command "debug-credits", off unless switched on in the config.</summary>
    internal static class DebugCommands
    {
        private const int Amount = 10000;
        private static TerminalNode node;

        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPrefix]
        private static bool Credits(Terminal __instance, ref TerminalNode __result)
        {
            Terminal t = __instance;
            if (!Net.Active || !Cfg.DebugCredits.Value) return true;
            string text = t.screenText.text;
            int start = Mathf.Clamp(text.Length - t.textAdded, 0, text.Length);
            if (text.Substring(start).Trim().ToLowerInvariant() != "debug-credits") return true;

            if (node == null)
            {
                node = ScriptableObject.CreateInstance<TerminalNode>();
                node.name = "VPS_DebugCredits";
                node.hideFlags = HideFlags.HideAndDontSave;
                node.clearPreviousText = true;
                node.maxCharactersToType = 35;
                node.terminalEvent = "";
            }
            if (t.IsServer)
            {
                // The vanilla server call only accepts lower values, so the host tells everyone directly.
                t.groupCredits += Amount;
                t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
                node.displayText = "DEBUG: added " + Amount + " credits.\nNew balance: " + t.groupCredits + "\n\n";
            }
            else node.displayText = "DEBUG: only the host can use this command.\n\n";
            __result = node;
            return false;
        }
    }
}
