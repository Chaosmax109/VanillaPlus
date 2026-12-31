using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>W/S with automatic gears, cruise control, and moving the cargo into the ship.</summary>
    internal static class CruiserDrive
    {
        private const float Rolling = 1.2f; // m/s; above this the opposite key brakes first
        private const float MaxReverse = 11f; // 40 km/h, the engine would reach 180 backwards
        private static VehicleController cruising;
        private static float cruise; // m/s

        /// <summary>Set speed in m/s, 0 = off.</summary>
        internal static float Cruise(VehicleController v) { return v != null && v == cruising ? cruise : 0f; }

        internal static float Forward(VehicleController v)
        {
            return Vector3.Dot(v.mainRigidbody.velocity, v.transform.forward);
        }

        // Runs only for the driver while the engine is on.
        [HarmonyPatch(typeof(VehicleController), "GetVehicleInput"), HarmonyPostfix]
        private static void Pedals(VehicleController __instance)
        {
            VehicleController v = __instance;
            if (!v.localPlayerInControl) return;
            float y = v.moveInputVector.y, speed = Forward(v);
            bool w = y > 0.1f, s = y < -0.1f;
            if (Cfg.CruiserAuto.Value)
            {
                if (w)
                {
                    v.brakePedalPressed = speed < -Rolling;
                    v.drivePedalPressed = !v.brakePedalPressed;
                    if (v.drivePedalPressed) Shift(v, CarGearShift.Drive);
                }
                else if (s)
                {
                    v.brakePedalPressed = speed > Rolling;
                    if (!v.brakePedalPressed) Shift(v, CarGearShift.Reverse);
                    v.drivePedalPressed = !v.brakePedalPressed && speed > -MaxReverse;
                }
            }

            if (cruising != v) return;
            if (s || v.gear != CarGearShift.Drive) { cruising = null; return; }
            if (w) return;
            v.drivePedalPressed = speed < cruise;
            v.brakePedalPressed = speed > cruise + 2.5f; // downhill
        }

        private static void Shift(VehicleController v, CarGearShift gear)
        {
            if (v.gear == gear) return;
            v.ShiftToGearAndSync((int)gear);
            v.switchGearsBoostEnabled = false; // the push for shifting by hand, would come with every start
        }

        [HarmonyPatch(typeof(VehicleController), "DisableControl"), HarmonyPrefix]
        private static void Leaving(VehicleController __instance)
        {
            if (cruising == __instance) cruising = null;
        }

        // Before the game takes away control: DisableControl is too late to shift.
        [HarmonyPatch(typeof(VehicleController), "LoseControlOfVehicle"), HarmonyPrefix]
        private static void Parking(VehicleController __instance)
        {
            VehicleController v = __instance;
            // Automatic gears also park, the car would roll away otherwise.
            if (Cfg.CruiserAuto.Value && v.localPlayerInControl && v.IsSpawned && v.gameObject.activeInHierarchy
                && v.gear != CarGearShift.Park && Mathf.Abs(Forward(v)) < 4f) Shift(v, CarGearShift.Park);
        }

        internal static void Tick(PlayerControllerB p)
        {
            if (!Plugin.Cruiser) return;
            VehicleController v = BetterCruiser.Current(p);
            if (v == null) return;
            if (SlotHotkeys.Pressed(Cfg.CruiserMapKey.Value)) Cfg.CruiserMap.Value = !Cfg.CruiserMap.Value;
            if (v.localPlayerInControl && v.gear != CarGearShift.Park && SlotHotkeys.Pressed(Cfg.CruiserParkKey.Value))
            {
                if (Mathf.Abs(Forward(v)) > 6f) Hud.Flash("Too fast to park", 1.5f);
                else
                {
                    cruising = null;
                    Shift(v, CarGearShift.Park);
                    Hud.Flash("Parked", 1.5f);
                }
            }
            if (!v.localPlayerInControl || !v.ignitionStarted || !SlotHotkeys.Pressed(Cfg.CruiserCruiseKey.Value)) return;
            if (cruising == v) { cruising = null; Hud.Flash("Cruise control off", 1.5f); return; }
            float speed = Forward(v);
            if (v.gear != CarGearShift.Drive || speed < 2f) { Hud.Flash("Drive forward to use cruise control", 2f); return; }
            cruising = v;
            cruise = speed;
            Hud.Flash("Cruise control " + Mathf.RoundToInt(speed * 3.6f) + " km/h", 1.5f);
        }

        // ---------------------------------------------------------------- cargo

        /// <summary>
        /// Vanilla counts cargo as collected, but leaves it in the car, where it is lost with the next landing.
        /// The host picks places in the self sorting closet or on the ship's floor and tells everybody.
        /// </summary>
        internal static void Unload(VehicleController v)
        {
            List<GrabbableObject> cargo = v.GetComponentsInChildren<GrabbableObject>().Where(delegate(GrabbableObject g)
            {
                return g.IsSpawned && !g.isHeld && !g.isHeldByEnemy && !g.deactivated && g.itemProperties != null
                    && !(g is ClipboardItem) && !(g is RagdollGrabbableObject) && g.transform.parent == v.transform;
            }).ToList();
            if (cargo.Count == 0) return;
            List<Vector3> free = FreeFloor();
            Vector3? box = Cfg.CruiserToCloset.Value ? SmartStorage.BoxInShip() : null;
            if (free.Count == 0 && box == null) { Plugin.Log.LogWarning("Cruiser cargo: no free floor in the ship."); return; }
            string msg = "";
            for (int i = 0; i < cargo.Count; i++)
            {
                Vector3 at = box.HasValue && (free.Count == 0 || SmartStorage.Allowed(cargo[i])) ? box.Value
                    : free[i % free.Count] + Vector3.up * cargo[i].itemProperties.verticalOffset;
                msg += (i == 0 ? "" : "|") + cargo[i].NetworkObjectId + "|" + Net.Str(at);
            }
            Net.Share("M" + msg);
            Receive(msg.Split(new[] { '|' }));
            if (box.HasValue) SmartStorage.StoreAll(cargo, delegate(int i) { return free.Count == 0 ? (Vector3?)null : free[i % free.Count]; });
        }

        internal static void Receive(string[] p)
        {
            int count = 0, value = 0;
            for (int i = 0; i + 3 < p.Length; i += 4)
            {
                NetworkObject o;
                if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(ulong.Parse(p[i]), out o)) continue;
                GrabbableObject g = o.GetComponent<GrabbableObject>();
                if (g == null || g.isHeld) continue;
                Place(g, Net.Vec(p, i + 1));
                count++;
                if (g.itemProperties.isScrap) value += g.scrapValue;
            }
            if (count > 0) Hud.Flash(count + (count == 1 ? " item" : " items") + " moved from the Cruiser into the ship" + (value > 0 ? " ($" + value + ")" : ""), 5f);
        }

        private static void Place(GrabbableObject g, Vector3 at)
        {
            StartOfRound sor = StartOfRound.Instance;
            g.parentObject = null;
            g.transform.SetParent(sor.elevatorTransform, true);
            g.transform.localScale = g.originalScale;
            g.transform.localPosition = g.startFallingPosition = g.targetFloorPosition = at;
            g.fallTime = 1.1f; // already landed, the game then only turns it into its resting pose
            g.hasHitGround = true;
            g.reachedFloorTarget = false;
            GameNetworkManager.Instance.localPlayerController.SetItemInElevator(true, true, g);
        }

        /// <summary>Free spots in the ship, along the wall first.</summary>
        private static List<Vector3> FreeFloor()
        {
            List<Vector3> free = new List<Vector3>();
            Transform ship = StartOfRound.Instance.elevatorTransform;
            for (float z = -8.5f; z <= -5.9f; z += 0.52f)
                for (float x = -3f; x <= 5.5f; x += 0.5f)
                {
                    RaycastHit hit;
                    if (!Physics.Raycast(ship.TransformPoint(new Vector3(x, 2.4f, z)), Vector3.down, out hit, 6f, 268437761, QueryTriggerInteraction.Ignore)) continue;
                    Vector3 at = ship.InverseTransformPoint(hit.point);
                    // Layer 26: the space taken by furniture.
                    if (Mathf.Abs(at.y) > 0.3f || Physics.CheckSphere(hit.point + Vector3.up * 0.35f, 0.22f, 1 << 26, QueryTriggerInteraction.Collide)) continue;
                    free.Add(at);
                }
            return free;
        }
    }
}
