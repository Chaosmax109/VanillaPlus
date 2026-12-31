# VanillaPlus

One Vanilla+ mod instead of many single ones. **Every player in the lobby needs the mod.**
Gameplay settings come from the host automatically. If the host does not have the mod, the
gameplay features switch themselves off for you.

| Feature | What it does |
|---|---|
| Reserved slots | Separate slots for flashlight, walkie-talkie, spray paint, weapon, ammo and keys |
| Spray paint | 10x capacity, quieter and less frequent shaking, 16 colours with a colour wheel, a faint spot shows where the paint lands, change the size, erase paint |
| Dropship | Arrives after 10 s, leaves 3 s after it was opened, takes late orders along |
| Teleporters | Adjustable cooldowns, tools stay in your inventory when you are teleported |
| Kits | Several items at once for less: `kit` shows the list, `buy kit 2` orders two, `buy kit all` one per player. Contents, name and discount are adjustable (`15. Kits`) |
| Suit menu | E at the suits opens a menu with pictures and a preview, tabs by mod or author, and favourites (`16. Suits`) |
| Shotgun | Shells in the terminal: `buy shells`. Shows the loaded shells `[ O / O ]` and the safety in colour. The shotgun can be sold with `buy shotgun`, off by default (`9. Shotgun`) |
| Ship loot | Scanning in the ship shows loot (ship / moon), planet, weather, quota, expected profit and deadline below the scan total |
| Player list | `L` shows everybody in the lobby. Each player can pick one of 16 colours, no colour twice, or stay without one. It is used for the name above the head, the dot on the ship's monitor, spray cans you pick up and coloured footprints outside the ship, so you can tell who went where (`18. Players`) |
| More players | Up to 16 players per lobby, 8 by default. The host sets it with `Max players` before hosting (`18. Players`) |
| Late join | Friends can still join in orbit after the first landing. The lobby is locked while landing and on a moon |
| Pre start | Items can be picked up before the first landing. 60 extra start credits for every additional player, adjustable (`10. Pre Start`) |
| Self sorting storage | A box at the closet: put items in and they sort themselves. E at the closet opens a menu to take them out (`12. Self Sorting Storage`) |
| Regeneration | Health slowly comes back, faster in the ship than elsewhere (`13. Regeneration`) |
| Terminal | `n` = next player on the monitor, `tp` = teleporter, `intp` = inverse teleporter. `transmit` takes long messages (up to 1000 characters) and special characters (`14. Terminal`) |
| Fixes | The butler's hornets can no longer open closed doors (`11. Fixes`) |
| Performance report | The notes say how somebody died, for example "Strangled by Bracken." The other notes are based on real values and show the number |
| Mod config | Change the settings of all your mods in the main menu (below "Settings") |
| Health | Your health as a number next to the body icon |
| Cruiser | 1.5x health, parks parallel at the magnet, magnet lever at the front next to the ladder, speedometer, screen with an outside view, storage light, silent in orbit |

## Keys

| Key | Action |
|---|---|
| Hold left Alt | In the extra slots until you let go. The mouse wheel switches between them |
| Right Alt (Alt Gr) | Stay in the extra slots, the mouse wheel switches between them. Press again to go back |
| Slot keys (not bound) | Tap = select the slot, again = back. Hold = only until you let go |
| Mouse wheel (after a slot key) | Back to the normal hotbar |
| F | Flashlight on/off, also while it is pocketed |
| Hold X | Talk through the walkie-talkie, also while it is pocketed |
| Hold C with spray paint | Colour wheel: point at a colour with the mouse and let go. The mouse wheel changes the size |
| Q / E with spray paint | Shake / next colour |
| Right / left arrow with spray paint | Next / previous colour |
| Colour keys with spray paint (not bound) | Switch straight to one of the 16 colours |
| Page up / page down with spray paint | Size |
| Hold V with spray paint | Erase paint |
| L | Player list and your colour |
| R with the shotgun | Open it and see how many shells are loaded |

All keys except Q and E can be changed in the game under Settings > Change keybinds, at the very
bottom in the section "VANILLA PLUS" (Delete = no key).

`Spray volume` and `Shake volume` in the config set how loud spraying and shaking are (0 = silent).
`Disable shaking` turns shaking off for everybody (host).

## Driving the Cruiser

- **W** drives forward, **S** brakes and then reverses (up to about 40 km/h). The gears shift by themselves, and the Cruiser parks when you get out.
- **C** holds the current speed (cruise control). S or C again switches it off.
- **M** switches the screen in the dashboard on and off. It shows the Cruiser from behind.
- **P** puts the Cruiser into park.
- If the Cruiser hangs on the magnet, its cargo is moved into the self sorting closet about 3 seconds after you reach orbit. What does not fit is put on the floor.

## Settings

`BepInEx/config/vanillaplus.suite.cfg`, in the mod manager under "Config editor", or in the game under
"Mod config" in the main menu. The settings of all your other mods are there too.
`[Host]` applies to everybody, `[Local]` only to you.

## Debug

Both are off by default and are switched on under `17. Debug`:

- `debug-credits` in the terminal gives the crew 10000 credits. Only the host can use it.
- `debug` in the terminal opens a menu: spawn items and enemies, hurt, heal or teleport players,
  credits, god mode. Only for players who switched it on themselves, and only if the host did too.

## Conflicts

If one of these mods is active, the matching part of VanillaPlus switches itself off (see the log):
ReservedItemSlotCore, BetterSprayPaint, FasterItemDropship, BetterBetterTeleporter,
BuyableShotgunShells, ShipLootPlus, HealthMetrics, Cruiser_Additions, LateCompany, SelfSortingStorage, MoreCompany.

## AI disclosure

This mod was generated with the help of AI: the code, the texts and the icon were made with Claude (Claude Code by Anthropic).
