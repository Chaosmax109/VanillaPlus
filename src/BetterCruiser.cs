using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace VanillaPlus
{
    internal enum MagnetSpot { FrontOutside, FrontInside, Vanilla }

    internal static class BetterCruiser
    {
        private class Data
        {
            public int BaseHp;
            public float Accel;
            public Vector3 LastPos;
            public float Speed, Orbit;
            public bool Unloaded, Equipped;
        }

        private static readonly Dictionary<VehicleController, Data> cars = new Dictionary<VehicleController, Data>();

        internal static void Reset() { cars.Clear(); }

        [HarmonyPatch(typeof(StartOfRound), "Start"), HarmonyPostfix]
        private static void MoveMagnetLever(StartOfRound __instance)
        {
            if (__instance.magnetLever != null) PlaceLever(__instance.magnetLever.transform, Cfg.CruiserLever.Value);
        }

        /// <summary>Vanilla has the lever outside at the far end of the ship. Using it is synced without its position.</summary>
        internal static void PlaceLever(Transform lever, MagnetSpot spot)
        {
            // Points on the ship's walls, measured in the game, and the direction the lever faces.
            Vector3 wall, facing;
            if (spot == MagnetSpot.FrontOutside) { wall = new Vector3(-7.05f, 1.614f, -9.649f); facing = Vector3.back; } // corner at the ladder
            else if (spot == MagnetSpot.FrontInside) { wall = new Vector3(-6.1f, 1.614f, -9.132f); facing = Vector3.forward; } // next to the door buttons
            else return;
            lever.localPosition = wall + facing * 0.004f; // its plate lies flat on the wall
            lever.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.Cross(Vector3.down, facing));
        }

        [HarmonyPatch(typeof(VehicleController), "Awake"), HarmonyPostfix]
        private static void Created(VehicleController __instance)
        {
            Data d = new Data();
            d.BaseHp = __instance.baseCarHP;
            d.Accel = __instance.carAcceleration;
            d.LastPos = __instance.transform.position;
            cars[__instance] = d;
            ApplyTo(__instance, d); // before Start copies baseCarHP
        }

        internal static void ApplyAll()
        {
            if (!Plugin.Cruiser) return;
            foreach (KeyValuePair<VehicleController, Data> c in cars) if (c.Key != null) ApplyTo(c.Key, c.Value);
        }

        private static void ApplyTo(VehicleController v, Data d)
        {
            if (!Net.Active) return;
            bool full = v.carHP == v.baseCarHP;
            v.baseCarHP = Mathf.Max(1, Mathf.RoundToInt(d.BaseHp * Cfg.CruiserHp.Value));
            v.carHP = full ? v.baseCarHP : Mathf.Min(v.carHP, v.baseCarHP);
            v.carAcceleration = d.Accel * Cfg.CruiserAccel.Value;
        }

        /// <summary>
        /// Not in Start: with a Cruiser from a save the game's own Start fails halfway, because the player does not
        /// exist yet, and nothing after it would run. The instruments also need the HUD.
        /// </summary>
        private static void Equip(VehicleController v)
        {
            if (Cfg.CruiserSpeedo.Value || Cfg.CruiserMap.Value) CruiserConsole.Add(v);
            if (!Cfg.CruiserLight.Value || v.frontCabinLightContainer == null || v.boundsCollider == null) return;
            Light src = v.frontCabinLightContainer.GetComponentInChildren<Light>(true);
            if (src == null) return;
            GameObject g = Object.Instantiate(src.gameObject, v.transform);
            g.name = "VPS_StorageLight";
            foreach (MeshRenderer r in g.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            BoxCollider b = v.boundsCollider;
            Vector3 roof = b.center + new Vector3(0f, b.size.y * 0.3f, -b.size.z * 0.22f);
            g.transform.position = b.transform.TransformPoint(roof);
            g.GetComponent<Light>().enabled = true;
            g.SetActive(true);
        }

        // Vanilla snaps to the closest 90 degrees, which can park the car halfway inside the ship.
        // Feed it a parallel rotation, then restore the real one so the animation starts correctly.
        [HarmonyPatch(typeof(VehicleController), "StartMagneting"), HarmonyPrefix]
        private static void AlignBefore(VehicleController __instance, out Quaternion? __state)
        {
            __state = null;
            Transform t = __instance.transform;
            if (!Cfg.CruiserAlign.Value || !__instance.IsOwner) return;
            __state = t.rotation;
            Vector3 e = t.eulerAngles;
            float y = Mathf.Abs(Mathf.DeltaAngle(e.y, 90f)) <= Mathf.Abs(Mathf.DeltaAngle(e.y, 270f)) ? 90f : 270f;
            t.eulerAngles = new Vector3(e.x, y, e.z);
        }

        [HarmonyPatch(typeof(VehicleController), "StartMagneting"), HarmonyPostfix]
        private static void AlignAfter(VehicleController __instance, Quaternion? __state)
        {
            if (!__state.HasValue) return;
            __instance.magnetStartRotation = __state.Value;
            __instance.transform.rotation = __state.Value;
        }

        [HarmonyPatch(typeof(VehicleController), "LateUpdate"), HarmonyPostfix]
        private static void EachFrame(VehicleController __instance)
        {
            VehicleController v = __instance;
            Data d;
            if (cars.TryGetValue(v, out d) && Time.deltaTime > 0f)
            {
                float now = (v.transform.position - d.LastPos).magnitude / Time.deltaTime;
                d.LastPos = v.transform.position;
                d.Speed = Mathf.Lerp(d.Speed, now, 5f * Time.deltaTime);
            }
            if (d != null && !d.Equipped && HUDManager.Instance != null && HUDManager.Instance.weightCounter != null)
            {
                d.Equipped = true;
                Equip(v);
            }
            bool orbit = StartOfRound.Instance.inShipPhase && v.magnetedToShip;
            if (d != null && Net.Active && Net.IsHost) Cargo(v, d, orbit);
            bool engine = orbit && Cfg.CruiserMuteEngine.Value, radio = orbit && Cfg.CruiserMuteRadio.Value;
            v.engineAudio1.mute = engine;
            v.engineAudio2.mute = engine;
            v.radioAudio.mute = radio;
            v.radioInterference.mute = radio;
        }

        /// <summary>Once per orbit, so the car can be loaded again before landing.</summary>
        private static void Cargo(VehicleController v, Data d, bool orbit)
        {
            if (!orbit) { d.Orbit = 0f; d.Unloaded = false; return; }
            if (d.Unloaded || !Cfg.CruiserUnload.Value) return;
            d.Orbit += Time.deltaTime;
            if (d.Orbit < 3f) return; // everything has settled, also after loading a save
            d.Unloaded = true;
            CruiserDrive.Unload(v);
        }

        /// <summary>The Cruiser the local player sits in.</summary>
        internal static VehicleController Current(PlayerControllerB p)
        {
            if (p == null || !p.inVehicleAnimation) return null;
            foreach (VehicleController v in cars.Keys)
                if (v != null && (v.localPlayerInControl || v.localPlayerInPassengerSeat)) return v;
            return null;
        }

        /// <summary>In m/s.</summary>
        internal static float SpeedOf(VehicleController v)
        {
            Data d;
            return cars.TryGetValue(v, out d) && !v.magnetedToShip ? d.Speed : 0f;
        }
    }
}
