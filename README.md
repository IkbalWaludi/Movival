# Movival

> A 2D top-down roguelite survival game with resource management (hunger & thirst) for two characters at once: the player and their monkey companion.

Engine: Unity 6000.0.75f1 (URP 2D) | Platform: Windows PC

---

## Game Overview

Genre. Movival is a 2D top-down roguelite survival game. Every run is procedurally different (island shapes, crate contents, zombie counts, and special events), and you must balance the health, hunger, and thirst of both the player and the monkey. The test brief asks for a roguelike, and Movival meets every roguelike requirement (run-based structure, procedural variation, win/lose conditions, and a clean reset for a new run). However, I also implemented the brief's optional meta-progression layer stretch goal, which makes the game technically a roguelite: upgrades and levels reset every run, but a small amount of progress carries across runs: coins, Permanent Fruits, the furthest-stage record, and a run history log.

Core loop. A run consists of 4 consecutive stages. Each stage has one objective:

- Kill Count: defeat a set number of zombies, or
- Survive Time: stay alive for a set number of seconds / minutes.

The player travels from island to island (one island = one "room") through paths in four directions. Each island has zombies that chase the player and crates that contain food, drinks, power fruits, and coins.

Win / lose.

- Win: complete the 4th (final) stage.
- Lose: the player's health reaches zero (including from starvation or dehydration).
- After winning or losing, a run summary screen appears and you can immediately start a new run with a new seed.

The monkey companion. The player is accompanied by a monkey with its own health, hunger, and thirst. You have to decide when to work on the stage objective, when to look for food and drinks, and who eats or drinks first. You can let the monkey die, but if you keep it alive it is a big help in combat:

- Left Click: the player jumps to the nearest zombie and punches it.
- Right Click: the monkey jumps onto a zombie's head, deals small damage, and stuns it.
- Hitting a stunned zombie deals double damage (player + monkey combo).

Power Fruits. Special fruits that add effects to the player's or monkey's attacks:

- Electric Banana: lightning that chains between enemies.
- Fire Apple: burns enemies and leaves fire on the ground.
- Shadow Berry: a shadow that strikes from behind.

On the first island of every run there is guaranteed to be 1 Golden Crate (it gives bonus loot, including a chance at a power fruit). On other islands, Golden Crates appear with a small chance (5% by default).

Special Events. Starting from every 5th room, there is a random chance (starting at 50%, +50% for each failed roll, resetting to 50% when one triggers) for one of these events:

- Secret Shop: a ship on the water; press E to shop using coins (including buying Permanent Fruits).
- Giant Zombie: one giant zombie (with no regular zombies or crates in that room) that drops 20 crates when defeated.

Levels & Upgrades. Killing zombies gives EXP. Every time you level up, the game pauses and you choose 1 of 3 random upgrade cards (damage, cooldown, speed, range, max health, heal, and more) for the player or the monkey.

Playstyle variety. You can build the monkey, build the player, or both, so each run can feel different.

### Controls

- `WASD` / arrow keys: Move
- `Left Click`: Player jumps to and punches the zombie nearest to the cursor
- `Right Click`: Monkey jumps on a zombie's head and stuns it (manual)
- Auto Fight toggle (bottom right): The monkey automatically attacks the zombie nearest to the player
- `E`: Open a crate / open the Secret Shop ship
- `1` `2` `3` `4`: Use the item in a quickbar slot
- `Q`: Switch the quickbar target (Player / Monkey)
- `1` `2` `3` (on level up): Pick an upgrade card
- `M`: Toggle the minimap
- `R`: Start a new run (on the VICTORY / GAME OVER screen)
- Click the top bar: Open Backpack, Upgrade, or Menu (Options & Log)

---

## How to Run

- Engine & version used: Unity 6000.0.75f1 (URP 2D), language: C#
- Build location: https://drive.google.com/file/d/1C-Hf4jfEjkSZgg072FBgIRxGiQwzXD_Z/view?usp=sharing (Movival_v1-5-33.zip)

Running the build (Windows):

1. Download Movival_v1-5-33.zip from the Google Drive link above.
2. Extract the zip to any folder.
3. Run `Movival.exe` (do not move the `.exe` away from its data folder).
4. Play using the controls listed above.

Running from the Unity Editor:

1. Install Unity 6000.0.75f1 through Unity Hub.
2. Choose Add project from disk and select the repository root folder.
3. Open the Stage_Test_3 scene (make sure it is listed in Build Settings, because starting a new run reloads the active scene).
4. Press Play.

---

## Technical Decisions

1. Why a monkey instead of just the player?
To meet the "two tracked resources" requirement, I did not want a single hunger / thirst bar. The monkey turns resource management into a decision rather than a bar to refill: food is limited, so you must choose whether to give it to the player or the monkey. The monkey is also optional, which creates many possible playstyles per run (build the monkey, build the player, or both).

2. Why Power Fruits?
To make every run feel different and keep players curious about the builds and combinations they can create. Only one fruit is active per target, and a new fruit replaces the old one, so "who gets this fruit" becomes part of the resource management as well.

3. Small-component architecture with events.
Each script has a single responsibility (for example `Player_Health`, `Player_Hunger`, `Player_Inventory`, `Player_Combat`, `Zombie_Controller`). Scripts communicate through C# events (e.g. `Zombie_Health.AnyDied`, `Player_Combat.Hit`, `Island_Room_Manager.RoomEntered`) and interfaces (`IDamageable` for the player, monkey, and zombies). This way the UI, spawners, and EXP system do not need to know about each other directly.

4. Data-driven design with ScriptableObjects.
Items (`Item_Data`), upgrades (`Upgrade_Data`), and stages (`Stage_Data`) are assets. Adding a new item, upgrade, or stage only requires creating an asset and registering it, with no code changes. The stage list in `Run_Manager` defines the structure of a run.

5. Run state is reset by reloading the scene.
One run equals one scene load. Starting a new run means `Restart` (reloading the scene), so inventory, hunger, thirst, EXP, level, upgrades, zombies, and crates all return to a clean state without error-prone manual reset code. As a consequence, run state must never be stored in `static` variables without being reset.

6. Why a roguelite and not a pure roguelike: meta-progression is separate from run state.
The brief asks for a 2D roguelike, and lists a meta-progression layer that carries something small across runs as an optional stretch goal. I chose to do that stretch goal, and that is exactly why the game is a roguelite rather than a pure roguelike. A pure roguelike resets everything on death; a roguelite keeps some permanent progress between runs. In Movival, coins earned from crates persist and can be spent in the Secret Shop on Permanent Fruits, which are available in later runs. The furthest-stage record, total wins, and a run log are also saved.

The core roguelike loop is untouched: every run still starts from zero level, zero upgrades, a fresh inventory, and a new seed, and the permanent layer only adds options (a fruit you can equip) rather than raw stat power. To keep it balanced, a Permanent Fruit that has been eaten in a run is locked to its target until the next run.

Technically, data that must survive between runs (`Coin_Wallet`, `Perm_Fruit_Store`, `Run_Log`, and the stage record) lives in static classes backed by PlayerPrefs, separate from scene objects. Level, EXP, and upgrades are intentionally not saved, so the run-based state stays clean.

7. Seed-based deterministic procedural generation.
Each run has a seed. Island shapes (9 shapes based on signed distance fields), paths, the number and position of zombies and crates, and special events are all computed from hash(seed, room coordinate, salt) rather than from a sequential `Random` that depends on call order. As a result, the same room always produces the same contents within a run, and runs can be reproduced for debugging.

8. ROOM mode replaces the infinite world.
The world was originally infinite with chunk streaming, but I changed it to one island per room (roguelike dungeon style) with a black-screen transition. This makes island contents easy to control (spawn on enter, clear on leave), lets the camera lock inside the room, and keeps performance cost lower.

9. Simple "pity" chance for events.
Special events are rolled at fixed room intervals with a chance that rises on every failure and resets on success. This keeps events from being too rare, without letting them appear constantly.

10. UI built in code.
The HUD, Backpack, Minimap, Cooldown UI, and Secret Shop are built in code using a shared helper (`UI_Style`), so the visual style stays consistent and modal sizes are controlled in one place.

What I deliberately chose NOT to do:

- No FSM plugin or third-party gameplay framework; zombie AI is a simple hand-written state machine (idle, chase, attack, hit, stun, death).
- No saving of upgrades and levels between runs, to keep each run's balance intact.
- No wide variety of enemy types; I spent my time on the resource system, the combo combat, and island generation.

---

## What I Would Do With More Time

- More varied island generation. Right now there is only grass, sand, and water. I would add more tile types / biomes with random patterns that still look tidy and artistic.
- Audio and UX: add UI SFX and build a main menu.
- Content: more upgrade variety, more power fruit variety, and more companion animals (besides the monkey).
- Special event polish: dedicated SFX / VFX (giant spawn, giant death, ship) and giant markers on the minimap.
- Balancing: tune shop prices, coins per crate, and the giant's health and damage.

---

## Known Issues

- Occasionally (rarely), island tiles appear untidy at some edges.
- Zombies can technically still walk on water, although this rarely happens because zombies are always spawned on land.
- The art style is not consistent: some parts use pixel art and others use regular 2D.
- The Secret Shop uses `Time.timeScale = 0`, so a level-up that happens while the shop is open can conflict with the pause.
- A Giant Zombie that is abandoned before being defeated respawns with full HP when the room is revisited, and the giant can still be stunned repeatedly by the monkey.
- Consumable stock in the Secret Shop is unlimited.
- The per-run lock on Permanent Fruits only exists in the UI layer; if another script calls the fruit-giving functions directly, the lock does not apply.
- The Auto Fight toggle state is not saved between sessions (it always starts OFF).
