using System;
using System.Collections.Generic;
using System.Globalization;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// Host config sync and small gameplay messages. Active stays false on clients
    /// until the host answered, so nothing gameplay relevant runs in vanilla lobbies.
    /// </summary>
    internal static class Net
    {
        private const string Channel = "VanillaPlus";
        internal static bool Active;

        internal static bool IsHost
        {
            get { return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer; }
        }

        [HarmonyPatch(typeof(PlayerControllerB), "ConnectClientToPlayerObject"), HarmonyPostfix]
        private static void Connected()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null) return;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Channel, OnMessage);
            if (nm.IsServer)
            {
                Cfg.ClearRemote();
                Active = true;
                ApplyAll();
            }
            else SendTo(NetworkManager.ServerClientId, "H");
        }

        [HarmonyPatch(typeof(StartOfRound), "OnDestroy"), HarmonyPostfix]
        private static void Left()
        {
            Active = false;
            Cfg.ClearRemote();
            BetterSpray.Reset();
            BetterCruiser.Reset();
            DeathNotes.Reset();
            ReportNotes.Reset();
            SmartStorage.Reset();
            DebugTools.Reset();
            PlayerColours.Reset();
            Footprints.Reset();
        }

        internal static void OnHostSettingChanged()
        {
            if (!Active || !IsHost) return;
            Share("C" + Cfg.SerializeAll());
            ApplyAll();
        }

        private static void ApplyAll()
        {
            Try("slots", SlotHud.Layout);
            Try("teleporters", Teleporters.Apply);
            Try("shop", Shop.Apply);
            Try("cruiser", BetterCruiser.ApplyAll);
        }

        private static void Try(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { Plugin.Log.LogError("Applying " + what + " failed: " + e); }
        }

        /// <summary>Sends to everybody else (clients go through the host).</summary>
        internal static void Share(string msg)
        {
            if (!Active) return;
            if (IsHost) Relay(msg, NetworkManager.ServerClientId);
            else SendTo(NetworkManager.ServerClientId, msg);
        }

        private static void Relay(string msg, ulong except)
        {
            foreach (ulong id in NetworkManager.Singleton.ConnectedClientsIds)
                if (id != except && id != NetworkManager.ServerClientId) SendTo(id, msg);
        }

        private static void SendTo(ulong client, string msg)
        {
            int size = msg.Length * 2 + 16;
            FastBufferWriter w = new FastBufferWriter(size, Allocator.Temp, size);
            try
            {
                w.WriteValueSafe(msg, false);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Channel, client, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
            finally { w.Dispose(); }
        }

        private static void OnMessage(ulong sender, FastBufferReader reader)
        {
            try
            {
                string msg;
                reader.ReadValueSafe(out msg, false);
                if (string.IsNullOrEmpty(msg)) return;
                char type = msg[0];
                string body = msg.Substring(1);

                if (IsHost)
                {
                    if (type == 'H')
                    {
                        SendTo(sender, "C" + Cfg.SerializeAll());
                        string state = LateJoin.ForNewClient();
                        if (state != null) SendTo(sender, "J" + state);
                        string storage = SmartStorage.ForNewClient();
                        if (storage != null) SendTo(sender, "B" + storage);
                        PlayerColours.TellAgain();
                        return;
                    }
                    if (type == 'C' || type == 'J' || !Handle(type, body, sender, true)) return;
                    Relay(msg, sender);
                }
                else if (sender == NetworkManager.ServerClientId)
                {
                    if (type == 'C')
                    {
                        Cfg.LoadRemote(body);
                        Active = true;
                        ApplyAll();
                        Plugin.Log.LogInfo("Host settings received.");
                    }
                    else if (type == 'J') LateJoin.Receive(body);
                    else Handle(type, body, sender, false);
                }
            }
            catch (Exception e) { Plugin.Log.LogError("Bad network message: " + e); }
        }

        private static bool Handle(char type, string body, ulong sender, bool verify)
        {
            string[] p = body.Split(new[] { '|' });
            switch (type)
            {
                case 'S': return BetterSpray.ReceiveState(p, sender, verify);
                case 'E': return BetterSpray.ReceiveErase(p);
                case 'M': if (verify) return false; CruiserDrive.Receive(p); return true; // only from the host
                case 'N': if (verify) ReportNotes.ReceiveStats(p, sender); return false; // only for the host
                case 'R': if (verify) return false; ReportNotes.ReceiveResult(p); return true; // only from the host
                case 'B': if (verify) return false; SmartStorage.Receive(p); return true; // only from the host
                case 'G': return Regeneration.Receive(p, sender, verify);
                case 'X': return DebugTools.Receive(p, sender, verify);
                case 'P': if (verify) PlayerColours.Asked(p, sender); return false; // only for the host
                case 'K': if (verify) return false; PlayerColours.Receive(p); return true; // only from the host
                case 'D': return DeathNotes.Receive(p, sender, verify);
                case 'T': return Teleporters.ReceiveDrop(p, sender, verify);
            }
            return false;
        }

        // --- culture independent helpers ---
        internal static string Str(float f) { return f.ToString("R", CultureInfo.InvariantCulture); }
        internal static string Str(Vector3 v) { return Str(v.x) + "|" + Str(v.y) + "|" + Str(v.z); }
        internal static float Float(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
        internal static Vector3 Vec(string[] p, int i) { return new Vector3(Float(p[i]), Float(p[i + 1]), Float(p[i + 2])); }
    }
}
