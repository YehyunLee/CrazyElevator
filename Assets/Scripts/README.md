# Crazy Elevator scripts

One Main scene. Liam's singleton managers own the public design.
`ElevatorManager` + `PassengerManager` sit on each elevator (×2 in 1v1).

Each round lasts **90 seconds** in one enabled world. The pool cycles through **office -> candy -> underwater -> mystical forest -> space**; the first player to win two rounds takes the best-of-three match. Higher delivery score wins the round; ties award no win and the next round still changes worlds. `GameManager` owns the round number and match wins. Both elevators reset their score, passengers, position, and clock together. Results offer **Next Round**, or **Play Again** after a match winner. Solo practice uses the same world rotation.

Every world displays floors **1–6**, including the HUD, cabin indicator, world signs, passenger destinations, and teleport gates. `ElevatorRound.FloorNumber` converts the authored floor indices (0–29) for display; movement and delivery still use those original indices. Passenger destination generators stay inside the passenger's origin world and never request the origin floor.

Mystical Forest uses the art team's fairy, goblin and mushroom models; Space uses the astronaut and alien. These passengers currently follow ordinary boarding and scoring rules. The team's FBX backgrounds are saved in the exterior-world prefab, and the five passenger wrappers are editable prefabs in `Assets/Prefabs/Resources/`. Use the dimension pool menu to choose either world for the next round.

Before each round, a three-second world preview shows its mechanics and hands off to the passenger cards. Any human player can advance each passenger card with their confirm button. After the last card, the round starts automatically following a three-second countdown. The round clock, passenger patience, and boarding stay on hold until the countdown ends. Tutorial practice uses the same flow for the first real round.

After the basic steps, each human practices a real collision in the shaft: hold up and boost into the staged rival. Contact and knockback complete the step; a timer or confirmation button cannot skip it. Only the practicing driver controls their car during that turn. Short prompts and the animated controller show the action; the Bouncer's character introduction explains its stronger hit. Both cars recoil, and passenger count adds no collision weight or stability. Kick practice highlights a real onboard rider, supplies one if automatic drop-off emptied the cabin, and requires an actual kick before advancing. All staging and passenger replenishment are tutorial-only; the real round starts with fresh cars and passengers.

The tutorial's left/right lesson guides each player to the right stop and then the left stop, using one animated arrow for each direction. The first sideways press enters a floor rail. Progress requires reaching both side stops. The guide then brings the player back to a main shaft and prompts them to move vertically to rejoin it.

Rival tricksters (`ElevatorManager.Rivalry.cs`) give the newer worlds 1v1 sabotage. Each trick fires on an on-time delivery and has a counter passenger in the same world. **Inky the Octopus** (Underwater, odd floors) inks the rival car for 4 s (x0.6 speed); a rival Diver blocks it. **Pip the Bandit** (Forest) steals up to 60 points from the rival, and the coins fly into your score; a rival Mushroom blocks it. **Cosmo the Star Kid** (Space) drops a star that spins the rival and stuns it for 1.6 s (x0.25 speed); a rival Astronaut blocks it. In solo practice a trick pays +25 instead. Existing riders gained 1v1 roles too. The **Courier**'s on-time delivery gives a 3-second Express boost (x1.3). The **Astronaut**'s tether cancels collision knockback, including the Bouncer's. Forest and Space riders now have their own requests and delivery bonuses. The trickster prefabs (`Assets/Prefabs/Resources/Passenger-OCTOPUS/THIEF/COMET.prefab`) reuse a world model and add editable accessories. They build automatically the first time the editor compiles, or via **Tools → Crazy Elevator → Rebuild Rival Passengers**. Until then the game shows the Handyman, Goblin or Astronaut model in their place.

Bumping has a cost (`ElevatorManager.Rattle.cs`). Every collision rattles the riders in both cars, and a badge with pips shows their anger above the car. After two bumps a rider is angry and pays half. After three they pull the emergency stop: the car docks at the nearest floor and they rage-quit, with the wrong-stop penalty. Anger cools by one level every 8 seconds without a bump. A Bouncer aboard keeps everyone calm, and tutorial practice is exempt.

Steering follows the last key pressed. With a diagonal held, only the newer axis queues a turn, so holding W then A rides the floor rail instead of zig-zagging. Releasing the newer key hands control back to the one still held. A queued turn keeps the car gliding to the next junction instead of braking short of it. The pre-round countdown pops 3-2-1 and never shows 0. Round passenger cards animate in, auto-advance after 6 seconds, and appear only for passenger types not yet shown this session. The world roulette ticks in sync with the wheel and lands on a bell chord. The authored clip is still available via `SfxManager` → *Use Authored Roulette Clip*.

Each world dresses its shaft (`ElevatorManager.WorldDressing.cs`). Every car wears a themed topper: an office brass pulley with a floor dial, candy frosting with a cherry and candy canes, a submarine periscope with portholes and a propeller, a mossy roof with mushrooms in the forest, or a space radar dish with an antenna, fins and a thruster flame. Floor rails get landmarks at their ends and between the side stops: potted plants and lamps, gumdrops and lollipops, swaying seaweed with coral and starfish, flowers and mushrooms, or ringed planets and beacons. Guide rails get brass rivets, candy stripes, barnacles, leafy vines or neon dots. Each world also has drifting ambient particles: dust, sprinkles, bubbles, fireflies or twinkling stars. Props stand behind the rails and waiting riders and have no colliders. Turn it off with *World Dressing* on `Player Elevator`.

The round results screen counts each score up with ticks and lands on a coin chime. Each card shows delivered, on-time and missed counts. The winner's card rises with a glowing frame and a crown badge, while the other card dims. A "WON BY" pill sits under the headline, the newly won round marker pops in, and confetti falls in the winner's colour. The next-world panel shows a colour swatch, and the Next Round button breathes.

The tutorial tells its story as animated storybook scenes (`MenuManager.TutorialStory.cs`) drawn with IMGUI shapes, with one short line under each picture. Before the practice shift there are three scenes. First, the Crazy Tower rises and its floors light up as five worlds while a lift zips between them. Second, impatient bean riders queue under draining patience bars until a lift drops in and they hop aboard. Third, two rival lifts race, bump, and one steals the rider. After the bump practice, two more scenes replace the old closing text. A rider hops out and coins fly into the score, then score columns grow and a crown drops on the winner amid confetti. Each scene lasts about four seconds; any player's confirm (or Space, Enter or a click) skips to the next scene, and Tab or View still skips the whole tutorial. Tutorial cards pop in. Each finished step stamps "NICE!", pops confetti on that player's car and plays a chime that climbs a note per step. The final countdown punches in like the round countdown.

Handling is tuned for responsiveness (`Player Elevator` → *Handling feel*). The car reaches cruise speed from rest in about 0.22 s (it used to take about 1.3 s) and brakes to a stop in about 0.2 s after release. Steering the other way reverses in about 0.16 s instead of coasting down first. Boost pushes 2.2 times harder and starts with the same snappy launch. Holding a direction at a landing leaves 0.1 s after boarding finishes. Glides into a stop are capped at 0.5 s, and speed lost to a collision eases back instead of snapping. Rust and other impairments still scale acceleration down.

Startup intro: the lift mark drops in and the CRAZY stamp smashes on, in front of closed elevator doors instead of a black screen. At about 3 s the doors ding and slide apart onto the live game. Any confirm skips ahead to the doors. During the tutorial story the match map and HUD stay hidden, and the tutorial shows waiting riders only while a docked car is boarding them.

UI panels share one style that matches the title buttons: a coloured plaque with a drop shadow, an inset face and corner rivets (`MenuPresentation.Card` for light faces, `HudPlate` for dark HUD faces). There are no single-edge accent stripes. The tutorial plays on the same single shared screen as the match, with each player's card on their own side. It no longer teaches kicking, and its drop-offs hop out calmly.

Game feel lives in `ElevatorManager.Juice.cs` (presentation only, never scoring). During a live round the shaft camera zooms in on the cars: alone it frames about one and a half floors around your car and leads toward where you're heading; on the shared screen it fits both cars and widens to the whole shaft when they are far apart. Countdowns and results always show the whole shaft. Off-screen pickups and drop-offs get edge arrows, and floor tags stick to the left edge. Tune it on `Player Elevator` → **Game feel**: *Shaft Action Zoom* (off = the old whole-shaft view), *Shaft Zoom Min Half Height* (lower = closer), *Car Squash Strength* and *Juice Particle Amount*. The car squashes when it lands, stretches with speed and wobbles when hit. Boarding sparkles and pops, happy deliveries burst confetti with a coin chime that climbs a note per quick combo, and boosting whooshes. Collisions freeze the action for a few frames (longer for the Bouncer) and punch the camera in. The music speeds up slightly during the final ten seconds.

## Scene ownership (required)

Put each global manager on its **own named GameObject** in `Main.unity` and attach the script in the Inspector. Do **not** recreate them with runtime `new GameObject` / `AddComponent`.

| Hierarchy object | Script(s) |
| --- | --- |
| `GameManager` | `GameManager` |
| `InputManager` | `InputManager` |
| `SfxManager` | `SfxManager` |
| `MusicManager` | `MusicManager` |
| `MenuManager` | `MenuManager` |
| `Player Elevator` | `ElevatorManager` + `PassengerManager` (+ `ElevatorMatch`) |

NPC elevator may be spawned for 1v1; keep its managers inspectable.

## Layout

```text
InputManager / SfxManager / MusicManager / MenuManager / GameManager   (named scene objects)
Player Elevator
  ElevatorManager          ← movement, floors, travel, shift
  PassengerManager         ← board / kick / waiting
  ElevatorMatch            ← 1v1 only (+ NpcElevator)
Shared
  ElevatorRound + Rider, ElevatorScene, PassengerData, view widgets
```

## Folders

| Folder | What |
| --- | --- |
| `Managers/Singletons/` | Liam managers. ElevatorManager is split into `.cs` / `.Passengers.cs` / `.UI.cs` / `.Api.cs` only to keep the file readable. |
| `Match/` | `ElevatorMatch.cs`, `NpcElevator.cs` |
| `Shared/` | Rules + prefab components + PassengerData |
| `Editor/` | Optional editor tools |

## Liam mapping

| Box | Script |
| --- | --- |
| GameManager | `GameManager.cs` |
| MenuManager | `MenuManager.cs` |
| InputManager | `InputManager.cs` |
| SfxManager | `SfxManager.cs` |
| MusicManager | `MusicManager.cs` |
| ElevatorManager | `ElevatorManager*.cs` (per elevator, not DDOL) |
| PassengerManager | `PassengerManager.cs` (per elevator) |
| ControlElevatorView / PassengerView | `GameView` via `GameManager.GoToView` |

Create passenger assets: **Crazy Elevator → Create Default Passenger Data**. In a `PassengerData` asset, set **Theme** to Office, Candy, or Underwater to limit where that type waits; **Any** keeps generic types available everywhere. Passengers and destinations stay inside the active world for the whole round. Clown groups double elevator speed. By default, the first elderly passenger halves it; each additional elderly passenger applies x0.85, down to a minimum x0.30. Mina & Baby makes every onboard passenger's patience drain x1.6; boarding a grandma with them calms the baby and reduces that drain to x0.5 while both remain onboard. Each landing keeps the finite group first shown in the world. Boarding removes that exact rider from the group. In 1v1, both elevators compete for those same riders; pickups do not create replacements.

World passengers add visible interactions to the shaft. In the Forest, the Fairy reveals a safe route and briefly boosts the car after a clean vine dodge, the Goblin turns a vine hit into a faster side-track shortcut, and the Mushroom blocks vine impacts. In Space, the Astronaut anchors the car against a gravity wake, while the Alien can ride a UFO beam to a faster track and the beam can relocate a waiting passenger to another floor. The office Hunter repeatedly stuns nearby monsters for three seconds without a cooldown. The underwater Diver blocks every tornado hit. The candy Bouncer takes two spaces and increases the other elevator's vertical collision rebound on every qualifying collision. Their feedback appears in the shaft view. Each uses its own editable prefab under `Assets/Static/ElevatorPersonas/Prefabs/`, combining an art-team model with role-specific accessories. A PassengerData prefab can override the scene's assigned art. The default roster introduces these types at selected floors; a custom catalog must include them explicitly.

The first time a passenger ability interacts with the world or another passenger, a short cinematic uses the passenger and hazard/elevator prefabs to show what happened. Hunter plays when stunning a monster, Diver when blocking a tornado, Grandma when slowing the elevator, the Trio when its candy trail slows the rival, Grandma and Baby when Grandma calms the Baby, and Handyman when repairing rust. Bouncer plays on the shared screen when its collision hits the other elevator. Ordinary boarding and the Baby's patience drain do not trigger a cutaway. Each introduction plays once per human player's pane (or once on the shared screen for Bouncer). Both elevators, CPU decisions, and the round clock pause during each introduction. A rematch resets the introductions. The shared preview renders at 1920x1080.

Halfway through rounds 2 and 3, one passenger in the shared landing queue becomes VIP. A shared cinematic cuts to the real shaft, zooms to the VIP at their actual floor and stop, and circles them while shading the rest of the scene. Both elevators and the round clock pause; both seats see the pickup floor, side, destination, and +250 on-time bonus. Only one elevator can board that rider, and the CPU considers the VIP when choosing a stop. A nearby rival indicator shows direction and floor, and close passenger claims give both seats feedback. The Trio automatically leaves short-lived candy in the shaft while travelling; the other car is slowed if it hits the marked trail. Starting in round 3, at 40 seconds remaining one existing shared monster or tornado surges for eight seconds, with a brief announcement in each visible pane. These match interactions are disabled during tutorial practice and reset each round.

Starting in round 3, each live world has a shared moving shaft event. Beginning after 18 seconds, the next event waits for an elevator to travel and appears ahead of its route; later events are spaced at least 22 seconds apart. Office sends a security scan that briefly restricts speed, Candy sends syrup that sticks to and slows the car for several seconds, and Underwater sends a current that pushes cars along a floor rail and adds rust exposure. Forest vines sweep across the shaft, shoving cars onto a side rail unless a Mushroom blocks them or a Goblin cuts through. In Space, a rotating gravity wake pulls cars onto side tracks while a UFO beam lifts a visible waiting passenger to another nearby floor. The first warning lasts three seconds; later warnings last two. Both cars can be hit independently. A Diver blocks the current, and an onboard Handyman prevents its added rust. The colored models are editable prefabs under `Assets/Static/ShaftHazards/Prefabs/`; warnings and reactions stay in the shaft view and tutorial practice excludes the events.

The Bouncer's stronger collision can knock a docked elevator back into travel after forcing its doors closed. Its stronger recoil briefly preserves the impulse instead of immediately clamping it to normal travel speed; hits on floor rails push the other elevator sideways. World bounds still limit displacement.

Passenger destinations are independent of the elevator's direction. Regular riders favor trips of 1–3 floors, with occasional 4–6-floor detours in either direction; interview riders stay within three floors to suit their shorter patience. Bosses and handymen can request any other available floor. Requests stay inside their origin world. All of that world's passenger types are available from the start, with up to three parties per landing queue. Movement, side tracks, collisions, and warp gates stay inside the active four floors. Every live world has two gates at the ends of its floor rails. Drive across a gate to jump to the floor marked on it.

Pickups need the passenger's exact spot. Centre-stop riders queue in front of one shaft, and only a car in that lane can board them: a car on the neighbouring centre lane drives past. If you stop beside them, a WRONG LANE prompt appears; switch lanes with A/D. Drop-offs still work from either centre lane, and tutorial practice is exempt. The CPU changes lanes to reach its pickup. Doors and passenger stops are automatic. The car docks when it reaches a waiting passenger or an onboard passenger's destination on its current track, opens the front door, and boards or drops off eligible riders. It closes after a short boarding window; travel starts only while a direction is held, and releasing it brakes the car. Players steer vertically with W/S (or up/down), switch tracks with A/D (or left/right), and hold Shift to boost. On a controller, steer with the stick or D-pad and hold A to boost; bumpers and triggers no longer boost, and RB still repairs. Player 2 uses the arrow keys, right Shift to boost, comma to kick, and semicolon to repair. Down selects an onboard passenger for the I/controller B kick action.

The cabin is mounted in the saved scene at `ElevatorScene > Exterior office building > Gameplay elevator > Elevator cutaway`. Its `Cabin camera` and lights are children of that cabin in Edit Mode and Play Mode. The legacy exterior shell is inactive. Gameplay moves the complete elevator without rebuilding its art or camera hierarchy. Waiting queues use the cabin's authored mount, rotation, and scale. The front entrance opens onto the real world landing. The side glass panels stay closed. Each waiting rider has one world-anchored model and destination number, reused when either elevator boards that rider. Both views use the same revealed group, so a landing showing two Grandmas and one courier can supply at most those two Grandmas and one courier across both elevators.

Waiting groups line up at the front entrance. Centre-stop queues align with the shaft fronts and retain their lanes when another passenger boards. Competitive rounds show one shared pickup at a time; a replacement appears four seconds after it is claimed, keeping each passenger worth racing for. The office wings in `OfficeBand.prefab` meet behind the central shafts, so the cabin looks into the real office instead of a separate miniature lobby.

Select `Cabin camera` to edit its Transform, field of view, clipping planes, and Culling Mask directly. On the `ElevatorScene` component, **Auto Frame Cabin** defaults to off, so gameplay preserves manual camera edits in solo and split screen. Enable it only when automatic floor/doorway fitting is wanted; **Cabin Camera Shake** optionally adds motion in that mode. The `Elevator tracks` layer is excluded from the cabin camera. Its far clip is 30 to include the office beyond the doors; the current landing floor covers the floors beneath it. The exterior camera still shows the tracks and building. Make permanent adjustments with Play Mode stopped and save Main. Play Mode edits are available for preview and follow Unity's normal temporary-edit behavior.

In the local 1v1 lobby, Player 1 uses A/D and C to choose and confirm a character. Player 2 uses left/right arrows and period. Gamepads use left/right and A, and the on-screen arrows and confirm buttons support the mouse. Confirming locks that seat's choice. Either player can confirm again to unlock before both are ready. The lobby characters are cosmetic, and both confirmations start the match automatically. The global GameManager remains bound to seat 0, while each elevator retains its own passenger manager and score. Either player's controller can pause and resume the match.

Controller assignments last for the running game, including rematches and returns to the lobby or title. The setup cards label Player 1's controller A and Player 2's controller B; moving a controller's stick briefly highlights its player card. A disconnected controller keeps its player slot, and reconnecting it restores that player. Another controller cannot take the reserved slot, and Back/Select does not shuffle players. Closing the game starts a fresh assignment session.
