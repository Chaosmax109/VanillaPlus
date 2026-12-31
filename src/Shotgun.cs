using System.Collections;
using GameNetcodeStuff;
using UnityEngine;

namespace VanillaPlus
{
    /// <summary>Loaded shells and safety, and a key to open the gun and look.</summary>
    internal static class Shotgun
    {
        private static ShotgunItem checking;

        internal static void Tick(PlayerControllerB p, bool keys)
        {
            ShotgunItem g = p.isPlayerDead ? null : p.currentlyHeldObjectServer as ShotgunItem;
            if (checking != null && !checking.isReloading) checking = null;
            if (g != null && keys && !g.isReloading && !p.isGrabbingObjectAnimation && !p.inSpecialInteractAnimation
                && SlotHotkeys.Pressed(Cfg.GunCheckKey.Value)) Check(g, p);
        }

        /// <summary>The lines below the control tips, null = none.</summary>
        internal static string Tips(PlayerControllerB p)
        {
            ShotgunItem g = p.currentlyHeldObjectServer as ShotgunItem;
            if (g == null || !Cfg.GunDisplay.Value) return null;
            const string full = "<color=#3DFF5A>O</color>", empty = "<color=#FF4A40>X</color>";
            return "Loaded : [ " + (g.shellsLoaded > 0 ? full : empty) + " | " + (g.shellsLoaded > 1 ? full : empty) + " ]\n"
                + (g.isReloading && checking != g ? "<color=#FFC93C>RELOADING</color>" : g.safetyOn ? "<color=#3DFF5A>SAFETY ON</color>" : "<color=#FF4A40>SAFETY OFF</color>")
                + (Cfg.GunCheckKey.Value == UnityEngine.InputSystem.Key.None ? "" : "\nCheck ammo : [" + KeybindMenu.KeyName(Cfg.GunCheckKey.Value) + "]");
        }

        internal static void Check(ShotgunItem g, PlayerControllerB p)
        {
            checking = g;
            // The game's own reload slot: putting the gun away stops it and resets everything.
            g.gunCoroutine = g.StartCoroutine(Look(g, p));
        }

        private static IEnumerator Look(ShotgunItem g, PlayerControllerB p)
        {
            g.isReloading = true; // no shooting or reloading meanwhile
            // The first half of the reload animation, closed again before the hand puts a shell in.
            string body = g.shellsLoaded > 0 ? "ReloadShotgun2" : "ReloadShotgun";
            g.shotgunShellLeft.enabled = g.shellsLoaded > 0;
            g.shotgunShellRight.enabled = g.shellsLoaded > 1;
            p.playerBodyAnimator.SetBool(body, true);
            yield return new WaitForSeconds(0.3f);
            g.gunAudio.PlayOneShot(g.gunReloadSFX);
            g.gunAnimator.SetBool("Reloading", true);
            yield return new WaitForSeconds(OpenTime);
            g.gunAudio.Stop();
            g.gunAudio.PlayOneShot(g.gunReloadFinishSFX);
            g.gunAnimator.SetBool("Reloading", false);
            p.playerBodyAnimator.SetBool(body, false);
            yield return new WaitForSeconds(0.3f);
            g.shotgunShellLeft.enabled = g.shotgunShellRight.enabled = true;
            g.isReloading = false;
        }

        internal static float OpenTime = 1.1f;
    }
}
