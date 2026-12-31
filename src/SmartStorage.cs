using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>
    /// The ship's closet sorts itself: an item put into the box on its side flies to the place of its kind.
    /// Items stay real items (battery, shells and value are kept). The host decides the places, everybody
    /// holds the same list "item -> place" and moves the items there on their own.
    /// </summary>
    internal static class SmartStorage
    {
        private const int Columns = 6, Rows = 2, Shelves = 4;
        private const string SaveKey = "VPS_Storage";

        // Closet space: x to the left/right (0 = right wall), y to the front, z up.
        private static readonly float[] shelfZ = { 0.40f, 1.10f, 1.59f, 2.27f }, shelfHeight = { 0.60f, 0.40f, 0.58f, 0.42f };
        private static readonly int[] toolOrder = { 2, 1, 3, 0 }, scrapOrder = { 0, 3, 1, 2 };
        private static readonly Vector3 drop = new Vector3(0.22f, 0.5f, 1.1f); // also how the host recognises "put into the box"

        private sealed class Entry
        {
            internal ulong Id;
            internal int Place, Copy;
            internal bool Quiet, Settled;
            internal float Age, Move = -1f;
            internal GrabbableObject Item;
            internal Vector3 FromPos, ToPos, FromScale, ToScale;
            internal Quaternion FromRot, ToRot;
        }

        private static readonly Dictionary<ulong, Entry> stored = new Dictionary<ulong, Entry>();
        private static readonly List<ulong> gone = new List<ulong>();
        private static Transform closet;
        private static Collider box;
        private static int aimedFrame = -1;
        private static bool aimedBox;

        private static bool On { get { return Net.Active && Cfg.Storage.Value; } }

        internal static void Reset()
        {
            stored.Clear();
            closet = null;
            box = null;
        }

        // ---------------------------------------------------------------- the box

        private static void FindCloset()
        {
            foreach (PlaceableObjectsSurface s in UnityEngine.Object.FindObjectsOfType<PlaceableObjectsSurface>())
                if (s.parentTo != null && s.parentTo.name.StartsWith("StorageCloset")) { closet = s.parentTo.transform; break; }
            if (closet == null) return;
            if (Cfg.StorageDoors.Value) RemoveDoors();

            Material like = closet.GetComponent<MeshRenderer>().sharedMaterial;
            Material dark = new Material(like) { name = "VPS_StorageDark" };
            dark.SetTexture("_BaseColorMap", null);
            dark.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.055f));
            GameObject root = new GameObject("VPS_SortBox");
            root.transform.SetParent(closet, false);
            float w = 0.4f, d = 0.5f, h = 0.36f, t = 0.02f;
            root.transform.localPosition = new Vector3(Cfg.StorageLeft.Value ? -2.222f - w / 2f : w / 2f, drop.y, 0.85f);
            Panel(root, like, new Vector3(0f, 0f, t / 2f), new Vector3(w, d, t));
            Panel(root, like, new Vector3(-w / 2f + t / 2f, 0f, h / 2f), new Vector3(t, d, h));
            Panel(root, like, new Vector3(w / 2f - t / 2f, 0f, h / 2f), new Vector3(t, d, h));
            Panel(root, like, new Vector3(0f, -d / 2f + t / 2f, h / 2f), new Vector3(w, t, h));
            Panel(root, like, new Vector3(0f, d / 2f - t / 2f, h / 2f), new Vector3(w, t, h));
            Panel(root, dark, new Vector3(0f, 0f, h * 0.7f), new Vector3(w - 2f * t, d - 2f * t, 0.01f)); // the dark opening

            GameObject touch = new GameObject("VPS_SortBoxTouch") { layer = 9 };
            touch.transform.SetParent(root.transform, false);
            touch.transform.localPosition = new Vector3(0f, 0f, h / 2f + 0.05f);
            BoxCollider c = touch.AddComponent<BoxCollider>();
            c.isTrigger = true;
            c.size = new Vector3(w + 0.04f, d + 0.04f, h + 0.14f);
            box = c;
        }

        /// <summary>Hidden instead of deleted: the game still talks to the doors, for example after being fired.</summary>
        private static void RemoveDoors()
        {
            foreach (AnimatedObjectTrigger a in closet.GetComponentsInChildren<AnimatedObjectTrigger>(true))
            {
                foreach (Collider c in a.GetComponents<Collider>()) c.enabled = false;
                Transform door = a.transform.parent != closet ? a.transform.parent : a.transform;
                foreach (Renderer r in door.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }
        }

        private static void Panel(GameObject root, Material m, Vector3 at, Vector3 size)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.name = "VPS_SortBoxPanel";
            g.transform.SetParent(root.transform, false);
            g.transform.localPosition = at;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        // ---------------------------------------------------------------- player

        [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger"), HarmonyPostfix]
        private static void Hover(PlayerControllerB __instance)
        {
            if (!On || box == null || __instance.isGrabbingObjectAnimation || __instance.inSpecialMenu || __instance.quickMenuManager.isMenuOpen) return;
            if (!InReach(__instance)) return;
            RaycastHit hit; // the game's own result is already overwritten by its search for player names
            if (!Physics.Raycast(__instance.interactRay, out hit, __instance.grabDistance, __instance.interactableObjectsMask)) return;
            Collider c = hit.collider;
            if (c != box && !c.transform.IsChildOf(closet)) return;
            GrabbableObject g = c.GetComponent<GrabbableObject>();
            if (g != null && !stored.ContainsKey(g.NetworkObjectId)) return; // put there by hand in an older save, still grabbed by hand
            aimedFrame = Time.frameCount;
            aimedBox = c == box && __instance.isHoldingObject;
            string problem = aimedBox ? Problem(__instance) : null;
            __instance.cursorTip.text = problem ?? (aimedBox ? "Sort into closet : [E]" : "Open storage : [E]");
            __instance.cursorIcon.enabled = problem == null;
            __instance.cursorIcon.sprite = __instance.grabItemIcon;
        }

        internal static bool InReach(PlayerControllerB p)
        {
            return On && closet != null && (p.transform.position - closet.TransformPoint(new Vector3(-1.1f, 0.5f, 0f))).sqrMagnitude < 25f;
        }

        private static string Problem(PlayerControllerB p)
        {
            GrabbableObject g = p.currentlyHeldObjectServer;
            if (!p.isHoldingObject || g == null) return "Nothing in hand";
            if (!Allowed(g)) return "Cannot be stored here";
            int place, copy;
            return Find(g.itemProperties, out place, out copy) ? null : "Closet is full";
        }

        internal static bool Allowed(GrabbableObject g)
        {
            if (g.itemProperties == null || g.deactivated || g is ClipboardItem || g is RagdollGrabbableObject || g is CaveDwellerPhysicsProp) return false;
            return !g.itemProperties.isScrap || Cfg.StorageScrap.Value;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Interact_performed"), HarmonyPrefix]
        private static bool Use(PlayerControllerB __instance)
        {
            if (!On || box == null || __instance != GameNetworkManager.Instance.localPlayerController || Time.frameCount - aimedFrame > 1) return true;
            if (__instance.isPlayerDead || __instance.isTypingChat || __instance.inTerminalMenu || __instance.inSpecialInteractAnimation
                || __instance.isGrabbingObjectAnimation || __instance.quickMenuManager.isMenuOpen || __instance.inSpecialMenu) return true;
            if (!aimedBox) ConfigMenu.OpenStorage(__instance);
            else if (Problem(__instance) == null) Put(__instance);
            return false;
        }

        private static void Put(PlayerControllerB p)
        {
            p.DiscardHeldObject(true, closet.GetComponent<NetworkObject>(), drop, false);
        }

        // The mouse wheel scrolls the list, not the hotbar behind it.
        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool Scroll() { return !ConfigMenu.StorageOpen; }

        // ---------------------------------------------------------------- menu

        internal static string PutProblem(PlayerControllerB p) { return p.isGrabbingObjectAnimation ? "Busy" : Problem(p); }

        internal static void PutHeld()
        {
            PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
            if (InReach(p) && PutProblem(p) == null) Put(p);
        }

        private static IEnumerable<GrabbableObject> Ready()
        {
            return stored.Values.Where(delegate(Entry e) { return e.Settled && e.Item != null; }).Select(delegate(Entry e) { return e.Item; });
        }

        internal static List<KeyValuePair<Item, int>> Contents()
        {
            return Ready().GroupBy(delegate(GrabbableObject g) { return g.itemProperties; })
                .Select(delegate(IGrouping<Item, GrabbableObject> g) { return new KeyValuePair<Item, int>(g.Key, g.Count()); }).ToList();
        }

        internal static int Value() { return Ready().Where(delegate(GrabbableObject g) { return g.itemProperties.isScrap; }).Sum(delegate(GrabbableObject g) { return g.scrapValue; }); }

        /// <summary>Puts one item of this kind into the player's hand, the newest first.</summary>
        internal static void Take(Item kind)
        {
            PlayerControllerB p = GameNetworkManager.Instance.localPlayerController;
            if (!InReach(p) || p.isPlayerDead || p.isGrabbingObjectAnimation || p.inSpecialInteractAnimation || p.activatingItem || p.waitingToDropItem || p.throwingObject) return;
            Entry e = stored.Values.Where(delegate(Entry o) { return o.Settled && o.Item != null && o.Item.itemProperties == kind; })
                .OrderByDescending(delegate(Entry o) { return o.Copy; }).FirstOrDefault();
            if (e == null) return;
            if (p.twoHanded) { ConfigMenu.StorageMessage("Hands full"); return; }
            if (!GameNetworkManager.Instance.gameHasStarted && !kind.canBeGrabbedBeforeGameStart && !Cfg.PreStartGrab.Value) { ConfigMenu.StorageMessage("Cannot hold until ship has landed"); return; }
            if (p.FirstEmptyItemSlot(e.Item) == -1) { ConfigMenu.StorageMessage("Inventory full"); return; }
            Grab(p, e.Item);
            if (kind.twoHanded) ConfigMenu.CloseStorage();
        }

        /// <summary>What the game does when E is pressed on an item (BeginGrabObject), without having to look at it.</summary>
        private static void Grab(PlayerControllerB p, GrabbableObject g)
        {
            if (g.isHeld || g.isPocketed || !g.IsSpawned || !g.grabbable) return;
            p.currentlyGrabbingObject = g;
            p.grabInvalidated = false;
            g.InteractItem();
            p.playerBodyAnimator.SetBool("GrabInvalidated", false);
            p.playerBodyAnimator.SetBool("GrabValidated", false);
            p.playerBodyAnimator.SetBool("cancelHolding", false);
            p.playerBodyAnimator.ResetTrigger("Throw");
            p.SetSpecialGrabAnimationBool(true, null);
            p.isGrabbingObjectAnimation = true;
            p.twoHanded = g.itemProperties.twoHanded;
            p.carryWeight = Mathf.Clamp(p.carryWeight + (g.itemProperties.weight - 1f), 1f, 10f);
            StartOfRound.Instance.SendChangedWeightEvent();
            p.grabObjectAnimationTime = g.itemProperties.grabAnimationTime > 0f ? g.itemProperties.grabAnimationTime : 0.4f;
            p.GrabObjectServerRpc(g.NetworkObject);
            if (p.grabObjectCoroutine != null) p.StopCoroutine(p.grabObjectCoroutine);
            p.grabObjectCoroutine = p.StartCoroutine(p.GrabObject());
        }

        // ---------------------------------------------------------------- places (host)

        /// <summary>The place of this kind, or the first free one. Tools start at eye level, scrap at the bottom.</summary>
        private static bool Find(Item kind, out int place, out int copy)
        {
            place = -1;
            copy = 0;
            HashSet<int> used = new HashSet<int>(), copies = new HashSet<int>();
            foreach (Entry e in stored.Values)
            {
                used.Add(e.Place);
                if (Kind(e) != kind) continue;
                place = e.Place;
                copies.Add(e.Copy);
            }
            if (place >= 0)
            {
                while (copies.Contains(copy)) copy++;
                return true;
            }
            int[] order = kind.isScrap ? scrapOrder : toolOrder;
            for (int row = 0; row < Rows; row++)
                foreach (int shelf in order)
                    for (int col = 0; col < Columns; col++)
                    {
                        int i = (shelf * Rows + row) * Columns + col;
                        if (used.Contains(i)) continue;
                        place = i;
                        return true;
                    }
            return false;
        }

        private static Item Kind(Entry e)
        {
            if (e.Item == null) e.Item = Spawned(e.Id);
            return e.Item != null ? e.Item.itemProperties : null;
        }

        private static GrabbableObject Spawned(ulong id)
        {
            NetworkObject o;
            return NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out o) ? o.GetComponent<GrabbableObject>() : null;
        }

        // Runs for everybody when somebody puts an item onto furniture.
        [HarmonyPatch(typeof(PlayerControllerB), "PlaceGrabbableObject"), HarmonyPostfix]
        private static void Placed(Transform __0, Vector3 __1, GrabbableObject __3)
        {
            if (!On || !Net.IsHost || closet == null || __0 != closet || (__1 - drop).sqrMagnitude > 0.0001f || __3 == null || !Allowed(__3)) return;
            stored.Remove(__3.NetworkObjectId);
            int place, copy;
            if (!Find(__3.itemProperties, out place, out copy))
            {
                // Two players took the last place at once: leave it on the ship's floor.
                Plugin.Log.LogInfo("Storage: full, " + __3.itemProperties.itemName + " stays in the box.");
                return;
            }
            Entry e = new Entry { Id = __3.NetworkObjectId, Place = place, Copy = copy };
            stored[e.Id] = e;
            Net.Share("B" + Line(e));
        }

        /// <summary>Where the box is, for items that go into the closet without a player. Null = no closet to sort into.</summary>
        internal static Vector3? BoxInShip()
        {
            if (!On || closet == null || !closet.gameObject.activeInHierarchy) return null;
            return StartOfRound.Instance.elevatorTransform.InverseTransformPoint(closet.TransformPoint(drop));
        }

        /// <summary>Host: sorts these items in at once; what does not fit goes to its place on the floor.</summary>
        internal static void StoreAll(List<GrabbableObject> items, Func<int, Vector3?> floor)
        {
            List<string> lines = new List<string>();
            List<string> rest = new List<string>();
            for (int i = 0; i < items.Count; i++)
            {
                GrabbableObject g = items[i];
                if (!Allowed(g)) continue; // already on the floor
                stored.Remove(g.NetworkObjectId);
                int place, copy;
                if (!Find(g.itemProperties, out place, out copy))
                {
                    Vector3? at = floor(i);
                    if (at.HasValue) rest.Add(g.NetworkObjectId + "|" + Net.Str(at.Value + Vector3.up * g.itemProperties.verticalOffset));
                    continue;
                }
                Entry e = new Entry { Id = g.NetworkObjectId, Place = place, Copy = copy, Quiet = true };
                stored[e.Id] = e;
                lines.Add(Line(e));
            }
            if (lines.Count > 0) Net.Share("B" + string.Join("|", lines.ToArray()));
            if (rest.Count == 0) return;
            string msg = string.Join("|", rest.ToArray());
            Net.Share("M" + msg);
            CruiserDrive.Receive(msg.Split(new[] { '|' }));
        }

        private static string Line(Entry e) { return e.Id + "|" + e.Place + "|" + e.Copy + "|" + (e.Quiet ? "1" : "0"); }

        /// <summary>Everything stored, for somebody who just joined.</summary>
        internal static string ForNewClient()
        {
            if (!On || stored.Count == 0) return null;
            return string.Join("|", stored.Values.Select(delegate(Entry e) { return e.Id + "|" + e.Place + "|" + e.Copy + "|1"; }).ToArray());
        }

        internal static void Receive(string[] p)
        {
            for (int i = 0; i + 3 < p.Length; i += 4)
            {
                Entry e = new Entry { Id = ulong.Parse(p[i]), Place = int.Parse(p[i + 1]), Copy = int.Parse(p[i + 2]), Quiet = p[i + 3] == "1" };
                if (e.Place >= 0 && e.Place < Shelves * Rows * Columns) stored[e.Id] = e;
            }
        }

        // ---------------------------------------------------------------- moving the items (everybody)

        [HarmonyPatch(typeof(HUDManager), "Update"), HarmonyPostfix]
        private static void Tick()
        {
            if (!On || StartOfRound.Instance == null) return;
            if (closet == null) FindCloset();
            if (closet == null || stored.Count == 0) return;
            foreach (Entry e in stored.Values)
            {
                try { if (!Keep(e)) gone.Add(e.Id); }
                catch (Exception x) { gone.Add(e.Id); Plugin.Log.LogError("Storage: " + x); }
            }
            foreach (ulong id in gone) stored.Remove(id);
            gone.Clear();
        }

        private static bool Keep(Entry e)
        {
            e.Age += Time.deltaTime;
            if (e.Item == null) e.Item = Spawned(e.Id);
            GrabbableObject g = e.Item;
            if (g == null) return !e.Settled && e.Age < 10f; // sold, lost or not here yet
            bool held = g.isHeld || g.heldByPlayerOnServer || g.isHeldByEnemy || g.parentObject != null;
            if (!e.Settled)
            {
                // The list and the game's own messages arrive in any order.
                if (held) return e.Age < 10f;
                if (g.transform.parent != closet)
                {
                    if (!e.Quiet && e.Age < 2f) return true;
                    g.transform.SetParent(closet, true);
                }
                Begin(e);
                return true;
            }
            if (held || g.transform.parent != closet)
            {
                g.transform.localScale = g.originalScale;
                return false;
            }
            if (e.Move >= 0f)
            {
                e.Move = Mathf.Min(1f, e.Move + Time.deltaTime / 0.4f);
                float k = Mathf.SmoothStep(0f, 1f, e.Move);
                g.transform.localPosition = Vector3.Lerp(e.FromPos, e.ToPos, k);
                g.transform.localRotation = Quaternion.Slerp(e.FromRot, e.ToRot, k);
                g.transform.localScale = Vector3.Lerp(e.FromScale, e.ToScale, k);
                if (e.Move >= 1f)
                {
                    e.Move = -1f;
                    if (!e.Quiet) g.PlayDropSFX();
                }
            }
            return true;
        }

        private static void Begin(Entry e)
        {
            GrabbableObject g = e.Item;
            Transform t = g.transform;
            // Somebody who joined late got the item in its small size.
            if (g.itemProperties.spawnPrefab != null) g.originalScale = g.itemProperties.spawnPrefab.transform.localScale;
            e.FromPos = e.Quiet || !Cfg.StorageLeft.Value ? t.localPosition : new Vector3(-2.222f - drop.x, drop.y, drop.z);
            e.FromRot = t.localRotation;
            e.FromScale = g.originalScale;

            int shelf = e.Place / (Rows * Columns), row = e.Place / Columns % Rows, col = e.Place % Columns;
            Vector3 size = new Vector3(0.25f, 0.29f, shelfHeight[shelf] - 0.04f);
            int step = Mathf.Min(e.Copy, 3);
            Vector3 foot = new Vector3(-1.86f + col * 0.29f + step * 0.012f, (row == 0 ? 0.62f : 0.30f) - step * 0.025f, shelfZ[shelf]);

            // Resting pose of the game, turned to the front of the closet, the longer side into the depth.
            Vector3 front = closet.TransformDirection(Vector3.up), rest = g.itemProperties.restingRotation;
            float yaw = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg + g.itemProperties.floorYOffset + 90f;
            t.localScale = g.originalScale;
            t.localPosition = foot;
            t.rotation = Quaternion.Euler(rest.x, yaw, rest.z);
            Bounds b = Measure(g);
            if (b.size.x > b.size.y * 1.15f)
            {
                t.rotation = Quaternion.Euler(rest.x, yaw + 90f, rest.z);
                b = Measure(g);
            }
            float f = Mathf.Min(1f, Mathf.Min(size.x / Mathf.Max(0.01f, b.size.x), Mathf.Min(size.y / Mathf.Max(0.01f, b.size.y), size.z / Mathf.Max(0.01f, b.size.z))));
            Vector3 middle = new Vector3(b.center.x, b.center.y, b.min.z) - foot; // from the pivot to the middle of the underside
            e.ToScale = g.originalScale * f;
            e.ToPos = foot - middle * f;
            e.ToRot = t.localRotation;

            // For the game the item already lies where it belongs.
            g.startFallingPosition = g.targetFloorPosition = e.ToPos;
            g.fallTime = 1.1f;
            g.hasHitGround = g.reachedFloorTarget = true;
            g.isInElevator = g.isInShipRoom = true;
            e.Settled = true;
            e.Move = e.Quiet ? 1f : 0f;
            t.localPosition = e.FromPos;
            t.localRotation = e.FromRot;
        }

        /// <summary>What is visible of an item, in closet space.</summary>
        private static Bounds Measure(GrabbableObject g)
        {
            Bounds all = new Bounds(g.transform.localPosition, Vector3.zero);
            bool any = false;
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || r.gameObject.layer == 14 || r.gameObject.layer == 22 || r.GetComponent<TMPro.TMP_Text>() != null) continue;
                Bounds local = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    c = closet.InverseTransformPoint(r.transform.TransformPoint(c));
                    if (any) all.Encapsulate(c);
                    else { all = new Bounds(c, Vector3.zero); any = true; }
                }
            }
            if (!any) all = new Bounds(g.transform.localPosition, Vector3.one * 0.2f);
            return all;
        }

        // ---------------------------------------------------------------- save file (host)

        [HarmonyPatch(typeof(GameNetworkManager), "SaveItemsInShip"), HarmonyPostfix]
        private static void Save(GameNetworkManager __instance)
        {
            StartOfRound s = StartOfRound.Instance;
            if (!Net.IsHost || s == null || s.isChallengeFile) return;
            List<string> all = new List<string>();
            foreach (Entry e in stored.Values)
                if (e.Settled && e.Item != null)
                    all.Add(s.allItemsList.itemsList.IndexOf(e.Item.itemProperties) + ";" + Net.Str(e.Item.transform.position).Replace('|', ';') + ";" + e.Place + ";" + e.Copy);
            ES3.Save<string>(SaveKey, string.Join("|", all.ToArray()), __instance.currentSaveFileName);
        }

        // The game puts every item back where it was; ours are found again by kind and position.
        [HarmonyPatch(typeof(StartOfRound), "LoadShipGrabbableItems"), HarmonyPostfix]
        private static void Load(StartOfRound __instance)
        {
            try
            {
                stored.Clear();
                string data = ES3.Load<string>(SaveKey, GameNetworkManager.Instance.currentSaveFileName, "");
                if (string.IsNullOrEmpty(data) || !Cfg.Storage.Value) return;
                List<GrabbableObject> items = UnityEngine.Object.FindObjectsOfType<GrabbableObject>().ToList();
                foreach (string line in data.Split(new[] { '|' }))
                {
                    string[] p = line.Split(new[] { ';' });
                    int kind = int.Parse(p[0]);
                    Vector3 at = Net.Vec(p, 1);
                    GrabbableObject g = items.FirstOrDefault(delegate(GrabbableObject i)
                    {
                        return i.IsSpawned && __instance.allItemsList.itemsList.IndexOf(i.itemProperties) == kind && (i.transform.position - at).sqrMagnitude < 0.0025f;
                    });
                    if (g == null) continue;
                    items.Remove(g);
                    stored[g.NetworkObjectId] = new Entry { Id = g.NetworkObjectId, Place = int.Parse(p[4]), Copy = int.Parse(p[5]), Quiet = true };
                }
                Plugin.Log.LogInfo("Storage: " + stored.Count + " items sorted in again.");
            }
            catch (Exception e) { Plugin.Log.LogError("Storage: " + e); }
        }
    }
}
