using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Terminal: n / tp / intp, and messages of any length and with any characters for the signal translator.</summary>
    internal static class TerminalPlus
    {
        private const string Send = "transmit ";
        private const int Longest = 1000; // only so that nobody floods the lobby by pasting a book
        private static TerminalNode node;

        private static bool Commands { get { return Net.Active && Cfg.TerminalCommands.Value; } }
        private static bool Signals { get { return Net.Active && Cfg.LongSignals.Value; } }

        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence"), HarmonyPrefix]
        private static bool Parse(Terminal __instance, ref TerminalNode __result)
        {
            Terminal t = __instance;
            // Confirm or deny pages keep their own answers.
            if (t.currentNode != null && t.currentNode.overrideOptions) return true;
            string all = t.screenText.text;
            string typed = all.Substring(Mathf.Clamp(all.Length - t.textAdded, 0, all.Length)).Trim();
            string answer = null;
            if (Commands)
            {
                switch (typed.ToLowerInvariant())
                {
                    case "n":
                    case "next": answer = Next(); break;
                    case "tp": answer = Teleport(false); break;
                    case "intp":
                    case "itp": answer = Teleport(true); break;
                }
            }
            if (answer == null && Signals && typed.StartsWith(Send, StringComparison.OrdinalIgnoreCase))
            {
                SignalTranslator s = UnityEngine.Object.FindObjectOfType<SignalTranslator>();
                string message = typed.Substring(Send.Length).Trim();
                if (s == null || message.Length == 0) return true; // the game's own answer
                float wait = 8f - (Time.realtimeSinceStartup - s.timeLastUsingSignalTranslator);
                if (wait > 0f) answer = "The signal translator is ready in " + Mathf.CeilToInt(wait) + " seconds.";
                else
                {
                    if (!t.IsServer) s.timeLastUsingSignalTranslator = Time.realtimeSinceStartup;
                    HUDManager.Instance.UseSignalTranslatorServerRpc(message);
                    __result = t.terminalNodes.specialNodes[22];
                    return false;
                }
            }
            if (answer == null) return true;
            if (node == null)
            {
                node = ScriptableObject.CreateInstance<TerminalNode>();
                node.name = "VPS_Terminal";
                node.hideFlags = HideFlags.HideAndDontSave;
                node.clearPreviousText = true;
                node.maxCharactersToType = 35;
                node.terminalEvent = "";
            }
            node.displayText = answer + "\n\n";
            __result = node;
            return false;
        }

        // ---------------------------------------------------------------- monitor and teleporters

        private static string Next()
        {
            ManualCameraRenderer map = StartOfRound.Instance.mapScreen;
            int n = map.radarTargets.Count;
            for (int i = 1; i <= n; i++)
            {
                int at = (map.targetTransformIndex + i) % n;
                TransformAndName target = map.radarTargets[at];
                if (target == null || target.transform == null) continue;
                PlayerControllerB p = target.transform.GetComponent<PlayerControllerB>();
                if (p != null && !p.isPlayerControlled && !p.isPlayerDead && p.redirectToEnemy == null) continue; // empty place
                map.SwitchRadarTargetAndSync(at);
                return "Monitor: " + target.name + (p != null && p.isPlayerDead ? " (dead)" : "") + "\n\nn = next, tp = teleport, intp = inverse teleporter";
            }
            return "Nobody to show on the monitor.";
        }

        private static string Teleport(bool inverse)
        {
            ShipTeleporter tele = UnityEngine.Object.FindObjectsOfType<ShipTeleporter>().FirstOrDefault(delegate(ShipTeleporter s) { return s.isInverseTeleporter == inverse; });
            string name = inverse ? "inverse teleporter" : "teleporter";
            if (tele == null) return "There is no " + name + " in the ship.";
            if (tele.cooldownTime > 0f) return "The " + name + " is ready in " + Mathf.CeilToInt(tele.cooldownTime) + " seconds.";
            if (inverse)
            {
                if (!tele.CanUseInverseTeleporter()) return "The inverse teleporter only works after landing on a moon with a facility.";
                tele.PressTeleportButtonOnLocalClient();
                return "Inverse teleporter started. It takes everybody who stands on it.";
            }
            PlayerControllerB p = StartOfRound.Instance.mapScreen.targetedPlayer;
            if (p == null) return "The monitor does not show a player. Type n for the next one.";
            tele.PressTeleportButtonOnLocalClient();
            return "Teleporting " + p.playerUsername + (p.isPlayerDead ? " (dead)" : "") + " to the ship.";
        }

        // ---------------------------------------------------------------- typing

        /// <summary>Every page of the terminal has its own limit; it is lifted only while a message is typed.</summary>
        [HarmonyPatch(typeof(Terminal), "TextChanged"), HarmonyPrefix]
        private static void Typing(Terminal __instance, string __0, out int __state)
        {
            __state = -1;
            Terminal t = __instance;
            if (!Signals || t.currentNode == null || t.modifyingText || __0 == null || t.currentText == null) return;
            int typed = t.textAdded + __0.Length - t.currentText.Length;
            if (typed <= 0 || typed > __0.Length || !__0.Substring(__0.Length - typed).TrimStart().StartsWith(Send, StringComparison.OrdinalIgnoreCase)) return;
            __state = t.currentNode.maxCharactersToType;
            t.currentNode.maxCharactersToType = Longest + Send.Length;
        }

        [HarmonyPatch(typeof(Terminal), "TextChanged"), HarmonyFinalizer]
        private static void Typed(Terminal __instance, int __state)
        {
            if (__state >= 0 && __instance.currentNode != null) __instance.currentNode.maxCharactersToType = __state;
        }

        // ---------------------------------------------------------------- sending

        private static int Limit(int vanilla) { return Signals ? Longest : vanilla; }

        // The host turns away more than 12 characters, everybody cuts off after 10.
        [HarmonyPatch(typeof(HUDManager), "UseSignalTranslatorServerRpc"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Accept(IEnumerable<CodeInstruction> code) { return Lift(code, 12); }

        [HarmonyPatch(typeof(HUDManager), "UseSignalTranslatorClientRpc"), HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Whole(IEnumerable<CodeInstruction> code) { return Lift(code, 10); }

        private static IEnumerable<CodeInstruction> Lift(IEnumerable<CodeInstruction> code, int number)
        {
            foreach (CodeInstruction c in code)
            {
                yield return c;
                if (c.opcode == OpCodes.Ldc_I4_S && Convert.ToInt32(c.operand) == number)
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TerminalPlus), "Limit"));
            }
        }

        // ---------------------------------------------------------------- showing

        private static float height = -1f, top, smallest;

        [HarmonyPatch(typeof(HUDManager), "DisplaySignalTranslatorMessage"), HarmonyPrefix]
        private static bool Display(HUDManager __instance, string __0, SignalTranslator __2, ref IEnumerator __result)
        {
            if (!Signals) return true;
            __result = Show(__instance, __0, __2);
            return false;
        }

        /// <summary>Like the game's, but long texts are typed faster, wrap, shrink to fit and stay long enough to read.</summary>
        private static IEnumerator Show(HUDManager h, string message, SignalTranslator s)
        {
            TMPro.TextMeshProUGUI text = h.signalTranslatorText;
            RectTransform r = text.rectTransform;
            if (height < 0f) { height = r.sizeDelta.y; top = r.anchoredPosition.y; smallest = text.fontSizeMin; }
            bool big = message.Length > 10;
            text.richText = false; // "<" is just a character here
            text.enableAutoSizing = true;
            text.fontSizeMin = big ? 6f : smallest;
            // Long texts get a higher box that grows downwards, almost to the hotbar.
            float more = big ? 90f : 0f;
            r.sizeDelta = new Vector2(r.sizeDelta.x, height + more);
            r.anchoredPosition = new Vector2(r.anchoredPosition.x, top - more * (1f - r.pivot.y));

            h.signalTranslatorAnimator.SetBool("transmitting", true);
            s.localAudio.Play();
            h.UIAudio.PlayOneShot(s.startTransmissionSFX, 1f);
            text.text = "";
            yield return new WaitForSeconds(1.21f);

            text.text = message;
            text.maxVisibleCharacters = 0;
            float each = Mathf.Min(0.55f, 6f / message.Length), shown = 1f, sound = 0f;
            while (s != null && s.gameObject.activeSelf)
            {
                int count = Mathf.Min(message.Length, (int)shown);
                if (count != text.maxVisibleCharacters && Time.time >= sound)
                {
                    h.UIAudio.PlayOneShot(s.typeTextClips[UnityEngine.Random.Range(0, s.typeTextClips.Length)]);
                    sound = Time.time + 0.07f;
                }
                text.maxVisibleCharacters = count;
                if (count >= message.Length) break;
                yield return null;
                shown += Time.deltaTime / each;
            }
            if (s != null)
            {
                h.UIAudio.PlayOneShot(s.finishTypingSFX);
                s.localAudio.Stop();
            }
            text.maxVisibleCharacters = 99999;
            yield return new WaitForSeconds(big ? Mathf.Clamp(message.Length * 0.05f, 1.5f, 12f) : 0.5f);
            h.signalTranslatorAnimator.SetBool("transmitting", false);
        }
    }
}
